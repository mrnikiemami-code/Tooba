using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Tooba.Persistence;

/// <summary>Explicit owner-local field whose new value must be admitted by a durable identity authority.</summary>
public sealed record ReferenceAdmissionField(Type EntityType, string PropertyName);

/// <summary>
/// Opt-in persistence boundary for new external references. Only the owning module supplies mapped fields
/// and the authority contract. Admissions are durable BEFORE the owner's write; no foreign DbContext,
/// shared transaction, or inferred historical absence. A failed subsequent owner write may conservatively
/// retain the admission. Unchanged legacy references are not rewritten.
/// </summary>
public sealed class DurableReferenceAdmissionInterceptor(
    Func<Guid, CancellationToken, Task<bool>> admit,
    Func<Exception> refused,
    params ReferenceAdmissionField[] fields) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (NewIdentities(eventData.Context).Length != 0)
            throw new InvalidOperationException("External reference admission requires SaveChangesAsync.");
        return result;
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        foreach (var id in NewIdentities(eventData.Context))
        {
            if (id == Guid.Empty || !await admit(id, cancellationToken).ConfigureAwait(false))
                throw refused();
        }
        return result;
    }

    private Guid[] NewIdentities(DbContext? context)
    {
        if (context is null) return [];
        foreach (var field in fields)
        {
            var property = context.Model.FindEntityType(field.EntityType)?.FindProperty(field.PropertyName);
            if (property is null || (property.ClrType != typeof(Guid) && property.ClrType != typeof(Guid?)))
                throw new InvalidOperationException("External reference admission mapping is invalid.");
        }
        // Entries() detects changes before EF builds the modification commands.
        var ids = new HashSet<Guid>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var field in fields.Where(field => field.EntityType == entry.Metadata.ClrType))
            {
                var property = entry.Property(field.PropertyName);
                if (entry.State == EntityState.Modified &&
                    (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue))) continue;
                if (property.CurrentValue is Guid id) ids.Add(id);
                else if (property.CurrentValue is not null)
                    throw new InvalidOperationException("External reference admission value is invalid.");
            }
        }
        return ids.OrderBy(id => id).ToArray();
    }
}
