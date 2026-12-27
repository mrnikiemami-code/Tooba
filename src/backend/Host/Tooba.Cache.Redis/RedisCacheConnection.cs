using System.Net.Sockets;
using StackExchange.Redis;

namespace Tooba.Cache.Redis;

// Connection lifecycle and circuit are independent of factories and business data.
internal sealed class RedisCacheConnection(RedisCacheOptions options) : IDisposable
{
    private readonly object _gate = new();
    private readonly ConfigurationOptions _configuration = options.Connection();
    private Task<ConnectionMultiplexer>? _connection;
    private bool _disposed;
    private long _epoch;
    private int _failures;
    private DateTimeOffset _openUntil;
    private bool _probe;

    internal async Task<T> TryAsync<T>(Func<IDatabase, Task<T>> operation, T fallback, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Enter(out var epoch)) return fallback;
        try
        {
            var timeout = TimeSpan.FromMilliseconds(options.OperationTimeoutMs);
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
            attempt.CancelAfter(timeout);
            // Do not start the operation after a timed-out connection wait.
            var result = await RunAsync(operation, attempt.Token).WaitAsync(attempt.Token).ConfigureAwait(false);
            Complete(epoch, true);
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Abandon(epoch);
            throw;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            Complete(epoch, false);
            token.ThrowIfCancellationRequested();
            return fallback;
        }
        catch
        {
            Abandon(epoch);
            throw;
        }
    }

    private async Task<T> RunAsync<T>(Func<IDatabase, Task<T>> operation, CancellationToken token)
    {
        var connection = await GetConnectionAsync().WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return await operation(connection.GetDatabase()).ConfigureAwait(false);
    }

    private Task<ConnectionMultiplexer> GetConnectionAsync()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_connection is { IsFaulted: false, IsCanceled: false }) return _connection;
            var task = ConnectionMultiplexer.ConnectAsync(_configuration);
            _connection = task;
            _ = task.ContinueWith(completed =>
            {
                // Observe faults even if every caller timed out. Failed initial attempts are not cached forever.
                _ = completed.Exception;
                ConnectionMultiplexer? dispose = null;
                lock (_gate)
                {
                    if (ReferenceEquals(_connection, completed))
                    {
                        if (completed.IsFaulted || completed.IsCanceled) _connection = null;
                        else if (_disposed)
                        {
                            _connection = null;
                            dispose = completed.Result;
                        }
                    }
                }
                dispose?.Dispose();
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }
    }

    private bool Enter(out long epoch)
    {
        lock (_gate)
        {
            epoch = _epoch;
            if (_disposed) return false;
            if (_openUntil == default) return true;
            if (DateTimeOffset.UtcNow < _openUntil || _probe) return false;
            _probe = true;
            return true;
        }
    }

    private void Complete(long epoch, bool success)
    {
        lock (_gate)
        {
            if (_epoch != epoch) return; // Late completions cannot reopen/close a newer circuit.
            if (success)
            {
                _failures = 0;
                if (_probe) { _probe = false; _openUntil = default; _epoch++; }
                return;
            }
            if (_probe || ++_failures >= options.FailureThreshold)
            {
                _probe = false;
                _openUntil = DateTimeOffset.UtcNow.AddSeconds(options.BreakSeconds);
                _epoch++;
            }
        }
    }

    private void Abandon(long epoch)
    {
        lock (_gate)
            if (_epoch == epoch && _probe) { _probe = false; _epoch++; }
    }

    public void Dispose()
    {
        ConnectionMultiplexer? dispose = null;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_connection is { IsCompletedSuccessfully: true })
            {
                dispose = _connection.Result;
                _connection = null;
            }
            // In-flight initial connection is disposed by its continuation, if it succeeds.
        }
        dispose?.Dispose();
    }
}
