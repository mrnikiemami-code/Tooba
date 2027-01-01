using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Design;
using Tooba.Order.Domain;
using Tooba.Order.Domain.Checkout;
using ReservationCycleEntity = Tooba.Order.Domain.Reservation.ReservationCycle;
using Tooba.Persistence;

using Tooba.Order.Application.Checkout.Abuse;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Policies;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Application.ReservationCycle.Contracts;
using Tooba.Order.Application.ReservationCycle.Policies;
using Tooba.Order.Application.ReservationCycle.Services;
using Tooba.Order.Application.Seller.Policies;

using Tooba.Order.Infrastructure.Events.Payment;

namespace Tooba.Order.Infrastructure.Persistence;

/// <summary>
/// DbContext مالک schema <c>order</c>. پرداخت، ارسال و سبد را نگه نمی‌دارد.
/// </summary>
public sealed class OrderDbContext : DbContext
{
    /// <summary>
    /// schema اختصاصی Order.
    /// </summary>
    public const string Schema = "order";

    /// <summary>
    /// DbContext را با گزینه‌های Host می‌سازد.
    /// </summary>
    public OrderDbContext(DbContextOptions<OrderDbContext> options)
        : base(options)
    {
    }

    /// <summary>
    /// گروه‌های checkout.
    /// </summary>
    public DbSet<CheckoutGroup> Checkouts => Set<CheckoutGroup>();

    /// <summary>
    /// سفارش‌های فروشنده.
    /// </summary>
    public DbSet<SellerOrder> SellerOrders => Set<SellerOrder>();

    /// <summary>
    /// خطوط تصویر قیمت.
    /// </summary>
    public DbSet<OrderLine> Lines => Set<OrderLine>();

    /// <summary>
    /// Outbox همین ماژول.
    /// </summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>
    /// Inbox مصرف payment.succeeded.v1. تکراری بودن delivery را پایدار نگه می‌دارد نه در حافظه.
    /// </summary>
    public DbSet<OrderPaymentInboxRecord> PaymentInbox => Set<OrderPaymentInboxRecord>();

    /// <summary>
    /// یادداشت‌های عملیاتی داخلی checkout (append-only).
    /// </summary>
    public DbSet<CheckoutOperationalNote> OperationalNotes => Set<CheckoutOperationalNote>();

    /// <summary>
    /// پیش‌نویس ارسال فروشگاهی وابسته به سبد.
    /// </summary>
    public DbSet<CartShippingDraft> ShippingDrafts => Set<CartShippingDraft>();

    /// <summary>گروه‌های ارسال پایدار سفارش (M2) — مالکیت Order.</summary>
    public DbSet<OrderShippingGroup> OrderShippingGroups => Set<OrderShippingGroup>();

    /// <summary>عضویت خطوط سفارش در گروه‌های ارسال پایدار (M2).</summary>
    public DbSet<OrderShippingGroupLine> OrderShippingGroupLines => Set<OrderShippingGroupLine>();

    /// <summary>TB-253-R4: ادعای پایدار پاکت تغییرناپذیر گردش‌کار گروه عملیاتی.</summary>
    public DbSet<OrderOperationalGroupOccurrence> OperationalGroupOccurrences => Set<OrderOperationalGroupOccurrence>();

    /// <summary>TB-253-R4: پیوند دقیق تخصیص هر عضو به همان occurrence.</summary>
    public DbSet<OrderOperationalGroupOccurrenceMember> OperationalGroupOccurrenceMembers =>
        Set<OrderOperationalGroupOccurrenceMember>();

    /// <summary>TB-265-R1: fact پایدار بسته‌شدن تعهد تحویل خط سفارش با تأیید پروندهٔ مرجوعی مبدأ پیک.</summary>
    public DbSet<OrderLineObligationClosureRecord> ReturnObligationClosures =>
        Set<OrderLineObligationClosureRecord>();

    /// <summary>
    /// TB-270-R2: تأییدیهٔ تغییرناپذیر برنامهٔ ارسال مستقل یک مرسولهٔ موجود (ارسال مجدد/جایگزینی).
    /// </summary>
    public DbSet<OrderShipmentDispatchPlan> ShipmentDispatchPlans => Set<OrderShipmentDispatchPlan>();



    /// <summary>مشاهده‌های Admin برای قفل حذف یادداشت.</summary>
    public DbSet<CheckoutAdminViewAck> AdminViewAcks => Set<CheckoutAdminViewAck>();

    /// <summary>چرخه‌های رزرو سطح سفارش.</summary>
    public DbSet<ReservationCycleEntity> ReservationCycles => Set<ReservationCycleEntity>();

    /// <summary>رویدادهای ممیزی چرخه رزرو.</summary>
    public DbSet<ReservationCycleEvent> ReservationCycleEvents => Set<ReservationCycleEvent>();

    /// <summary>ترجیح پنهان‌کردن کارت در انتظار پرداخت.</summary>
    public DbSet<PendingPaymentCardHide> PendingPaymentCardHides => Set<PendingPaymentCardHide>();

    /// <summary>قفل سطری سقف سفارش/سهمیه رزرو برای هر مشتری.</summary>
    public DbSet<CheckoutAbuseCustomerLock> CheckoutAbuseCustomerLocks => Set<CheckoutAbuseCustomerLock>();

    /// <summary>فرآیند پایدار checkout (idempotency + milestones؛ موتور Saga نیست).</summary>
    public DbSet<CheckoutProcess> CheckoutProcesses => Set<CheckoutProcess>();

    /// <summary>قصد پذیرفته‌شده و قابل‌بازیابی رزرو Promotion تحت مالکیت Order.</summary>
    public DbSet<AcceptedPromotionIntent> AcceptedPromotionIntents => Set<AcceptedPromotionIntent>();

