using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

/// <summary>
/// Additive S11 campaign contract mapping in schema promotion. Mirrors the frozen migration
/// 20261221010000_PromotionS11ContractFreeze; no existing table is modified.
/// </summary>
internal static class CampaignContractMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignContractRevision>(b =>
        {
            b.ToTable("campaign_contract_revisions", t =>
            {
                t.HasCheckConstraint("ck_ccr_version", "contract_version = 1");
                t.HasCheckConstraint("ck_ccr_number", "revision_number >= 1");
                t.HasCheckConstraint("ck_ccr_lifecycle", "lifecycle IN ('draft','confirmed','published','active','expired','withdrawn','superseded')");
                t.HasCheckConstraint("ck_ccr_name", "char_length(btrim(name)) BETWEEN 1 AND 256");
                t.HasCheckConstraint("ck_ccr_profile", "localized_names_json IS NULL OR jsonb_typeof(localized_names_json) = 'object'");
                t.HasCheckConstraint("ck_ccr_description", "description IS NULL OR char_length(description) <= 2000");
                t.HasCheckConstraint("ck_ccr_owner", "seller_party_id IS NULL OR seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_ccr_market", "market IS NULL OR (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market))");
                t.HasCheckConstraint("ck_ccr_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_ccr_window", "effective_to IS NULL OR effective_to > effective_from");
                t.HasCheckConstraint("ck_ccr_deadline", "participation_deadline IS NULL OR participation_deadline < effective_from");
                t.HasCheckConstraint("ck_ccr_fingerprint", "terms_fingerprint ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_ccr_timestamps", "updated_at >= created_at");
            });
            b.HasKey(x => x.RevisionId).HasName("pk_campaign_contract_revisions");
            b.Property(x => x.RevisionId).ValueGeneratedNever();
            b.Property(x => x.ContractVersion).ValueGeneratedNever();
            b.Property(x => x.Lifecycle).HasMaxLength(16).IsRequired();
            b.Property(x => x.Name).HasMaxLength(256).IsRequired();
            b.Property(x => x.LocalizedNamesJson).HasColumnType("jsonb");
            b.Property(x => x.Description).HasMaxLength(2000);
            b.Property(x => x.Market).HasMaxLength(16);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.TermsFingerprint).HasMaxLength(128).IsRequired();
            b.HasIndex(x => new { x.CampaignId, x.RevisionNumber }).IsUnique().HasDatabaseName("ux_campaign_contract_revisions_number");
            b.HasIndex(x => x.CampaignId).IsUnique().HasFilter("lifecycle = 'draft'").HasDatabaseName("ux_campaign_contract_revisions_draft");
            b.HasIndex(x => new { x.Lifecycle, x.EffectiveFrom }).HasDatabaseName("ix_campaign_contract_revisions_lifecycle");
            b.HasIndex(x => new { x.CampaignId, x.Lifecycle }).HasDatabaseName("ix_campaign_contract_revisions_campaign");
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_ccr_campaigns");
        });

        modelBuilder.Entity<CampaignContractTransition>(b =>
        {
            b.ToTable("campaign_contract_transitions", t =>
            {
                t.HasCheckConstraint("ck_contract_transitions_from", "from_status IS NULL OR from_status IN ('draft','confirmed','published','active','expired','withdrawn','superseded')");
                t.HasCheckConstraint("ck_contract_transitions_to", "to_status IN ('draft','confirmed','published','active','expired','withdrawn','superseded')");
                t.HasCheckConstraint("ck_contract_transitions_actor", "actor_party_id IS NULL OR actor_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_contract_transitions_fp", "terms_fingerprint IS NULL OR terms_fingerprint ~ '^[0-9a-f]{64}$'");
            });
            b.HasKey(x => x.TransitionId).HasName("pk_campaign_contract_transitions");
            b.Property(x => x.TransitionId).ValueGeneratedNever();
            b.Property(x => x.FromStatus).HasMaxLength(16);
            b.Property(x => x.ToStatus).HasMaxLength(16).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(256);
            b.Property(x => x.TermsFingerprint).HasMaxLength(128);
            b.HasIndex(x => new { x.RevisionId, x.OccurredAt }).HasDatabaseName("ix_contract_transitions_revision");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_contract_transitions_revision");
        });

        modelBuilder.Entity<CampaignBenefit>(b =>
        {
            b.ToTable("campaign_benefits", t =>
            {
                t.HasCheckConstraint("ck_cb_order", "benefit_order >= 0");
                t.HasCheckConstraint("ck_cb_form", "form IN ('single','tiered')");
                t.HasCheckConstraint("ck_cb_family", "(form = 'single' AND family IN ('percentage_off','fixed_amount_off','set_price','gift_product','gift_bundle','gift_choice','shipping_discount','cashback','loyalty_points')) OR (form = 'tiered' AND family IS NULL)");
                t.HasCheckConstraint("ck_cb_tier_basis", "(form = 'tiered' AND tier_basis IN ('quantity','spend')) OR (form = 'single' AND tier_basis IS NULL)");
                t.HasCheckConstraint("ck_cb_tier_mode", "(form = 'tiered' AND tier_mode IN ('final','cumulative')) OR (form = 'single' AND tier_mode IS NULL)");
                t.HasCheckConstraint("ck_cb_quantity_precision", "(form = 'tiered' AND tier_basis = 'quantity' AND quantity_precision IS NOT NULL AND quantity_precision BETWEEN 0 AND 9) OR (form = 'tiered' AND (tier_basis IS DISTINCT FROM 'quantity') AND quantity_precision IS NULL) OR (form = 'single' AND quantity_precision IS NULL)");
                t.HasCheckConstraint("ck_cb_receipt_mode", "receipt_mode IS NULL OR receipt_mode IN ('once','repeating')");
                t.HasCheckConstraint("ck_cb_repeat_step", "repeat_step IS NULL OR repeat_step > 0");
                t.HasCheckConstraint("ck_cb_repeat_cap", "repeat_cap IS NULL OR repeat_cap >= 1");
                t.HasCheckConstraint("ck_cb_percentage_bps", "percentage_bps IS NULL OR percentage_bps BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_cb_amount_minor", "amount_minor IS NULL OR amount_minor > 0");
                t.HasCheckConstraint("ck_cb_fixed_mode", "fixed_mode IS NULL OR fixed_mode IN ('total','per_unit','repeating_combination')");
                t.HasCheckConstraint("ck_cb_scoped_price_matrix", "(set_price_scope_mode IS NULL AND set_price_scope_binding IS NULL) OR (set_price_scope_mode IS NOT NULL AND set_price_scope_mode = 'items' AND set_price_scope_binding IS NOT NULL AND set_price_scope_binding ~ '^[a-f0-9]{64}$' AND form = 'single' AND family IS NOT NULL AND family = 'set_price' AND set_price_variant IS NOT NULL AND set_price_variant = 'unit')");
                t.HasCheckConstraint("ck_cb_set_price_variant", "set_price_variant IS NULL OR set_price_variant IN ('unit','bundle')");
                t.HasCheckConstraint("ck_cb_bundle_id", "bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_cb_bundle_revision", "bundle_revision IS NULL OR bundle_revision >= 1");
                t.HasCheckConstraint("ck_cb_bundle_mode", "bundle_composition_mode IS NULL OR bundle_composition_mode IN ('fixed_all_of','choose_n')");
                t.HasCheckConstraint("ck_cb_choose_n_count", "choose_n_count IS NULL OR choose_n_count >= 1");
                t.HasCheckConstraint("ck_cb_choose_n_presence", "(bundle_composition_mode = 'choose_n') = (choose_n_count IS NOT NULL)");
                t.HasCheckConstraint("ck_cb_bundle_price", "bundle_price_minor IS NULL OR bundle_price_minor > 0");
                t.HasCheckConstraint("ck_cb_choose_count", "choose_count IS NULL OR choose_count >= 1");
                t.HasCheckConstraint("ck_cb_shipping_kind", "shipping_discount_kind IS NULL OR shipping_discount_kind IN ('free','percentage','fixed')");
                t.HasCheckConstraint("ck_cb_shipping_scope", "shipping_method_scope IS NULL OR shipping_method_scope IN ('all_authorized','selected')");
                t.HasCheckConstraint("ck_cb_shipping_pct", "shipping_percentage_bps IS NULL OR shipping_percentage_bps BETWEEN 1 AND 10000");
                t.HasCheckConstraint("ck_cb_shipping_amount", "shipping_amount_minor IS NULL OR shipping_amount_minor > 0");
                t.HasCheckConstraint("ck_cb_credit_version", "credit_version IS NULL OR credit_version = 2");
                t.HasCheckConstraint("ck_cb_credit_kind", "credit_kind IS NULL OR credit_kind IN ('percentage','fixed')");
                t.HasCheckConstraint("ck_cb_credit_pct", "credit_percentage_bps IS NULL OR credit_percentage_bps BETWEEN 1 AND 10000");
                t.HasCheckConstraint("ck_cb_credit_amount", "credit_amount_minor IS NULL OR credit_amount_minor > 0");
                t.HasCheckConstraint("ck_cb_credit_expiry", "credit_expiry_kind IS NULL OR credit_expiry_kind IN ('never','days')");
                t.HasCheckConstraint("ck_cb_credit_days", "credit_expiry_days IS NULL OR credit_expiry_days >= 1");
                t.HasCheckConstraint("ck_cb_loyalty_version", "loyalty_version IS NULL OR loyalty_version = 2");
                t.HasCheckConstraint("ck_cb_loyalty_mode", "loyalty_award_mode IS NULL OR loyalty_award_mode IN ('fixed','per_spend_increment')");
                t.HasCheckConstraint("ck_cb_loyalty_points", "loyalty_fixed_points IS NULL OR loyalty_fixed_points >= 1");
                t.HasCheckConstraint("ck_cb_loyalty_increment", "loyalty_increment_minor IS NULL OR loyalty_increment_minor > 0");
                t.HasCheckConstraint("ck_cb_loyalty_per", "loyalty_points_per_increment IS NULL OR loyalty_points_per_increment >= 1");
                t.HasCheckConstraint("ck_cb_family_required", "(form = 'single' AND family = 'percentage_off' AND receipt_mode IS NOT NULL AND percentage_bps IS NOT NULL) OR (form = 'single' AND family = 'fixed_amount_off' AND receipt_mode IS NOT NULL AND amount_minor IS NOT NULL AND fixed_mode IS NOT NULL) OR (form = 'single' AND family = 'set_price' AND receipt_mode IS NOT NULL AND set_price_variant IS NOT NULL AND ((set_price_variant = 'unit' AND bundle_id IS NULL AND bundle_revision IS NULL AND bundle_composition_mode IS NULL AND bundle_price_minor IS NULL) OR (set_price_variant = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_composition_mode IS NOT NULL AND bundle_price_minor IS NOT NULL))) OR (form = 'single' AND family IN ('gift_product','gift_bundle') AND receipt_mode IS NOT NULL AND choose_count IS NULL) OR (form = 'single' AND family = 'gift_choice' AND receipt_mode IS NOT NULL AND choose_count = 1) OR (form = 'single' AND family = 'shipping_discount' AND receipt_mode IS NOT NULL AND shipping_discount_kind IS NOT NULL AND shipping_method_scope IS NOT NULL AND ((shipping_discount_kind = 'free' AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NULL) OR (shipping_discount_kind = 'percentage' AND shipping_percentage_bps IS NOT NULL AND shipping_amount_minor IS NULL) OR (shipping_discount_kind = 'fixed' AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NOT NULL))) OR (form = 'single' AND family = 'cashback' AND receipt_mode IS NOT NULL AND credit_version = 2 AND credit_kind IS NOT NULL AND credit_expiry_kind IS NOT NULL AND ((credit_kind = 'percentage' AND credit_percentage_bps IS NOT NULL AND credit_amount_minor IS NULL) OR (credit_kind = 'fixed' AND credit_percentage_bps IS NULL AND credit_amount_minor IS NOT NULL)) AND ((credit_expiry_kind = 'never' AND credit_expiry_days IS NULL) OR (credit_expiry_kind = 'days' AND credit_expiry_days IS NOT NULL))) OR (form = 'single' AND family = 'loyalty_points' AND receipt_mode IS NOT NULL AND loyalty_version = 2 AND loyalty_award_mode IS NOT NULL AND ((loyalty_award_mode = 'fixed' AND loyalty_fixed_points IS NOT NULL AND loyalty_increment_minor IS NULL AND loyalty_points_per_increment IS NULL) OR (loyalty_award_mode = 'per_spend_increment' AND loyalty_fixed_points IS NULL AND loyalty_increment_minor IS NOT NULL AND loyalty_points_per_increment IS NOT NULL))) OR (form = 'tiered' AND family IS NULL AND tier_basis IS NOT NULL AND tier_mode IS NOT NULL AND percentage_bps IS NULL AND amount_minor IS NULL AND fixed_mode IS NULL AND set_price_variant IS NULL AND bundle_id IS NULL AND bundle_revision IS NULL AND bundle_composition_mode IS NULL AND choose_n_count IS NULL AND bundle_price_minor IS NULL AND choose_count IS NULL AND shipping_discount_kind IS NULL AND shipping_method_scope IS NULL AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NULL AND credit_version IS NULL AND credit_kind IS NULL AND credit_percentage_bps IS NULL AND credit_amount_minor IS NULL AND credit_expiry_kind IS NULL AND credit_expiry_days IS NULL AND loyalty_version IS NULL AND loyalty_award_mode IS NULL AND loyalty_fixed_points IS NULL AND loyalty_increment_minor IS NULL AND loyalty_points_per_increment IS NULL)");
                t.HasCheckConstraint("ck_cb_receipt_consistency", "(form = 'single' AND (family IN ('percentage_off','gift_choice','shipping_discount','cashback','loyalty_points') OR (family = 'set_price' AND set_price_variant = 'unit') OR (family = 'fixed_amount_off' AND fixed_mode IN ('total','per_unit'))) AND receipt_mode = 'once' AND repeat_step IS NULL AND repeat_cap IS NULL) OR (form = 'single' AND family = 'set_price' AND set_price_variant = 'bundle' AND receipt_mode IN ('once','repeating') AND repeat_step IS NULL AND (receipt_mode = 'repeating' OR repeat_cap IS NULL)) OR (form = 'single' AND family IN ('gift_product','gift_bundle') AND ((receipt_mode = 'once' AND repeat_step IS NULL AND repeat_cap IS NULL) OR (receipt_mode = 'repeating' AND repeat_step IS NOT NULL))) OR (form = 'single' AND family = 'fixed_amount_off' AND fixed_mode = 'repeating_combination' AND receipt_mode = 'repeating' AND repeat_step IS NULL) OR (form = 'tiered' AND receipt_mode IS NULL AND repeat_step IS NULL AND repeat_cap IS NULL)");
            });
            b.HasKey(x => x.BenefitId).HasName("pk_campaign_benefits");
            b.Property(x => x.BenefitId).ValueGeneratedNever();
            b.Property(x => x.Form).HasMaxLength(16).IsRequired();
            b.Property(x => x.Family).HasMaxLength(24);
            b.Property(x => x.TierBasis).HasMaxLength(16);
            b.Property(x => x.TierMode).HasMaxLength(16);
            b.Property(x => x.ReceiptMode).HasMaxLength(16);
            b.Property(x => x.RepeatStep).HasPrecision(20, 6);
            b.Property(x => x.FixedMode).HasMaxLength(24);
            b.Property(x => x.SetPriceVariant).HasMaxLength(16);
            b.Property(x => x.SetPriceScopeMode).HasMaxLength(16);
            b.Property(x => x.SetPriceScopeBinding).HasMaxLength(64);
            b.Property(x => x.BundleCompositionMode).HasMaxLength(16);
            b.Property(x => x.ShippingDiscountKind).HasMaxLength(16);
            b.Property(x => x.ShippingMethodScope).HasMaxLength(16);
            b.Property(x => x.CreditKind).HasMaxLength(16);
            b.Property(x => x.CreditExpiryKind).HasMaxLength(8);
            b.Property(x => x.LoyaltyAwardMode).HasMaxLength(24);
            b.HasIndex(x => new { x.RevisionId, x.BenefitId }).IsUnique().HasDatabaseName("ux_campaign_benefits_revision_benefit");
            b.HasIndex(x => new { x.BenefitId, x.TierBasis }).IsUnique().HasDatabaseName("ux_campaign_benefits_tier_basis");
            b.HasIndex(x => new { x.RevisionId, x.BenefitOrder }).IsUnique().HasDatabaseName("ux_campaign_benefits_revision_order");
            b.HasIndex(x => new { x.RevisionId, x.BenefitOrder }).HasDatabaseName("ix_campaign_benefits_revision");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_cb_revisions");
        });

        modelBuilder.Entity<CampaignBenefitGiftItem>(b =>
        {
            b.ToTable("campaign_benefit_gift_items", t =>
            {
                t.HasCheckConstraint("ck_gift_items_order", "row_order >= 0");
                t.HasCheckConstraint("ck_gift_items_kind", "row_kind IN ('offer','bundle')");
                t.HasCheckConstraint("ck_gift_items_identity", "(row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND offer_id IS NOT NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)");
                t.HasCheckConstraint("ck_gift_items_quantity", "quantity > 0");
                t.HasCheckConstraint("ck_gift_items_offer", "offer_id IS NULL OR offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_items_bundle", "bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_items_supplier", "supplier_party_id IS NULL OR supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
            b.HasKey(x => x.GiftItemId).HasName("pk_campaign_benefit_gift_items");
            b.Property(x => x.GiftItemId).ValueGeneratedNever();
            b.Property(x => x.RowKind).HasMaxLength(8).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(20, 6);
            b.HasIndex(x => new { x.BenefitId, x.OfferId }).IsUnique().HasFilter("row_kind = 'offer'").HasDatabaseName("ux_gift_items_offer");
            b.HasIndex(x => new { x.BenefitId, x.BundleId, x.BundleRevision }).IsUnique().HasFilter("row_kind = 'bundle'").HasDatabaseName("ux_gift_items_bundle");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId, x.RowOrder }).HasDatabaseName("ix_gift_items_benefit");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_items_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_items_revision");
        });

        modelBuilder.Entity<CampaignBenefitSetPriceTarget>(b =>
        {
            b.ToTable("campaign_benefit_set_price_targets", t =>
            {
                t.HasCheckConstraint("ck_sp_targets_price", "special_price_minor > 0");
                t.HasCheckConstraint("ck_sp_targets_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_sp_targets_offer", "((target_kind IS NULL OR target_kind = 'offer') AND offer_id IS NOT NULL AND offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND bundle_id IS NULL AND bundle_revision IS NULL) OR (target_kind IS NOT NULL AND target_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid AND bundle_revision IS NOT NULL AND bundle_revision > 0)");
                t.HasCheckConstraint("ck_sp_targets_order", "target_order >= 0");
            });
            b.HasKey(x => x.TargetId).HasName("pk_campaign_benefit_set_price_targets");
            b.Property(x => x.TargetId).ValueGeneratedNever();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.TargetKind).HasMaxLength(8);
            b.HasIndex(x => new { x.BenefitId, x.OfferId }).IsUnique().HasDatabaseName("ux_sp_targets_benefit_offer");
            b.HasIndex(x => new { x.BenefitId, x.BundleId, x.BundleRevision }).IsUnique()
                .HasDatabaseName("ux_sp_targets_benefit_bundle");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId, x.TargetOrder }).HasDatabaseName("ix_sp_targets_benefit");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_sp_targets_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_sp_targets_revision");
        });

        modelBuilder.Entity<CampaignBenefitCombinationItem>(b =>
        {
            b.ToTable("campaign_benefit_combination_items", t =>
            {
                t.HasCheckConstraint("ck_combo_items_product", "product_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_combo_items_quantity", "required_quantity >= 1");
                t.HasCheckConstraint("ck_combo_items_order", "item_order >= 0");
            });
            b.HasKey(x => x.CombinationItemId).HasName("pk_campaign_benefit_combination_items");
            b.Property(x => x.CombinationItemId).ValueGeneratedNever();
            b.HasIndex(x => new { x.BenefitId, x.ProductId }).IsUnique().HasDatabaseName("ux_combo_items_benefit_product");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId, x.ItemOrder }).HasDatabaseName("ix_combo_items_benefit");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_combo_items_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_combo_items_revision");
        });

        modelBuilder.Entity<CampaignBenefitShippingMethod>(b =>
        {
            b.ToTable("campaign_benefit_shipping_methods", t =>
            {
                t.HasCheckConstraint("ck_shipping_methods_code", "char_length(method_code) BETWEEN 1 AND 64 AND method_code = btrim(method_code)");
                t.HasCheckConstraint("ck_shipping_methods_order", "method_order >= 0");
            });
            b.HasKey(x => new { x.BenefitId, x.MethodCode }).HasName("pk_campaign_benefit_shipping_methods");
            b.Property(x => x.MethodCode).HasMaxLength(64).IsRequired();
            b.HasIndex(x => new { x.RevisionId, x.BenefitId, x.MethodOrder }).HasDatabaseName("ix_shipping_methods_benefit");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_shipping_methods_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_shipping_methods_revision");
        });

        modelBuilder.Entity<CampaignBenefitTier>(b =>
        {
            b.ToTable("campaign_benefit_tiers", t =>
            {
                t.HasCheckConstraint("ck_tiers_basis", "basis IN ('quantity','spend')");
                t.HasCheckConstraint("ck_tiers_order", "tier_order >= 0");
                t.HasCheckConstraint("ck_tiers_bounds", "(basis = 'quantity' AND quantity_from IS NOT NULL AND quantity_to IS NOT NULL AND quantity_from > 0 AND quantity_to >= quantity_from AND spend_from_minor IS NULL AND spend_to_minor IS NULL) OR (basis = 'spend' AND spend_from_minor IS NOT NULL AND spend_to_minor IS NOT NULL AND spend_from_minor > 0 AND spend_to_minor >= spend_from_minor AND quantity_from IS NULL AND quantity_to IS NULL)");
            });
            b.HasKey(x => x.TierId).HasName("pk_campaign_benefit_tiers");
            b.Property(x => x.TierId).ValueGeneratedNever();
            b.Property(x => x.Basis).HasMaxLength(16).IsRequired();
            b.Property(x => x.QuantityFrom).HasPrecision(20, 6);
            b.Property(x => x.QuantityTo).HasPrecision(20, 6);
            b.HasIndex(x => new { x.BenefitId, x.TierOrder }).IsUnique().HasDatabaseName("ux_benefit_tiers_benefit_order");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId, x.TierOrder }).HasDatabaseName("ix_benefit_tiers_benefit");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tiers_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tiers_revision");
        });

        modelBuilder.Entity<CampaignBenefitTierComponent>(b =>
        {
            b.ToTable("campaign_benefit_tier_components", t =>
            {
                t.HasCheckConstraint("ck_tier_components_kind", "component_kind IN ('percentage','fixed')");
                t.HasCheckConstraint("ck_tier_components_percentage", "percentage_bps IS NULL OR percentage_bps BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_tier_components_amount", "amount_minor IS NULL OR amount_minor > 0");
                t.HasCheckConstraint("ck_tier_components_shape", "(component_kind = 'percentage' AND percentage_bps IS NOT NULL AND amount_minor IS NULL) OR (component_kind = 'fixed' AND percentage_bps IS NULL AND amount_minor IS NOT NULL)");
                t.HasCheckConstraint("ck_tier_components_order", "component_order >= 0");
            });
            b.HasKey(x => x.ComponentId).HasName("pk_campaign_benefit_tier_components");
            b.Property(x => x.ComponentId).ValueGeneratedNever();
            b.Property(x => x.ComponentKind).HasMaxLength(16).IsRequired();
            b.HasIndex(x => new { x.TierId, x.ComponentKind }).IsUnique().HasDatabaseName("ux_tier_components_tier_kind");
            b.HasIndex(x => new { x.RevisionId, x.TierId, x.ComponentOrder }).HasDatabaseName("ix_tier_components_tier");
            b.HasOne<CampaignBenefitTier>().WithMany().HasForeignKey(x => x.TierId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_components_tier");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_components_revision");
        });

        modelBuilder.Entity<CampaignBenefitTierGift>(b =>
        {
            b.ToTable("campaign_benefit_tier_gifts", t =>
            {
                t.HasCheckConstraint("ck_tier_gifts_order", "gift_order >= 0");
                t.HasCheckConstraint("ck_tier_gifts_kind", "row_kind IN ('offer','bundle')");
                t.HasCheckConstraint("ck_tier_gifts_identity", "(row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND offer_id IS NOT NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)");
                t.HasCheckConstraint("ck_tier_gifts_quantity", "quantity > 0");
                t.HasCheckConstraint("ck_tier_gifts_offer", "offer_id IS NULL OR offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_tier_gifts_bundle", "bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_tier_gifts_supplier", "supplier_party_id IS NULL OR supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
            b.HasKey(x => x.TierGiftId).HasName("pk_campaign_benefit_tier_gifts");
            b.Property(x => x.TierGiftId).ValueGeneratedNever();
            b.Property(x => x.RowKind).HasMaxLength(8).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(20, 6);
            b.HasIndex(x => new { x.TierId, x.OfferId }).IsUnique().HasFilter("row_kind = 'offer'").HasDatabaseName("ux_tier_gifts_offer");
            b.HasIndex(x => new { x.TierId, x.BundleId, x.BundleRevision }).IsUnique().HasFilter("row_kind = 'bundle'").HasDatabaseName("ux_tier_gifts_bundle");
            b.HasIndex(x => new { x.RevisionId, x.TierId, x.GiftOrder }).HasDatabaseName("ix_tier_gifts_tier");
            b.HasOne<CampaignBenefitTier>().WithMany().HasForeignKey(x => x.TierId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_gifts_tier");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_gifts_revision");
        });

        modelBuilder.Entity<CampaignFundingPlan>(b =>
        {
            b.ToTable("campaign_funding_plans", t =>
            {
                t.HasCheckConstraint("ck_funding_plans_scope", "plan_scope IN ('campaign_default','benefit_override')");
                t.HasCheckConstraint("ck_funding_plans_mode", "mode IN ('platform','seller','partner','shared')");
                t.HasCheckConstraint("ck_funding_plans_target", "(plan_scope = 'campaign_default' AND benefit_id IS NULL) OR (plan_scope = 'benefit_override' AND benefit_id IS NOT NULL)");
            });
            b.HasKey(x => x.PlanId).HasName("pk_campaign_funding_plans");
            b.Property(x => x.PlanId).ValueGeneratedNever();
            b.Property(x => x.PlanScope).HasMaxLength(24).IsRequired();
            b.Property(x => x.Mode).HasMaxLength(16).IsRequired();
            b.HasIndex(x => x.RevisionId).IsUnique().HasFilter("plan_scope = 'campaign_default'").HasDatabaseName("ux_funding_plans_default");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId }).IsUnique().HasFilter("plan_scope = 'benefit_override'").HasDatabaseName("ux_funding_plans_override");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_funding_plans_revision");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_funding_plans_revision");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_funding_plans_benefit");
        });

        modelBuilder.Entity<CampaignFundingAllocation>(b =>
        {
            b.ToTable("campaign_funding_allocations", t =>
            {
                t.HasCheckConstraint("ck_funding_alloc_order", "allocation_order >= 0");
                t.HasCheckConstraint("ck_funding_alloc_party_type", "party_type IN ('platform','seller','partner')");
                t.HasCheckConstraint("ck_funding_alloc_party", "party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_funding_alloc_share", "share_bps IS NULL OR share_bps BETWEEN 0 AND 10000");
            });
            b.HasKey(x => x.AllocationId).HasName("pk_campaign_funding_allocations");
            b.Property(x => x.AllocationId).ValueGeneratedNever();
            b.Property(x => x.PartyType).HasMaxLength(16).IsRequired();
            b.HasIndex(x => x.PlanId).IsUnique().HasFilter("party_type = 'platform'").HasDatabaseName("ux_funding_alloc_platform");
            b.HasIndex(x => x.PlanId).IsUnique().HasFilter("party_type = 'seller'").HasDatabaseName("ux_funding_alloc_seller");
            b.HasIndex(x => new { x.PlanId, x.PartyId }).IsUnique().HasFilter("party_type = 'partner' AND party_id IS NOT NULL").HasDatabaseName("ux_funding_alloc_partner");
            b.HasIndex(x => new { x.RevisionId, x.PlanId, x.AllocationOrder }).HasDatabaseName("ix_funding_alloc_plan");
            b.HasOne<CampaignFundingPlan>().WithMany().HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_funding_alloc_plan");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_funding_alloc_revision");
        });

        modelBuilder.Entity<CampaignGiftValuation>(b =>
        {
            b.ToTable("campaign_gift_valuations", t =>
            {
                t.HasCheckConstraint("ck_gift_val_status", "status IN ('pending_supplier','valued','blocked')");
                t.HasCheckConstraint("ck_gift_val_authority", "authority IS NULL OR authority IN ('marketplace','supplier')");
                t.HasCheckConstraint("ck_gift_val_target", "(gift_item_id IS NOT NULL AND tier_gift_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL)");
                t.HasCheckConstraint("ck_gift_val_basis", "valuation_basis IS NULL OR valuation_basis IN ('per_unit','per_package')");
                t.HasCheckConstraint("ck_gift_val_amount", "amount_minor IS NULL OR amount_minor > 0");
                t.HasCheckConstraint("ck_gift_val_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_gift_val_valued", "(status = 'valued' AND authority IS NOT NULL AND valuation_basis IS NOT NULL AND amount_minor IS NOT NULL AND currency IS NOT NULL AND approved_at IS NOT NULL) OR (status <> 'valued' AND amount_minor IS NULL AND currency IS NULL)");
                t.HasCheckConstraint("ck_gift_val_party_refs", "(authority_party_id IS NULL OR authority_party_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (approved_by_party_id IS NULL OR approved_by_party_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
                t.HasCheckConstraint("ck_gift_val_validity", "validity_days IS NULL OR validity_days >= 1");
            });
            b.HasKey(x => x.ValuationId).HasName("pk_campaign_gift_valuations");
            b.Property(x => x.ValuationId).ValueGeneratedNever();
            b.Property(x => x.Status).HasMaxLength(16).IsRequired();
            b.Property(x => x.Authority).HasMaxLength(16);
            b.Property(x => x.ValuationBasis).HasMaxLength(16);
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.AgreementRef).HasMaxLength(128);
            b.HasIndex(x => x.GiftItemId).IsUnique().HasFilter("gift_item_id IS NOT NULL").HasDatabaseName("ux_gift_val_gift_item");
            b.HasIndex(x => x.TierGiftId).IsUnique().HasFilter("tier_gift_id IS NOT NULL").HasDatabaseName("ux_gift_val_tier_gift");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId }).HasDatabaseName("ix_gift_val_revision");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_val_revision");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_val_benefit");
            b.HasOne<CampaignBenefitGiftItem>().WithMany().HasForeignKey(x => x.GiftItemId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_val_gift_item");
            b.HasOne<CampaignBenefitTierGift>().WithMany().HasForeignKey(x => x.TierGiftId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_val_tier_gift");
        });

        modelBuilder.Entity<CampaignGiftCommitment>(b =>
        {
            b.ToTable("campaign_gift_commitments", t =>
            {
                t.HasCheckConstraint("ck_gift_commitments_kind", "row_kind IN ('offer','bundle')");
                t.HasCheckConstraint("ck_gift_commitments_target", "(gift_item_id IS NOT NULL AND tier_gift_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL)");
                t.HasCheckConstraint("ck_gift_commitments_identity", "(row_kind = 'offer' AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)");
                t.HasCheckConstraint("ck_gift_commitments_refs", "commitment_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND plan_id <> '00000000-0000-0000-0000-000000000000'::uuid AND price_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_commitments_ids", "(gift_item_id IS NULL OR gift_item_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (tier_gift_id IS NULL OR tier_gift_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
                t.HasCheckConstraint("ck_gift_commitments_authority", "authority IN ('marketplace','supplier')");
                t.HasCheckConstraint("ck_gift_commitments_market", "char_length(market) BETWEEN 1 AND 16 AND market = btrim(market)");
                t.HasCheckConstraint("ck_gift_commitments_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_gift_commitments_currency_scale", "currency_decimal_places IS NOT NULL AND currency_decimal_places BETWEEN 0 AND 4");
                t.HasCheckConstraint("ck_gift_commitments_channel", "sales_channel BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_gift_commitments_amounts", "quantity > 0 AND unit_price_minor > 0 AND total_minor > 0 AND customer_charge_minor = 0");
            });
            b.HasKey(x => x.CommitmentId).HasName("pk_campaign_gift_commitments");
            b.Property(x => x.CommitmentId).ValueGeneratedNever();
            b.Property(x => x.RowKind).HasMaxLength(8).IsRequired();
            b.Property(x => x.Authority).HasMaxLength(16).IsRequired();
            b.Property(x => x.Market).HasMaxLength(16).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(20, 6);
            b.HasIndex(x => x.GiftItemId).IsUnique().HasFilter("gift_item_id IS NOT NULL").HasDatabaseName("ux_gift_commitments_gift_item");
            b.HasIndex(x => x.TierGiftId).IsUnique().HasFilter("tier_gift_id IS NOT NULL").HasDatabaseName("ux_gift_commitments_tier_gift");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_gift_commitments_revision");
            b.HasIndex(x => new { x.RevisionId, x.BenefitId }).HasDatabaseName("ix_gift_commitments_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitments_revision");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitments_benefit");
            b.HasOne<CampaignBenefitGiftItem>().WithMany().HasForeignKey(x => x.GiftItemId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitments_gift_item");
            b.HasOne<CampaignBenefitTierGift>().WithMany().HasForeignKey(x => x.TierGiftId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitments_tier_gift");
        });

        modelBuilder.Entity<CampaignGiftCommitmentShare>(b =>
        {
            b.ToTable("campaign_gift_commitment_shares", t =>
            {
                t.HasCheckConstraint("ck_gift_commitment_shares_order", "allocation_order >= 0");
                t.HasCheckConstraint("ck_gift_commitment_shares_type", "party_type IN ('platform','seller','partner')");
                t.HasCheckConstraint("ck_gift_commitment_shares_party", "party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_commitment_shares_bps", "share_bps BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_gift_commitment_shares_amount", "share_amount_minor >= 0");
            });
            b.HasKey(x => x.ShareId).HasName("pk_campaign_gift_commitment_shares");
            b.Property(x => x.ShareId).ValueGeneratedNever();
            b.Property(x => x.PartyType).HasMaxLength(16).IsRequired();
            b.HasIndex(x => new { x.CommitmentId, x.AllocationId }).IsUnique().HasDatabaseName("ux_gift_commitment_shares_alloc");
            b.HasIndex(x => new { x.CommitmentId, x.AllocationOrder }).IsUnique().HasDatabaseName("ux_gift_commitment_shares_order");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_gift_commitment_shares_revision");
            b.HasOne<CampaignGiftCommitment>().WithMany().HasForeignKey(x => x.CommitmentId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitment_shares_commitment");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitment_shares_revision");
            b.HasOne<CampaignFundingAllocation>().WithMany().HasForeignKey(x => x.AllocationId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_commitment_shares_allocation");
        });

        modelBuilder.Entity<CampaignGiftReplacementProposal>(b =>
        {
            b.ToTable("campaign_gift_replacement_proposals", t =>
            {
                t.HasCheckConstraint("ck_gift_replacement_proposals_version", "campaign_revision >= 1 AND proposal_version >= 1 AND version >= 1");
                t.HasCheckConstraint("ck_gift_replacement_proposals_status", "status IN ('pending','approved','rejected','withdrawn','invalidated')");
                t.HasCheckConstraint("ck_gift_replacement_proposals_kind", "original_row_kind IN ('offer','bundle') AND proposed_row_kind IN ('offer','bundle')");
                t.HasCheckConstraint("ck_gift_replacement_proposals_target", "(gift_item_id IS NOT NULL AND tier_gift_id IS NULL AND tier_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL AND tier_id IS NOT NULL)");
                t.HasCheckConstraint("ck_gift_replacement_proposals_original_identity", "(original_row_kind = 'offer' AND original_bundle_id IS NULL AND original_bundle_revision IS NULL) OR (original_row_kind = 'bundle' AND original_bundle_id IS NOT NULL AND original_bundle_revision IS NOT NULL AND original_bundle_revision >= 1)");
                t.HasCheckConstraint("ck_gift_replacement_proposals_proposed_identity", "(proposed_row_kind = 'offer' AND proposed_bundle_id IS NULL AND proposed_bundle_revision IS NULL) OR (proposed_row_kind = 'bundle' AND proposed_bundle_id IS NOT NULL AND proposed_bundle_revision IS NOT NULL AND proposed_bundle_revision >= 1)");
                t.HasCheckConstraint("ck_gift_replacement_proposals_refs", "proposal_id <> '00000000-0000-0000-0000-000000000000'::uuid AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND original_reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND proposed_reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND plan_id <> '00000000-0000-0000-0000-000000000000'::uuid AND proposed_price_id <> '00000000-0000-0000-0000-000000000000'::uuid AND submitted_by_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_replacement_proposals_authority", "authority IN ('marketplace','supplier')");
                t.HasCheckConstraint("ck_gift_replacement_proposals_market", "char_length(market) BETWEEN 1 AND 16 AND market = btrim(market)");
                t.HasCheckConstraint("ck_gift_replacement_proposals_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_gift_replacement_proposals_scale", "currency_decimal_places BETWEEN 0 AND 4 AND sales_channel BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_gift_replacement_proposals_amounts", "quantity > 0 AND proposed_unit_price_minor > 0 AND proposed_total_minor > 0 AND customer_charge_minor = 0");
                t.HasCheckConstraint("ck_gift_replacement_proposals_fingerprints", "terms_fingerprint ~ '^[0-9a-f]{64}$' AND original_terms_fingerprint ~ '^[0-9a-f]{64}$' AND proposed_terms_fingerprint ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_gift_replacement_proposals_timestamps", "response_deadline > submitted_at AND (decided_at IS NULL OR decided_at >= submitted_at)");
            });
            b.HasKey(x => x.ProposalId).HasName("pk_campaign_gift_replacement_proposals");
            b.Property(x => x.ProposalId).ValueGeneratedNever();
            b.Property(x => x.TermsFingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.OriginalTermsFingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.ProposedTermsFingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.Status).HasMaxLength(16).IsRequired();
            b.Property(x => x.OriginalRowKind).HasMaxLength(8).IsRequired();
            b.Property(x => x.ProposedRowKind).HasMaxLength(8).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(20, 6);
            b.Property(x => x.Authority).HasMaxLength(16).IsRequired();
            b.Property(x => x.Market).HasMaxLength(16).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.OriginalTermsJson).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.ProposedTermsJson).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => new { x.RequestId, x.ProposalVersion }).IsUnique().HasDatabaseName("ux_gift_replacement_proposals_request_version");
            b.HasIndex(x => x.RequestId).IsUnique().HasFilter("status = 'pending'").HasDatabaseName("ux_gift_replacement_proposals_pending");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_gift_replacement_proposals_revision");
            b.HasIndex(x => new { x.CampaignId, x.CampaignRevision, x.SellerPartyId }).HasDatabaseName("ix_gift_replacement_proposals_campaign_seller");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_proposals_revision");
            b.HasOne<CampaignParticipationRequest>().WithMany().HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_proposals_request");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_proposals_benefit");
            b.HasOne<CampaignBenefitGiftItem>().WithMany().HasForeignKey(x => x.GiftItemId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_proposals_gift_item");
            b.HasOne<CampaignBenefitTierGift>().WithMany().HasForeignKey(x => x.TierGiftId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_proposals_tier_gift");
        });

        modelBuilder.Entity<CampaignGiftReplacementAgreement>(b =>
        {
            b.ToTable("campaign_gift_replacement_agreements", t =>
            {
                t.HasCheckConstraint("ck_gift_replacement_agreements_version", "campaign_revision >= 1 AND proposal_version >= 1");
                t.HasCheckConstraint("ck_gift_replacement_agreements_kind", "row_kind IN ('offer','bundle')");
                t.HasCheckConstraint("ck_gift_replacement_agreements_target", "(gift_item_id IS NOT NULL AND tier_gift_id IS NULL AND tier_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL AND tier_id IS NOT NULL)");
                t.HasCheckConstraint("ck_gift_replacement_agreements_identity", "(row_kind = 'offer' AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)");
                t.HasCheckConstraint("ck_gift_replacement_agreements_refs", "agreement_id <> '00000000-0000-0000-0000-000000000000'::uuid AND proposal_id <> '00000000-0000-0000-0000-000000000000'::uuid AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND plan_id <> '00000000-0000-0000-0000-000000000000'::uuid AND price_id <> '00000000-0000-0000-0000-000000000000'::uuid AND approved_by_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_replacement_agreements_authority", "authority IN ('marketplace','supplier')");
                t.HasCheckConstraint("ck_gift_replacement_agreements_market", "char_length(market) BETWEEN 1 AND 16 AND market = btrim(market)");
                t.HasCheckConstraint("ck_gift_replacement_agreements_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_gift_replacement_agreements_scale", "currency_decimal_places BETWEEN 0 AND 4 AND sales_channel BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_gift_replacement_agreements_amounts", "quantity > 0 AND unit_price_minor > 0 AND total_minor > 0 AND customer_charge_minor = 0");
                t.HasCheckConstraint("ck_gift_replacement_agreements_fingerprints", "terms_fingerprint ~ '^[0-9a-f]{64}$' AND original_terms_fingerprint ~ '^[0-9a-f]{64}$' AND proposed_terms_fingerprint ~ '^[0-9a-f]{64}$'");
            });
            b.HasKey(x => x.AgreementId).HasName("pk_campaign_gift_replacement_agreements");
            b.Property(x => x.AgreementId).ValueGeneratedNever();
            b.Property(x => x.TermsFingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.OriginalTermsFingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.ProposedTermsFingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.RowKind).HasMaxLength(8).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(20, 6);
            b.Property(x => x.Authority).HasMaxLength(16).IsRequired();
            b.Property(x => x.Market).HasMaxLength(16).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.OriginalTermsJson).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.ProposedTermsJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(x => x.ProposalId).IsUnique().HasDatabaseName("ux_gift_replacement_agreements_proposal");
            b.HasIndex(x => x.RequestId).IsUnique().HasDatabaseName("ux_gift_replacement_agreements_request");
            b.HasIndex(x => x.GiftItemId).IsUnique().HasFilter("gift_item_id IS NOT NULL").HasDatabaseName("ux_gift_replacement_agreements_gift_item");
            b.HasIndex(x => x.TierGiftId).IsUnique().HasFilter("tier_gift_id IS NOT NULL").HasDatabaseName("ux_gift_replacement_agreements_tier_gift");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_gift_replacement_agreements_revision");
            b.HasOne<CampaignGiftReplacementProposal>().WithMany().HasForeignKey(x => x.ProposalId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_gift_replacement_agreements_proposal");
            b.HasOne<CampaignParticipationRequest>().WithMany().HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_agreements_request");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_agreements_revision");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_agreements_benefit");
            b.HasOne<CampaignBenefitGiftItem>().WithMany().HasForeignKey(x => x.GiftItemId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_agreements_gift_item");
            b.HasOne<CampaignBenefitTierGift>().WithMany().HasForeignKey(x => x.TierGiftId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_agreements_tier_gift");
        });

        modelBuilder.Entity<CampaignGiftReplacementShare>(b =>
        {
            b.ToTable("campaign_gift_replacement_shares", t =>
            {
                t.HasCheckConstraint("ck_gift_replacement_shares_order", "allocation_order >= 0");
                t.HasCheckConstraint("ck_gift_replacement_shares_type", "party_type IN ('platform','seller','partner')");
                t.HasCheckConstraint("ck_gift_replacement_shares_party", "party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_gift_replacement_shares_bps", "share_bps BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_gift_replacement_shares_amount", "share_amount_minor >= 0");
            });
            b.HasKey(x => x.ShareId).HasName("pk_campaign_gift_replacement_shares");
            b.Property(x => x.ShareId).ValueGeneratedNever();
            b.Property(x => x.PartyType).HasMaxLength(16).IsRequired();
            b.HasIndex(x => new { x.AgreementId, x.AllocationId }).IsUnique().HasDatabaseName("ux_gift_replacement_shares_alloc");
            b.HasIndex(x => new { x.AgreementId, x.AllocationOrder }).IsUnique().HasDatabaseName("ux_gift_replacement_shares_order");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_gift_replacement_shares_revision");
            b.HasOne<CampaignGiftReplacementAgreement>().WithMany().HasForeignKey(x => x.AgreementId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_shares_agreement");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_shares_revision");
            b.HasOne<CampaignFundingAllocation>().WithMany().HasForeignKey(x => x.AllocationId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_gift_replacement_shares_allocation");
        });

        modelBuilder.Entity<CampaignLimits>(b =>
        {
            b.ToTable("campaign_limits", t =>
            {
                t.HasCheckConstraint("ck_limits_version", "limits_version = 2");
                t.HasCheckConstraint("ck_limits_budget_mode", "budget_mode IN ('limited','unlimited')");
                t.HasCheckConstraint("ck_limits_budget_cap", "(budget_mode = 'limited' AND (budget_cap_minor IS NULL OR budget_cap_minor >= 0)) OR (budget_mode = 'unlimited' AND budget_cap_minor IS NULL)");
                t.HasCheckConstraint("ck_limits_orders", "max_campaign_orders IS NULL OR max_campaign_orders >= 0");
                t.HasCheckConstraint("ck_limits_uses", "max_uses_per_customer IS NULL OR max_uses_per_customer >= 0");
                t.HasCheckConstraint("ck_limits_period", "per_customer_period IN ('campaign','day','week','month')");
                t.HasCheckConstraint("ck_limits_money", "max_monetary_per_order_minor IS NULL OR max_monetary_per_order_minor >= 0");
                t.HasCheckConstraint("ck_limits_claim", "claim_policy IN ('auto','code')");
                t.HasCheckConstraint("ck_limits_coupon", "(claim_policy = 'auto' AND coupon_code IS NULL) OR (claim_policy = 'code' AND coupon_code IS NOT NULL AND coupon_code = upper(coupon_code) AND coupon_code !~ '\\s' AND char_length(coupon_code) BETWEEN 1 AND 64)");
            });
            b.HasKey(x => x.RevisionId).HasName("pk_campaign_limits");
            b.Property(x => x.RevisionId).ValueGeneratedNever();
            b.Property(x => x.BudgetMode).HasMaxLength(16).IsRequired();
            b.Property(x => x.PerCustomerPeriod).HasMaxLength(16).IsRequired();
            b.Property(x => x.ClaimPolicy).HasMaxLength(8).IsRequired();
            b.Property(x => x.CouponCode).HasMaxLength(64);
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_limits_revision");
        });

        modelBuilder.Entity<CampaignBenefitCap>(b =>
        {
            b.ToTable("campaign_benefit_caps", t =>
            {
                t.HasCheckConstraint("ck_benefit_caps_unit", "unit IN ('money','count','points','quantity')");
                t.HasCheckConstraint("ck_benefit_caps_quantity", "(unit = 'quantity' AND cap_amount IS NULL AND quantity_precision IS NOT NULL AND quantity_precision BETWEEN 0 AND 6 AND (quantity_amount IS NULL OR (quantity_amount >= 0 AND quantity_amount = trunc(quantity_amount, quantity_precision)))) OR (unit <> 'quantity' AND quantity_amount IS NULL AND quantity_precision IS NULL)");
                t.HasCheckConstraint("ck_benefit_caps_amount", "cap_amount IS NULL OR cap_amount >= 0");
            });
            b.HasKey(x => new { x.BenefitId, x.Unit }).HasName("pk_campaign_benefit_caps");
            b.Property(x => x.QuantityAmount).HasPrecision(20, 6);
            b.Property(x => x.Unit).HasMaxLength(8).IsRequired();
            b.HasIndex(x => new { x.RevisionId, x.BenefitId, x.Unit }).IsUnique().HasDatabaseName("ux_benefit_caps_revision_benefit");
            b.HasIndex(x => x.RevisionId).HasDatabaseName("ix_benefit_caps_revision");
            b.HasOne<CampaignBenefit>().WithMany().HasForeignKey(x => x.BenefitId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_benefit_caps_benefit");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_benefit_caps_revision");
        });

        modelBuilder.Entity<CampaignTierCap>(b =>
        {
            b.ToTable("campaign_tier_caps", t =>
            {
                t.HasCheckConstraint("ck_tier_caps_kind", "target_kind IN ('component','gift_row','aggregate')");
                t.HasCheckConstraint("ck_tier_caps_unit", "unit IN ('money','count','points')");
                t.HasCheckConstraint("ck_tier_caps_amount", "cap_amount IS NULL OR cap_amount >= 0");
                t.HasCheckConstraint("ck_tier_caps_target", "(target_kind = 'component' AND component_id IS NOT NULL AND tier_gift_id IS NULL AND unit = 'money') OR (target_kind = 'gift_row' AND tier_gift_id IS NOT NULL AND component_id IS NULL AND unit = 'count') OR (target_kind = 'aggregate' AND component_id IS NULL AND tier_gift_id IS NULL AND unit = 'money')");
            });
            b.HasKey(x => x.CapId).HasName("pk_campaign_tier_caps");
            b.Property(x => x.CapId).ValueGeneratedNever();
            b.Property(x => x.TargetKind).HasMaxLength(16).IsRequired();
            b.Property(x => x.Unit).HasMaxLength(8).IsRequired();
            b.HasIndex(x => new { x.TierId, x.ComponentId }).IsUnique().HasFilter("target_kind = 'component'").HasDatabaseName("ux_tier_caps_component");
            b.HasIndex(x => new { x.TierId, x.TierGiftId }).IsUnique().HasFilter("target_kind = 'gift_row'").HasDatabaseName("ux_tier_caps_gift");
            b.HasIndex(x => x.TierId).IsUnique().HasFilter("target_kind = 'aggregate'").HasDatabaseName("ux_tier_caps_aggregate");
            b.HasIndex(x => new { x.RevisionId, x.TierId }).HasDatabaseName("ix_tier_caps_revision");
            b.HasOne<CampaignBenefitTier>().WithMany().HasForeignKey(x => x.TierId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_caps_tier");
            b.HasOne<CampaignBenefitTierComponent>().WithMany().HasForeignKey(x => x.ComponentId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_caps_component");
            b.HasOne<CampaignBenefitTierGift>().WithMany().HasForeignKey(x => x.TierGiftId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_caps_gift");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_tier_caps_revision");
        });

        modelBuilder.Entity<CampaignFunderLimit>(b =>
        {
            b.ToTable("campaign_funder_limits", t =>
            {
                t.HasCheckConstraint("ck_funder_limits_kind", "funder_kind IN ('platform','seller','partner')");
                t.HasCheckConstraint("ck_funder_limits_party", "party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                t.HasCheckConstraint("ck_funder_limits_shape", "(funder_kind = 'platform' AND party_id IS NULL) OR (funder_kind = 'seller') OR (funder_kind = 'partner' AND party_id IS NOT NULL)");
                t.HasCheckConstraint("ck_funder_limits_cap", "cap_minor IS NULL OR cap_minor >= 0");
            });
            b.HasKey(x => x.LimitId).HasName("pk_campaign_funder_limits");
            b.Property(x => x.LimitId).ValueGeneratedNever();
            b.Property(x => x.FunderKind).HasMaxLength(16).IsRequired();
            b.HasIndex(x => x.RevisionId).IsUnique().HasFilter("funder_kind = 'platform'").HasDatabaseName("ux_funder_limits_platform");
            b.HasIndex(x => x.RevisionId).IsUnique().HasFilter("funder_kind = 'seller' AND party_id IS NULL").HasDatabaseName("ux_funder_limits_seller_default");
            b.HasIndex(x => new { x.RevisionId, x.PartyId }).IsUnique().HasFilter("funder_kind = 'seller' AND party_id IS NOT NULL").HasDatabaseName("ux_funder_limits_seller_party");
            b.HasIndex(x => new { x.RevisionId, x.PartyId }).IsUnique().HasFilter("funder_kind = 'partner'").HasDatabaseName("ux_funder_limits_partner");
            b.HasIndex(x => new { x.RevisionId, x.FunderKind }).HasDatabaseName("ix_funder_limits_revision");
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_funder_limits_revision");
        });
    }
}
