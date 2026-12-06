using System.Data.Common;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;
using Tooba.Order.Infrastructure.Admin.Customers;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Order.Tests.Architecture;

/// <summary>Opt-in evidence from an existing, explicitly verified DEV Order database only.</summary>
public sealed class AdminCustomerProviderFactAttribute : FactAttribute
{
    public AdminCustomerProviderFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TOOBA_ORDER_PROVIDER_OPT_IN") != "CONFIRMED_DEV")
            Skip = "Existing DEV scope required; NOT_RUN for Order provider acceptance.";
    }
}

/// <summary>Read-only real Order provider evidence. No fake checkout population or persistent test writes.</summary>
public sealed class AdminCustomerSelectionProviderTests(ITestOutputHelper output)
{
    [AdminCustomerProviderFact]
    [Trait("Evidence", "OrderPostgres")]
    public async Task Scoped_count_stream_filter_page_and_admission_match_real_order_population()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct = timeout.Token;
        var raw = Env("TOOBA_ORDER_PROVIDER_CONNECTION");
        var expectedDb = Env("TOOBA_ORDER_PROVIDER_DB");
        var host = Env("TOOBA_ORDER_PROVIDER_HOST");
        var port = int.Parse(Env("TOOBA_ORDER_PROVIDER_PORT"), System.Globalization.CultureInfo.InvariantCulture);
        var seller = Guid.Parse(Env("TOOBA_ORDER_PROVIDER_SELLER"));
        var market = Env("TOOBA_ORDER_PROVIDER_MARKET");
        var cs = new NpgsqlConnectionStringBuilder(raw);
        if (expectedDb is not ("tooba_alpha" or "tooba_marketplace") || cs.Database != expectedDb
            || cs.Host != host || cs.Port != port || cs.Host.Contains(',') || seller == Guid.Empty)
            throw new InvalidOperationException("Verified existing DEV database and explicit seller/market required.");

