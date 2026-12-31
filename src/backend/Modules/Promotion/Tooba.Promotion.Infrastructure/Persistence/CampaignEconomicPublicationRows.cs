namespace Tooba.Promotion.Infrastructure.Persistence;

// Owned relational rows only. Mutations are performed by the publication/claim transaction, never by request binding.
internal sealed class CampaignEconomicGenerationRow
{
    public int Id { get; set; }
    public long Version { get; set; }
    public string? LastMutationXid { get; set; }
}

internal sealed class CampaignCapacityDefinitionRow
{
    public Guid CampaignId { get; set; }
    public required string Currency { get; set; }
    public int CurrencyScale { get; set; }
    public string? CustomerPeriod { get; set; }
    public int Calendar { get; set; }
    public string? ZoneId { get; set; }
    public string? ZoneRulesVersion { get; set; }
    public int? WeekStart { get; set; }
    public DateTimeOffset? CampaignStart { get; set; }
    public long DefinitionVersion { get; set; }
    public required string ProofReference { get; set; }
    public required string DefinitionHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class CampaignEconomicPublicationRow
{
    public Guid RevisionId { get; set; }
    public Guid CampaignId { get; set; }
    public long PublicationVersion { get; set; }
    public long PublishedCommercialRevision { get; set; }
    public Guid PromotionId { get; set; }
    public Guid PromotionVersionId { get; set; }
    public int RuleVersion { get; set; }
    public required string TermsFingerprint { get; set; }
    public required string PayloadHash { get; set; }
    public required string ScopeFingerprint { get; set; }
    // Null only for a pre-routing, closed historical publication. Never backfill an owner from a hash.
    public string? DeploymentId { get; set; }
    public string? Edition { get; set; }
    public string? TenantId { get; set; }
    public Guid? StoreId { get; set; }
    public string? Market { get; set; }
    public long PolicyVersion { get; set; }
    public required string PolicyFingerprint { get; set; }
    public required string CapacityDefinitionHash { get; set; }
    public required string AdmissionEvidenceHash { get; set; }
    public bool Combinable { get; set; }
    public required string Currency { get; set; }
    public int CurrencyScale { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
}

internal sealed class CampaignEconomicStateRow
{
    public Guid CampaignId { get; set; }
    public Guid? CurrentRevisionId { get; set; }
    public bool AdmissionOpen { get; set; }
    public string? AdmissionEvidenceHash { get; set; }
    public DateTimeOffset? AdmissionValidUntil { get; set; }
    public long Epoch { get; set; }
    public long CommercialRevision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

// Immutable proof references for each publication/admission epoch; not a source of approval.
internal sealed class CampaignEconomicAdmissionProofRow
{
    public Guid CampaignId { get; set; }
    public long Epoch { get; set; }
    public Guid RevisionId { get; set; }
    public long CommercialRevision { get; set; }
    public required string EvidenceHash { get; set; }
    public DateTimeOffset ValidUntil { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public required string ProofPayload { get; set; }
}

// Permanent deny fence for an exact owner-revoked policy identity. Never an approval.
internal sealed class CampaignEconomicPolicyRevocationRow
{
    public required string ScopeFingerprint { get; set; }
    public long PolicyVersion { get; set; }
    public required string PolicyFingerprint { get; set; }
    public required string ProofReference { get; set; }
    public DateTimeOffset RevokedAt { get; set; }
}