    internal DbSet<OrderPromotionCheckoutCaptureRow> PromotionCheckoutCaptures => Set<OrderPromotionCheckoutCaptureRow>();
    internal DbSet<OrderHistoricalFinancialSnapshotRow> HistoricalFinancialSnapshots => Set<OrderHistoricalFinancialSnapshotRow>();

    /// <summary>رویداد تغییرناپذیر شروع رزرو Cycle #1.</summary>
    public DbSet<CheckoutReservationCommit> CheckoutReservationCommits => Set<CheckoutReservationCommit>();

    /// <summary>ممیزی مسدود شدن سقف سفارش باز یا سهمیه رزرو.</summary>
    public DbSet<CheckoutAbuseBlockEvent> CheckoutAbuseBlockEvents => Set<CheckoutAbuseBlockEvent>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<CheckoutGroup>(entity =>
        {
            entity.ToTable("checkouts");
            entity.HasKey(x => x.CheckoutId);
            entity.Property(x => x.CheckoutId).ValueGeneratedNever();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128);
            entity.Property(x => x.Market).HasMaxLength(16);
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.Mode).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.RecipientName).HasMaxLength(128);
            entity.Property(x => x.RecipientFirstName).HasMaxLength(64);
            entity.Property(x => x.RecipientLastName).HasMaxLength(64);
            entity.Property(x => x.ContactMobile).HasMaxLength(32);
            entity.Property(x => x.ProvinceName).HasMaxLength(64);
            entity.Property(x => x.CityName).HasMaxLength(64);
            entity.Property(x => x.PostalAddress).HasMaxLength(512);
            entity.Property(x => x.PostalCode).HasMaxLength(16);
            entity.Property(x => x.ShippingMethodCode).HasMaxLength(32);
            entity.Property(x => x.ShippingMethodLabel).HasMaxLength(64);
            entity.Property(x => x.ShippingAmount).HasPrecision(18, 2);
            entity.Property(x => x.RequestedDeliveryTimeWindow).HasMaxLength(32);
            entity.Property(x => x.CustomerNote).HasMaxLength(CartShippingDraft.CustomerNoteMaxLength);
            entity.Ignore(x => x.DomainEvents);
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => x.CartId).IsUnique();
            entity.HasMany(x => x.SellerOrders).WithOne().HasForeignKey(x => x.CheckoutId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.ShippingGroups).WithOne().HasForeignKey(x => x.CheckoutId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CartShippingDraft>(entity =>
        {
            entity.ToTable("cart_shipping_drafts");
            entity.HasKey(x => x.CartId);
            entity.Property(x => x.CartId).ValueGeneratedNever();
            entity.Property(x => x.GuestSecretHash).HasMaxLength(128);
            entity.Property(x => x.RecipientName).HasMaxLength(128);
            entity.Property(x => x.FirstName).HasMaxLength(64);
            entity.Property(x => x.LastName).HasMaxLength(64);
            entity.Property(x => x.ContactMobile).HasMaxLength(32);
            entity.Property(x => x.ProvinceName).HasMaxLength(64);
            entity.Property(x => x.CityName).HasMaxLength(64);
            entity.Property(x => x.PostalAddress).HasMaxLength(512);
            entity.Property(x => x.PostalCode).HasMaxLength(16);
            entity.Property(x => x.ShippingMethodCode).HasMaxLength(64);
            entity.Property(x => x.ShippingMethodLabel).HasMaxLength(128);
            entity.Property(x => x.ShippingAmount).HasPrecision(18, 2);
            entity.Property(x => x.SelectedDeliveryTimeWindow).HasMaxLength(32);
            entity.Property(x => x.CustomerNote).HasMaxLength(CartShippingDraft.CustomerNoteMaxLength);
            // TB-232: نسخهٔ یکنوای انتخاب، توکن CAS واقعی EF است (بدون ABA و بدون reset).
            entity.Property(x => x.SelectionRevision).IsConcurrencyToken();
            entity.Property(x => x.DestinationCountryId);
            entity.Property(x => x.DestinationAdministrativeAreaId);
            entity.Property(x => x.DestinationCityId);
            entity.Property(x => x.DestinationServiceAreaId);
            // TB-236: توکنِ تأییدشدهٔ قصد کوپن (متن دقیق، بدون سیاست کوپن؛ تهی = بدون کوپن).
            entity.Property(x => x.SelectionCouponCode).HasColumnName("selection_coupon_code");
            entity.HasMany(x => x.ShippingGroups)
                .WithOne()
                .HasForeignKey(x => x.CartId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CartShippingDraftGroup>(entity =>
        {
            entity.ToTable("cart_shipping_groups");
            entity.HasKey(x => x.ShippingGroupId);
            entity.Property(x => x.ShippingGroupId).ValueGeneratedNever();
            entity.Property(x => x.MethodCode).HasMaxLength(CartShippingDraftGroup.MaxCodeLength);
            entity.Property(x => x.ServiceCode).HasMaxLength(CartShippingDraftGroup.MaxCodeLength);
            entity.Property(x => x.OptionCode).HasMaxLength(CartShippingDraftGroup.MaxCodeLength);
            entity.Property(x => x.MethodLabel).HasMaxLength(CartShippingDraftGroup.MaxLabelLength);
            entity.Property(x => x.OriginContext).HasMaxLength(CartShippingDraftGroup.MaxOriginLength);
            entity.Property(x => x.ShippingAmount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.SelectedDeliveryTimeWindow).HasMaxLength(32);
            entity.Property(x => x.State).HasMaxLength(16);
            // TB-236: مبلغ تأییدشدهٔ کالای همین گروه (پس از تخفیف/مالیات)؛ تهی = تأیید نشده.
            entity.Property(x => x.ConfirmedGoodsAmount)
                .HasColumnName("confirmed_goods_amount")
                .HasPrecision(18, 2);
            entity.HasIndex(x => x.CartId);
            // TB240-R3: یکتایی «هر فروشنده+روش یک‌بار» فقط برای گروه‌های قدیمی (بدون شاهد تأییدشده) معتبر است؛
            // دو تعهد جدا از یک فروشنده (Platform-owned و Seller-owned) با همان روش یک‌سطحی باید کنار هم بمانند.
            entity.HasIndex(x => new { x.CartId, x.SellerPartyId, x.MethodCode })
                .IsUnique()
                .HasDatabaseName("ux_cart_shipping_groups_cart_seller_method")
                .HasFilter("accepted_snapshot_id IS NULL");
            entity.OwnsOne(
                x => x.AcceptedEvidence,
                owned => ConfigureAcceptedEvidence<CartShippingDraftGroup>(owned));
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => x.ShippingGroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CartShippingDraftGroupLine>(entity =>
        {
            entity.ToTable("cart_shipping_group_lines");
            entity.HasKey(x => new { x.ShippingGroupId, x.CartLineId });
            entity.Property(x => x.ShippingGroupId).ValueGeneratedNever();
            entity.Property(x => x.CartLineId).ValueGeneratedNever();
            entity.HasIndex(x => x.CartLineId).IsUnique();
            entity.HasIndex(x => x.ShippingGroupId);
        });
        modelBuilder.Entity<OrderShippingGroup>(entity =>
        {
            entity.ToTable("order_shipping_groups");
            entity.HasKey(x => x.ShippingGroupId);
            entity.Property(x => x.ShippingGroupId).ValueGeneratedNever();
            entity.Property(x => x.MethodCode).HasMaxLength(CartShippingDraftGroup.MaxCodeLength);
            entity.Property(x => x.ServiceCode).HasMaxLength(CartShippingDraftGroup.MaxCodeLength);
            entity.Property(x => x.OptionCode).HasMaxLength(CartShippingDraftGroup.MaxCodeLength);
            entity.Property(x => x.MethodLabel).HasMaxLength(CartShippingDraftGroup.MaxLabelLength);
            entity.Property(x => x.OriginContext).HasMaxLength(CartShippingDraftGroup.MaxOriginLength);
            entity.Property(x => x.ShippingChargeSnapshot).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.RequestedDeliveryTimeWindow).HasMaxLength(32);
            entity.Property(x => x.State).HasMaxLength(32);
            entity.HasIndex(x => x.CheckoutId);
            entity.HasIndex(x => x.SellerOrderId);
            entity.HasIndex(x => new { x.CheckoutId, x.SellerPartyId, x.MethodCode })
                .IsUnique()
                .HasDatabaseName("ux_order_shipping_groups_checkout_seller_method")
                .HasFilter("accepted_snapshot_id IS NULL");
            entity.OwnsOne(
                x => x.AcceptedEvidence,
                owned =>
                {
                    ConfigureAcceptedEvidence<OrderShippingGroup>(owned);
                    // ارجاع منطقی snapshot برای ردیابی تاریخی؛ یک ایندکس کوچک، بدون پوشش گسترده.
                    owned.HasIndex(x => x.SnapshotId);
                });
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => x.ShippingGroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrderShippingGroupLine>(entity =>
        {
            entity.ToTable("order_shipping_group_lines");
            entity.HasKey(x => new { x.ShippingGroupId, x.OrderLineId });
            entity.Property(x => x.ShippingGroupId).ValueGeneratedNever();
            entity.Property(x => x.OrderLineId).ValueGeneratedNever();
            entity.HasIndex(x => x.OrderLineId).IsUnique();
            entity.HasIndex(x => x.ShippingGroupId);
            entity.HasOne<OrderLine>()
                .WithMany()
                .HasForeignKey(x => x.OrderLineId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrderOperationalGroupOccurrence>(entity =>
        {
            entity.ToTable("order_operational_group_occurrences");
            entity.HasKey(x => x.OccurrenceId);
            entity.Property(x => x.OccurrenceId).ValueGeneratedNever();
            entity.Property(x => x.OperationalGroupKey).HasMaxLength(1024);
            entity.Property(x => x.EnvelopeFingerprint).HasMaxLength(64);
            entity.Property(x => x.EnvelopeJson).HasColumnType("text");
            entity.Property(x => x.State).HasMaxLength(32);
            entity.Property(x => x.PackageNumber).HasMaxLength(64);
            entity.Property(x => x.ShippingMethodCode).HasMaxLength(128);
            entity.HasIndex(x => x.CheckoutId);
            entity.HasMany<OrderOperationalGroupOccurrenceMember>()
                .WithOne()
                .HasForeignKey(x => x.OccurrenceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrderOperationalGroupOccurrenceMember>(entity =>
        {
            entity.ToTable("order_operational_group_occurrence_members");
            entity.HasKey(x => new { x.OccurrenceId, x.ShippingGroupId });
            entity.Property(x => x.OccurrenceId).ValueGeneratedNever();
            entity.Property(x => x.ShippingGroupId).ValueGeneratedNever();
            entity.Property(x => x.ShipmentIdsJson).HasColumnType("text");
            entity.Property(x => x.ReusedShipmentIdsJson).HasColumnType("text");
        });
        modelBuilder.Entity<OrderLineObligationClosureRecord>(entity =>
        {
            entity.ToTable("order_line_obligation_closures");
            entity.HasKey(x => x.ClosureId);
            entity.Property(x => x.ClosureId).ValueGeneratedNever();
            entity.Property(x => x.Quantity).HasColumnType("numeric(18,6)");
            // TB-265-R1: the durable close instant column name owned by the additive migration.
            entity.Property(x => x.ClosedAt).HasColumnName("closed_at_utc");
            entity.HasIndex(x => new { x.OrderLineId, x.ReturnRequestId, x.SourceClaimId }).IsUnique()
                .HasDatabaseName("ux_order_line_obligation_closures_line_case_claim");
            entity.HasIndex(x => x.OrderLineId);
            entity.HasIndex(x => x.SellerOrderId);
            entity.HasOne<OrderLine>()
                .WithMany()
                .HasForeignKey(x => x.OrderLineId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // TB-270-R2: one immutable confirmed shipment plan per exact physical parcel. The unique key is the
        // sequential half of the invariant: two confirmations can never produce two plans for one parcel.
        modelBuilder.Entity<OrderShipmentDispatchPlan>(entity =>
        {
            entity.ToTable("shipment_dispatch_plans");
            entity.HasKey(x => x.PlanId);
            entity.Property(x => x.PlanId).ValueGeneratedNever();
            entity.Property(x => x.ShipmentId).ValueGeneratedNever();
            entity.HasIndex(x => x.ShipmentId).IsUnique()
                .HasDatabaseName("ux_shipment_dispatch_plans_shipment");
            entity.HasIndex(x => new { x.SellerOrderId, x.ShippingGroupId });
            entity.HasIndex(x => x.CheckoutId);
            entity.Property(x => x.AttemptKind).HasMaxLength(16);
            entity.Property(x => x.SourceFingerprint).HasMaxLength(OrderShipmentDispatchPlan.MaxFingerprintLength);
            entity.Property(x => x.MethodCode).HasMaxLength(OrderShipmentDispatchPlan.MaxCodeLength);
            entity.Property(x => x.MethodLabel).HasMaxLength(256);
            entity.Property(x => x.ServiceCode).HasMaxLength(OrderShipmentDispatchPlan.MaxCodeLength);
            entity.Property(x => x.OptionCode).HasMaxLength(OrderShipmentDispatchPlan.MaxCodeLength);
            entity.Property(x => x.CustomerReceivingTimeZone).HasMaxLength(OrderShipmentDispatchPlan.MaxTimeZoneLength);
            entity.Property(x => x.HandoffTimeZone).HasMaxLength(OrderShipmentDispatchPlan.MaxTimeZoneLength);
            entity.Property(x => x.ReadinessSource).HasMaxLength(32);
            entity.Property(x => x.OccurrenceKey).HasMaxLength(OrderShipmentDispatchPlan.MaxOccurrenceKeyLength);
            entity.Property(x => x.OwnerTenantKey).HasMaxLength(64);
            // The additive migration owns these snake_case column names.
            entity.Property(x => x.CustomerReceivingDate).HasColumnName("customer_receiving_date");
            entity.Property(x => x.CustomerReceivingOpenTicks).HasColumnName("customer_receiving_open_ticks");
            entity.Property(x => x.CustomerReceivingCloseTicks).HasColumnName("customer_receiving_close_ticks");
            entity.Property(x => x.HandoffDate).HasColumnName("handoff_date");
            entity.Property(x => x.HandoffOpenTicks).HasColumnName("handoff_open_ticks");
            entity.Property(x => x.HandoffCloseTicks).HasColumnName("handoff_close_ticks");
            entity.Property(x => x.PreparationStartUtc).HasColumnName("preparation_start_utc");
            entity.Property(x => x.TransferDepartureUtc).HasColumnName("transfer_departure_utc");
            entity.Property(x => x.HandoffDeadlineUtc).HasColumnName("handoff_deadline_utc");
            entity.Property(x => x.ReadinessAtUtc).HasColumnName("readiness_at_utc");
            entity.Property(x => x.ConfirmedAtUtc).HasColumnName("confirmed_at_utc");
        });

        modelBuilder.Entity<SellerOrder>(entity =>
        {            entity.ToTable("seller_orders");
            entity.HasKey(x => x.SellerOrderId);
            entity.Property(x => x.SellerOrderId).ValueGeneratedNever();
            entity.Property(x => x.OrderNumber).HasMaxLength(64);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.CancelledFromStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.SubtotalSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.TaxSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.DiscountSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.GrandTotalSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.TotalItemCount);
            entity.Property(x => x.TotalQuantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.NetAmountBeforeTax).HasPrecision(19, 4);
            entity.Property(x => x.TotalDutyAmount).HasPrecision(19, 4);
            entity.Property(x => x.TotalTaxAndDutyAmount).HasPrecision(19, 4);
            entity.Property(x => x.RoundingModeUsed).HasMaxLength(32);
            entity.Property(x => x.MoneyDecimalPlacesUsed);
            entity.HasIndex(x => x.OrderNumber).IsUnique();
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SellerOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrderLine>(entity =>
        {
            entity.ToTable("order_lines");
            entity.HasKey(x => x.LineId);
            entity.Property(x => x.LineId).ValueGeneratedNever();
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.UnitPriceSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.LineTotalSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.TaxOutcomeSnapshot).HasMaxLength(32);
            entity.Property(x => x.TaxRateSnapshot).HasPrecision(19, 8);
            entity.Property(x => x.TaxAmountSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.DutyAmountSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.TaxInclusiveSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.DiscountAmountSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.PromotionNameSnapshot).HasMaxLength(256);
            entity.Property(x => x.PromotionCodeSnapshot).HasMaxLength(64);
            entity.Property(x => x.DiscountKindSnapshot).HasMaxLength(32);
            entity.Property(x => x.PreDiscountTaxExclusiveSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.PostDiscountTaxExclusiveSnapshot).HasPrecision(19, 4);
            entity.Property(x => x.CategoryIdSnapshot);
            entity.HasIndex(x => x.CategoryIdSnapshot);
            entity.Property(x => x.IsReturnableSnapshot).HasDefaultValue(true);
            // Sentinel must not be 0: NonReturnable snapshots intentionally store WindowDays=0,
            // and EF would otherwise omit 0 and let the DB DEFAULT 7 win.
            entity.Property(x => x.ReturnWindowDaysSnapshot).HasDefaultValue(7).HasSentinel(-1);
            entity.Property(x => x.ReturnPolicySourceSnapshot).HasMaxLength(64);
            entity.Property(x => x.ReturnPolicyLabelSnapshot).HasMaxLength(128);
            entity.Property(x => x.Quantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.QuantityStepSnapshot).HasColumnType("numeric(18,6)");
            entity.Property(x => x.UnitCodeSnapshot).HasMaxLength(32);
            entity.Property(x => x.UnitDisplaySnapshot).HasMaxLength(64);
        });
        modelBuilder.Entity<OrderPaymentInboxRecord>(entity =>
        {
            entity.ToTable("payment_inbox");
            entity.HasKey(x => x.EventId);
            entity.Property(x => x.EventId).ValueGeneratedNever();
            entity.Property(x => x.PaymentId).IsRequired();
            entity.Property(x => x.ProcessedAt).IsRequired();
        });
        modelBuilder.Entity<CheckoutOperationalNote>(entity =>
        {
            entity.ToTable("checkout_operational_notes");
            entity.HasKey(x => x.NoteId);
            entity.Property(x => x.NoteId).ValueGeneratedNever();
            entity.Property(x => x.Body).HasMaxLength(CheckoutOperationalNote.MaxBodyLength).IsRequired();
            entity.Property(x => x.CreatedByUserId).IsRequired();
            entity.Property(x => x.CreatedAt).IsRequired();
            entity.Property(x => x.DeletedAt);
            entity.Property(x => x.DeletedByUserId);
            entity.HasIndex(x => new { x.CheckoutId, x.CreatedAt });
        });
        modelBuilder.Entity<CheckoutAdminViewAck>(entity =>
        {
            entity.ToTable("checkout_admin_view_acks");
            entity.HasKey(x => x.AckId);
            entity.Property(x => x.AckId).ValueGeneratedNever();
            entity.Property(x => x.CheckoutId).IsRequired();
            entity.Property(x => x.ViewerUserId).IsRequired();
            entity.Property(x => x.ViewedAt).IsRequired();
            entity.HasIndex(x => new { x.CheckoutId, x.ViewedAt });
        });
        modelBuilder.Entity<ReservationCycleEntity>(entity =>
        {
            entity.ToTable("reservation_cycles");
            entity.HasKey(x => x.CycleId);
            entity.Property(x => x.CycleId).ValueGeneratedNever();
            entity.Property(x => x.Reason).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Actor).HasMaxLength(128);
            entity.Property(x => x.CorrelationId).HasMaxLength(128);
            entity.Property(x => x.PolicySource).HasMaxLength(64);
            entity.Property(x => x.ReservationIds).HasMaxLength(2048);
            entity.HasIndex(x => new { x.CheckoutId, x.CycleNumber }).IsUnique();
            entity.HasIndex(x => x.CorrelationId);
            entity.HasIndex(x => new { x.CheckoutId, x.Status });
        });
        modelBuilder.Entity<ReservationCycleEvent>(entity =>
        {
            entity.ToTable("reservation_cycle_events");
            entity.HasKey(x => x.EventId);
            entity.Property(x => x.EventId).ValueGeneratedNever();
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(48);
            entity.Property(x => x.Detail).HasMaxLength(256);
            entity.HasIndex(x => new { x.CheckoutId, x.OccurredAt });
        });
        modelBuilder.Entity<PendingPaymentCardHide>(entity =>
        {
            entity.ToTable("pending_payment_card_hides");
            entity.HasKey(x => x.HideId);
            entity.Property(x => x.HideId).ValueGeneratedNever();
            entity.HasIndex(x => new { x.OwnerUserId, x.CheckoutId }).IsUnique();
            entity.HasIndex(x => new { x.GuestCartId, x.CheckoutId }).IsUnique();
        });
        modelBuilder.Entity<CheckoutAbuseCustomerLock>(entity =>
        {
            entity.ToTable("checkout_abuse_customer_locks");
            entity.HasKey(x => x.CustomerId);
            entity.Property(x => x.CustomerId).ValueGeneratedNever();
        });
        modelBuilder.Entity<CheckoutReservationCommit>(entity =>
        {
            entity.ToTable("checkout_reservation_commits");
            entity.HasKey(x => x.EventId);
            entity.Property(x => x.EventId).ValueGeneratedNever();
            entity.Property(x => x.Source).HasMaxLength(64);
            entity.HasIndex(x => x.CheckoutId).IsUnique();
            entity.HasIndex(x => new { x.CustomerId, x.OccurredAt });
        });
        modelBuilder.Entity<CheckoutAbuseBlockEvent>(entity =>
        {
            entity.ToTable("checkout_abuse_block_events");
            entity.HasKey(x => x.EventId);
            entity.Property(x => x.EventId).ValueGeneratedNever();
            entity.Property(x => x.Kind).HasMaxLength(32);
            entity.HasIndex(x => new { x.CustomerId, x.OccurredAt });
        });
        modelBuilder.Entity<CheckoutProcess>(entity =>
        {
            entity.ToTable("checkout_processes");
            entity.HasKey(x => x.ProcessId);
            entity.Property(x => x.ProcessId).ValueGeneratedNever();
            entity.Property(x => x.SubmissionIdempotencyKey).HasMaxLength(128);
            entity.Property(x => x.CorrelationId).HasMaxLength(128);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.FailureCode).HasMaxLength(128);
            entity.HasIndex(x => x.SubmissionIdempotencyKey).IsUnique();
            entity.HasIndex(x => x.CartId);
            entity.HasIndex(x => x.CheckoutId);
            entity.HasIndex(x => x.CorrelationId);
        });
        modelBuilder.Entity<AcceptedPromotionIntent>(entity =>
        {
            entity.ToTable("accepted_promotion_intents", table =>
            {
                table.HasCheckConstraint("ck_order_promotion_compensation_binding",
                    "promotion_post_checkout_compensation_event_id IS NULL OR COALESCE(promotion_post_checkout_compensation_event_id <> promotion_post_checkout_operation_id AND promotion_post_checkout_compensation_event_id <> operation_id AND length(promotion_post_checkout_compensation_reference) = 86 AND promotion_post_checkout_compensation_reference ~ '^owner-compensation-v1:[0-9A-F]{64}$', false)");
                table.HasCheckConstraint("ck_order_promotion_post_checkout_compensation",
                    "(promotion_post_checkout_compensation_event_id IS NULL AND promotion_post_checkout_compensated_at IS NULL AND promotion_post_checkout_compensation_reference IS NULL) OR (promotion_post_checkout_compensation_event_id IS NOT NULL AND promotion_post_checkout_compensated_at IS NOT NULL AND promotion_post_checkout_compensation_reference IS NOT NULL AND promotion_post_checkout_operation_id IS NOT NULL AND promotion_post_checkout_decision_json->>'operation' = '1' AND promotion_post_checkout_compensation_event_id <> promotion_post_checkout_event_id AND promotion_post_checkout_compensation_event_id <> '00000000-0000-0000-0000-000000000000' AND length(promotion_post_checkout_compensation_reference) BETWEEN 1 AND 256)");
                table.HasCheckConstraint("ck_order_promotion_post_checkout",
                    "(promotion_post_checkout_operation_id IS NULL AND promotion_post_checkout_event_id IS NULL AND promotion_post_checkout_order_id IS NULL AND promotion_post_checkout_at IS NULL AND promotion_post_checkout_decision_json IS NULL AND promotion_post_checkout_receipt_json IS NULL) OR (promotion_post_checkout_operation_id IS NOT NULL AND promotion_post_checkout_event_id IS NOT NULL AND promotion_post_checkout_at IS NOT NULL AND promotion_post_checkout_decision_json IS NOT NULL AND promotion_post_checkout_operation_id <> operation_id AND promotion_post_checkout_operation_id <> '00000000-0000-0000-0000-000000000000' AND promotion_post_checkout_event_id <> '00000000-0000-0000-0000-000000000000' AND (promotion_post_checkout_order_id IS NULL OR promotion_post_checkout_order_id <> '00000000-0000-0000-0000-000000000000') AND status = 'Reserved' AND promotion_lifecycle_fenced_at IS NOT NULL AND promotion_checkout_created_at IS NOT NULL AND promotion_expiry_barrier_at IS NULL AND promotion_cancelled_at IS NULL)");
                table.HasCheckConstraint("ck_order_promotion_cancel_decision",
                    "(promotion_cancel_operation_id IS NULL AND promotion_cancel_event_id IS NULL AND promotion_cancelled_at IS NULL) OR (promotion_cancel_operation_id IS NOT NULL AND promotion_cancel_event_id IS NOT NULL AND promotion_cancelled_at IS NOT NULL AND promotion_cancel_operation_id <> operation_id AND promotion_cancel_operation_id <> '00000000-0000-0000-0000-000000000000' AND promotion_cancel_event_id <> '00000000-0000-0000-0000-000000000000' AND status IN ('CompensationPending','Released') AND promotion_expiry_barrier_at IS NULL AND promotion_checkout_created_at IS NULL AND promotion_lifecycle_fenced_at IS NOT NULL)");
                table.HasCheckConstraint("ck_order_promotion_intents_versions",
                    "cart_version > 0 AND intent_schema_version > 0 AND policy_version > 0");
                table.HasCheckConstraint("ck_order_promotion_intents_ids",
                    "operation_id <> '00000000-0000-0000-0000-000000000000' AND claim_id <> '00000000-0000-0000-0000-000000000000' AND checkout_id <> '00000000-0000-0000-0000-000000000000' AND customer_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'");
                table.HasCheckConstraint("ck_order_promotion_intents_status",
                    "status IN ('Accepted','ReservePending','Reserved','CompensationPending','Released','Rejected')");
                table.HasCheckConstraint("ck_order_promotion_intents_reserve_outcome",
                    "((status IN ('Accepted','ReservePending') AND promotion_reserve_receipt_json IS NULL) OR (status IN ('Reserved','CompensationPending','Released','Rejected') AND promotion_reserve_receipt_json IS NOT NULL)) AND (status <> 'Rejected' OR (last_failure_code IS NOT NULL AND length(last_failure_code) > 0))");
            });
            entity.HasKey(x => x.IntentId);
            entity.Property(x => x.IntentId).ValueGeneratedNever();
            entity.Property(x => x.OperationId).IsRequired();
            entity.Property(x => x.IntentSchemaVersion).IsRequired();
            entity.Property(x => x.ActorUserId).IsRequired();
            entity.Property(x => x.ClaimId).IsRequired();
            entity.Property(x => x.CommerceScope).HasMaxLength(256);
            entity.Property(x => x.AcceptedPlanFingerprint).HasMaxLength(256);
            entity.Property(x => x.AcceptedSelectionsJson).HasColumnType("jsonb");
            entity.Property(x => x.Status).HasMaxLength(32);
            entity.Property(x => x.PromotionReserveReceiptJson).HasColumnType("jsonb");
            entity.Property(x => x.PromotionReleaseReceiptJson).HasColumnType("jsonb");
            entity.Property(x => x.LastFailureCode).HasMaxLength(128);
            entity.Property(x => x.PromotionLifecycleFencedAt).HasDefaultValueSql("clock_timestamp()");
            entity.Property(x => x.PromotionPostCheckoutCompensationReference).HasMaxLength(256);
            entity.HasIndex(x => x.PromotionPostCheckoutCompensationEventId).IsUnique().HasDatabaseName("ux_order_promotion_post_checkout_compensation")
                .HasFilter("promotion_post_checkout_compensation_event_id IS NOT NULL");
            entity.Property(x => x.PromotionPostCheckoutDecisionJson).HasColumnType("jsonb");
            entity.Property(x => x.PromotionPostCheckoutReceiptJson).HasColumnType("jsonb");
            entity.HasIndex(x => x.PromotionPostCheckoutOperationId).IsUnique().HasDatabaseName("ux_order_promotion_post_checkout_operation")
                .HasFilter("promotion_post_checkout_operation_id IS NOT NULL");
            entity.HasIndex(x => x.PromotionPostCheckoutEventId).IsUnique().HasDatabaseName("ux_order_promotion_post_checkout_event")
                .HasFilter("promotion_post_checkout_event_id IS NOT NULL");
            entity.HasIndex(x => x.PromotionCancelOperationId).IsUnique().HasDatabaseName("ux_order_promotion_cancel_operation")
                .HasFilter("promotion_cancel_operation_id IS NOT NULL");
            entity.HasIndex(x => x.PromotionCancelEventId).IsUnique().HasDatabaseName("ux_order_promotion_cancel_event")
                .HasFilter("promotion_cancel_event_id IS NOT NULL");
            entity.HasIndex(x => x.OperationId).IsUnique();
            entity.HasIndex(x => x.ClaimId).IsUnique();
            entity.HasIndex(x => x.CheckoutId).IsUnique();
            entity.HasIndex(x => new { x.CustomerId, x.StoreId, x.AcceptedAt });
        });
        OrderPromotionCheckoutCaptureMapping.Map(modelBuilder);
        OrderPromotionStockPreparationMapping.Map(modelBuilder);
        OrderHistoricalFinancialSnapshotMapping.Map(modelBuilder);

        OutboxMessageMapping.Map(modelBuilder, Schema);
    }

    /// <summary>
    /// نگاشت مشترک شاهد فشردهٔ گروه ارسال (TB-231): ستون‌های nullable در همان جدول گروه.
    /// همهٔ ستون‌ها nullable هستند تا گروه‌های قدیمی بدون شاهد معتبر بمانند.
    /// </summary>
    private static void ConfigureAcceptedEvidence<TEntity>(
        OwnedNavigationBuilder<TEntity, ShippingGroupAcceptedEvidence> owned)
        where TEntity : class
    {
        owned.Property(x => x.SnapshotId).HasColumnName("accepted_snapshot_id");
        owned.Property(x => x.DraftId).HasColumnName("accepted_draft_id");
        owned.Property(x => x.SourceRevision).HasColumnName("accepted_source_revision");
        owned.Property(x => x.FormatVersion).HasColumnName("accepted_format_version");
        owned.Property(x => x.SelectionVersion).HasColumnName("accepted_selection_version");
        owned.Property(x => x.AreaGroupId).HasColumnName("accepted_area_group_id");
        owned.Property(x => x.RateRowId).HasColumnName("accepted_rate_row_id");
        owned.Property(x => x.ShippingTypeId).HasColumnName("accepted_shipping_type_id");
        owned.Property(x => x.FreightAmount).HasColumnName("accepted_freight_amount").HasPrecision(18, 2);
        owned.Property(x => x.PackagingAmount).HasColumnName("accepted_packaging_amount").HasPrecision(18, 2);
        owned.Property(x => x.Currency)
            .HasColumnName("accepted_currency")
            .HasMaxLength(ShippingGroupAcceptedEvidence.MaxCurrencyLength);
        owned.Property(x => x.PayableAtCheckoutAmount)
            .HasColumnName("accepted_payable_at_checkout_amount")
            .HasPrecision(18, 2);
        owned.Property(x => x.CarrierCollectAmount)
            .HasColumnName("accepted_carrier_collect_amount")
            .HasPrecision(18, 2);
        owned.Property(x => x.ReceivingDate).HasColumnName("accepted_receiving_date");
        owned.Property(x => x.ReceivingOpenTicks).HasColumnName("accepted_receiving_open_ticks");
        owned.Property(x => x.ReceivingCloseTicks).HasColumnName("accepted_receiving_close_ticks");
        owned.Property(x => x.ReceivingTimeZone)
            .HasColumnName("accepted_receiving_time_zone")
            .HasMaxLength(ShippingGroupAcceptedEvidence.MaxTimeZoneLength);
        owned.Property(x => x.MinimumDeliveryDays).HasColumnName("accepted_minimum_delivery_days");
        owned.Property(x => x.MaximumDeliveryDays).HasColumnName("accepted_maximum_delivery_days");

        owned.OwnsOne(
            x => x.Owner,
            owner =>
            {
                owner.Property(x => x.Kind)
                    .HasColumnName("accepted_owner_kind")
                    .HasConversion<int>();
                owner.Property(x => x.TenantKey)
                    .HasColumnName("accepted_owner_tenant_key")
                    .HasMaxLength(ShippingGroupOwner.MaxTenantKeyLength);
                owner.Property(x => x.SellerPartyId)
                    .HasColumnName("accepted_owner_seller_party_id");
            });
        owned.Navigation(x => x.Owner).IsRequired();
        owned.OwnsOne(
            x => x.CarrierQuote,
            carrier =>
            {
                carrier.Property(x => x.ProviderCode)
                    .HasColumnName("accepted_carrier_provider_code")
                    .HasMaxLength(ShippingGroupAcceptedCarrierQuote.MaxProviderCodeLength);
                carrier.Property(x => x.AccountId).HasColumnName("accepted_carrier_account_id");
                carrier.Property(x => x.ConfigurationVersion).HasColumnName("accepted_carrier_configuration_version");
                carrier.Property(x => x.ServiceCode)
                    .HasColumnName("accepted_carrier_service_code")
                    .HasMaxLength(ShippingGroupAcceptedCarrierQuote.MaxProviderCodeLength);
                carrier.Property(x => x.QuoteInputIdentity)
                    .HasColumnName("accepted_carrier_quote_input_identity")
                    .HasMaxLength(ShippingGroupAcceptedCarrierQuote.MaxIdentityLength);
                carrier.Property(x => x.Currency)
                    .HasColumnName("accepted_carrier_quote_currency")
                    .HasMaxLength(ShippingGroupAcceptedEvidence.MaxCurrencyLength);
                carrier.Property(x => x.FinalAmount).HasColumnName("accepted_carrier_final_amount").HasPrecision(18, 2);
                carrier.Property(x => x.TransportationAmount).HasColumnName("accepted_carrier_transport_amount").HasPrecision(18, 2);
                carrier.Property(x => x.TaxAmount).HasColumnName("accepted_carrier_tax_amount").HasPrecision(18, 2);
                carrier.Property(x => x.PackagingAmount).HasColumnName("accepted_carrier_packaging_component").HasPrecision(18, 2);
                carrier.Property(x => x.PickupAmount).HasColumnName("accepted_carrier_pickup_amount").HasPrecision(18, 2);
                carrier.Property(x => x.DeliveryAmount).HasColumnName("accepted_carrier_delivery_amount").HasPrecision(18, 2);
                carrier.Property(x => x.IssuedAtUtc).HasColumnName("accepted_carrier_issued_at");
                carrier.Property(x => x.FreshUntilUtc).HasColumnName("accepted_carrier_fresh_until");
                carrier.Property(x => x.OriginLocationCode)
                    .HasColumnName("accepted_carrier_origin_location_code")
                    .HasMaxLength(ShippingGroupAcceptedCarrierQuote.MaxLocationCodeLength);
                carrier.Property(x => x.DestinationLocationCode)
                    .HasColumnName("accepted_carrier_destination_location_code")
                    .HasMaxLength(ShippingGroupAcceptedCarrierQuote.MaxLocationCodeLength);
                carrier.Property(x => x.WeightGrams).HasColumnName("accepted_carrier_weight_grams").HasPrecision(18, 2);
                carrier.Property(x => x.DeclaredValue).HasColumnName("accepted_carrier_declared_value").HasPrecision(18, 2);
                carrier.Property(x => x.LengthCentimeters).HasColumnName("accepted_carrier_length_cm").HasPrecision(18, 2);
                carrier.Property(x => x.WidthCentimeters).HasColumnName("accepted_carrier_width_cm").HasPrecision(18, 2);
                carrier.Property(x => x.HeightCentimeters).HasColumnName("accepted_carrier_height_cm").HasPrecision(18, 2);
                carrier.Property(x => x.ProviderReference)
                    .HasColumnName("accepted_carrier_provider_reference")
                    .HasMaxLength(ShippingGroupAcceptedCarrierQuote.MaxReferenceLength);
            });
        owned.Navigation(x => x.CarrierQuote).IsRequired(false);

        // TB-256: the planned dispatch (carrier handoff) is a compact owned value with explicit
        // provenance columns. Every column is nullable so historical groups without a carrier calendar
        // keep decoding as "no planned dispatch".
        owned.OwnsOne(
            x => x.PlannedDispatch,
            dispatch =>
            {
                dispatch.Property(x => x.HandoffDate).HasColumnName("accepted_dispatch_handoff_date");
                dispatch.Property(x => x.HandoffOpenTicks).HasColumnName("accepted_dispatch_open_ticks");
                dispatch.Property(x => x.HandoffCloseTicks).HasColumnName("accepted_dispatch_close_ticks");
                dispatch.Property(x => x.HandoffTimeZone)
                    .HasColumnName("accepted_dispatch_time_zone")
                    .HasMaxLength(ShippingGroupAcceptedEvidence.MaxTimeZoneLength);
                dispatch.Property(x => x.TransportWorkingDays).HasColumnName("accepted_dispatch_transport_days");
                dispatch.Property(x => x.PolicyVersion).HasColumnName("accepted_dispatch_policy_version");
                dispatch.Property(x => x.ScheduleSnapshotId).HasColumnName("accepted_dispatch_snapshot_id");
                dispatch.Property(x => x.ScheduleSourceRevision).HasColumnName("accepted_dispatch_source_revision");
                // TB-264: backward-derived operational deadlines (UTC). Nullable so historical groups and
                // methods without an explicit timing policy keep decoding as "no deadline".
                dispatch.Property(x => x.PreparationStartUtc).HasColumnName("accepted_dispatch_preparation_start_utc");
                dispatch.Property(x => x.TransferDepartureUtc).HasColumnName("accepted_dispatch_transfer_departure_utc");
                dispatch.Property(x => x.HandoffDeadlineUtc).HasColumnName("accepted_dispatch_handoff_deadline_utc");
                dispatch.Property(x => x.PreparationMinutes).HasColumnName("accepted_dispatch_preparation_minutes");
                dispatch.Property(x => x.HandoffMinutes).HasColumnName("accepted_dispatch_handoff_minutes");
            });
        owned.Navigation(x => x.PlannedDispatch).IsRequired(false);
    }
}

/// <summary>
/// کارخانهٔ design-time مهاجرت Order.
/// </summary>
public sealed class OrderDbContextFactory : IDesignTimeDbContextFactory<OrderDbContext>
{
    /// <inheritdoc />
    public OrderDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>();
        ToobaNpgsql.ConfigureModuleContext(
            options,
            ToobaNpgsql.DesignTimeConnectionString(),
            OrderDbContext.Schema,
            typeof(OrderDbContext));
        return new OrderDbContext(options.Options);
    }
}