        var capture = new ReadCapture();
        var options = new DbContextOptionsBuilder<OrderDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, cs.ConnectionString, OrderDbContext.Schema, typeof(OrderDbContext));
        options.AddInterceptors(capture);
        await using var db = new OrderDbContext(options.Options);
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET default_transaction_read_only = on", ct);
        Assert.Equal(expectedDb, await db.Database.SqlQuery<string>(
            $"SELECT current_database()::text AS \"Value\"").SingleAsync(ct));
        Assert.Equal("on", await db.Database.SqlQuery<string>(
            $"SELECT current_setting('default_transaction_read_only') AS \"Value\"").SingleAsync(ct));

        var scope = new AdminCustomerSelectionScope(seller, market);
        var reader = new AdminCustomersGridReader(db);
        var query = new GridQueryRequest(1, 20, null, [], []);
        var independent = db.Checkouts.AsNoTracking()
            .Where(c => c.Market == market && c.SellerOrders.Any(s => s.SellerPartyId == seller));
        var expected = await DigestAsync(independent.Select(c => c.PlacedByUserId).Distinct()
            .OrderBy(x => x).AsAsyncEnumerable(), ct);
        Assert.True(expected.Count > 0, "The specified DEV scope has no checkout customers; cannot certify it.");

        capture.Start();
        var watch = Stopwatch.StartNew();
        var count = await reader.CountMatchingAsync(query, ct, scope);
        output.WriteLine($"Real Order scoped count: {count}; elapsed {watch.ElapsedMilliseconds} ms.");
        var countSql = capture.StopSingle();
        Assert.Equal(expected.Count, count);

        capture.Start();
        watch.Restart();
        var actual = await DigestAsync(reader.ReadMatchingCustomerUserIdsAsync(query, ct, scope), ct);
        var streamSql = capture.StopSingle();
        output.WriteLine($"Real Order scoped stream: {actual.Count}; elapsed {watch.ElapsedMilliseconds} ms; SQL readers 1.");
        Assert.Equal(expected.Count, actual.Count);
        Assert.True(expected.Hash.SequenceEqual(actual.Hash), "Scoped identity digest differs.");
        Assert.True(expected.Sample.SequenceEqual(actual.Sample), "Scoped sample differs.");
        output.WriteLine($"Actual Order scale: 15k={(actual.Count >= 15_000 ? "EXECUTED" : "NOT_RUN")}; 500k={(actual.Count >= 500_000 ? "EXECUTED" : "NOT_RUN")}.");
        await ExplainAsync(db, countSql, "count", ct);
        await ExplainAsync(db, streamSql, "stream", ct);

        var page = await reader.ReadCandidatePageAsync(query with { Sort = [new("status", "asc")] }, scope, ct);
        Assert.Equal(count, page.TotalCount);
        Assert.True(expected.Sample.SequenceEqual(page.Items.Select(x => x.CustomerUserId)), "Candidate page differs.");
        var hydrated = await reader.ReadByUserIdsAsync(expected.Sample, ct, scope);
        Assert.True(expected.Sample.SequenceEqual(hydrated.Select(x => x.CustomerUserId).OrderBy(x => x)), "Hydration identities differ.");
        var absent = Guid.NewGuid();
        var candidates = expected.Sample.Append(absent).ToArray();
        capture.Start();
        watch.Restart();
        var admitted = await reader.ReadAdmittedUserIdsAsync(candidates, scope, ct);
        var admissionSql = capture.StopSingle();
        output.WriteLine($"Real Order explicit admission: {candidates.Length} requested; {watch.ElapsedMilliseconds} ms; SQL readers 1.");
        Assert.True(expected.Sample.SequenceEqual(admitted), "Explicit admission identities differ.");
        await ExplainAsync(db, admissionSql, "explicit-admission", ct);
        Assert.True((await reader.ReadAdmittedUserIdsAsync(expected.Sample,
            scope with { SellerPartyId = Guid.NewGuid() }, ct)).Count == 0, "Unrelated seller admitted a customer.");

        // Verify actual bounded selected-first SQL, without scanning the whole population on the client.
        capture.Start();
        watch.Restart();
        var matched = await DigestAsync(reader.ReadMatchingSelectedUserIdsAsync(query, scope,
            Batches(candidates.OrderBy(x => x).ToArray(), ct), ct), ct);
        var selectedSql = capture.StopSingle();
        output.WriteLine($"Real Order selected-first: {matched.Count} matched; {watch.ElapsedMilliseconds} ms; SQL readers 1.");
        await ExplainAsync(db, selectedSql, "selected-first", ct);
        Assert.True(expected.Sample.SequenceEqual(matched.Sample), "Selected-first identities differ.");
        Assert.Equal(expected.Sample.Length, matched.Count);
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadCandidatePageAsync(
            query with { PageSize = 21 }, scope, ct));
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadByUserIdsAsync(
            Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToArray(), ct, scope));
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadAdmittedUserIdsAsync(
            Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray(), scope, ct));

        // Aggregate predicate must not be weakened by the unfiltered fast path.
        var filtered = query with { Filters = [new("orders", "greaterThan", "1", null, null)] };
        var expectedFiltered = await DigestAsync(independent.GroupBy(c => c.PlacedByUserId)
            .Where(g => g.Count() > 1).Select(g => g.Key).OrderBy(x => x).AsAsyncEnumerable(), ct);
        var actualFiltered = await DigestAsync(reader.ReadMatchingCustomerUserIdsAsync(filtered, ct, scope), ct);
        Assert.Equal(expectedFiltered.Count, await reader.CountMatchingAsync(filtered, ct, scope));
        Assert.Equal(expectedFiltered.Count, actualFiltered.Count);
        Assert.True(expectedFiltered.Hash.SequenceEqual(actualFiltered.Hash), "Filtered identity digest differs.");
        output.WriteLine("Scope, exact identity digest, aggregate filter, page/hydration and 20/200 bounds verified.");
    }

    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Missing verified DEV setting: {name}.");

    private static async IAsyncEnumerable<Guid[]> Batches(Guid[] ids,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        ct.ThrowIfCancellationRequested();
        yield return ids;
    }

    private sealed record StreamDigest(int Count, byte[] Hash, Guid[] Sample);

    private static async Task<StreamDigest> DigestAsync(IAsyncEnumerable<Guid> source, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var sample = new List<Guid>(20);
        var buffer = new byte[16];
        Guid? prior = null;
        var count = 0;
        await foreach (var id in source.WithCancellation(ct))
        {
            Assert.True(id != Guid.Empty && (!prior.HasValue || prior.Value.CompareTo(id) < 0),
                "Provider returned an empty, duplicate or unordered identity.");
            prior = id;
            id.TryWriteBytes(buffer);
            hash.AppendData(buffer);
            if (sample.Count < 20) sample.Add(id);
            count++;
        }
        return new(count, hash.GetHashAndReset(), sample.ToArray());
    }

    // Capture only the exact SELECT executed by EF, then explain it with the original typed parameters.
    // Neither raw values, SQL literals, customer IDs nor predicates are written to the evidence.
    private sealed record CapturedRead(string Sql, NpgsqlParameter[] Parameters);

    private sealed class ReadCapture : DbCommandInterceptor
    {
        private bool active;
        private readonly List<CapturedRead> reads = [];
        internal void Start() { reads.Clear(); active = true; }
        internal CapturedRead StopSingle() { active = false; return Assert.Single(reads); }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (active)
            {
                Assert.True(command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase), "Expected a read-only SELECT.");
                reads.Add(new(command.CommandText, command.Parameters.Cast<NpgsqlParameter>()
                    .Select(p => new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value ?? DBNull.Value })
                    .ToArray()));
            }
            return new(result);
        }
    }

    private async Task ExplainAsync(OrderDbContext db, CapturedRead read, string label, CancellationToken ct)
    {
        await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + read.Sql.TrimEnd().TrimEnd(';');
        command.CommandTimeout = 120;
        command.Parameters.AddRange(read.Parameters);
        var json = (string)(await command.ExecuteScalarAsync(ct)
            ?? throw new InvalidOperationException("EXPLAIN returned no plan."));
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement[0];
        output.WriteLine($"Order plan {label}: planning {Metric(root, "Planning Time")} ms; execution {Metric(root, "Execution Time")} ms.");
        PrintPlan(root.GetProperty("Plan"), 0);
    }

    private static string Metric(JsonElement node, string key) =>
        node.TryGetProperty(key, out var value) ? value.ToString() : "-";

    private void PrintPlan(JsonElement node, int depth)
    {
        // Whitelist structural plan metadata only; no filter expressions or parameter values.
        output.WriteLine($"{new string(' ', depth * 2)}{Metric(node, "Node Type")}; index={Metric(node, "Index Name")}; rows={Metric(node, "Actual Rows")}; loops={Metric(node, "Actual Loops")}; shared hit/read={Metric(node, "Shared Hit Blocks")}/{Metric(node, "Shared Read Blocks")}; temp read/write={Metric(node, "Temp Read Blocks")}/{Metric(node, "Temp Written Blocks")}");
        if (node.TryGetProperty("Plans", out var children))
            foreach (var child in children.EnumerateArray()) PrintPlan(child, depth + 1);
    }
}
