using Microsoft.EntityFrameworkCore;
using Tooba.Payment.Domain.Aggregates;

namespace Tooba.Payment.Infrastructure.Persistence;

internal static class PaymentV2InitiationMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PaymentV2InitiationRow>(e =>
        {
            e.ToTable("v2_initiations");
            e.HasKey(x => x.OperationId);
            e.Property(x => x.OperationId).ValueGeneratedNever();
            e.HasIndex(x => x.CheckoutId).IsUnique();
            e.HasIndex(x => x.PaymentId).IsUnique();
            e.HasIndex(x => x.AttemptId).IsUnique();
            e.HasOne<CustomerPayment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PaymentMethod>().WithMany().HasForeignKey(x => x.PaymentMethodId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.ProviderCode).HasMaxLength(64);
            e.Property(x => x.PolicyReference).HasMaxLength(256);
            e.Property(x => x.PayloadFingerprint).HasMaxLength(64);
            e.Property(x => x.ProviderRequestReference).HasMaxLength(128);
            e.Property(x => x.RedirectUrl).HasMaxLength(4096);
            e.Property(x => x.State).HasConversion<int>();
        });
    }
}
