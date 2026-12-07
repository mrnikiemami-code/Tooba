namespace Tooba.CustomerAudience.Domain.Aggregates;

/// <summary>ترجمه متعلق به مرجع؛ شناسه زبان ارجاع خارجی بدون FK بین ماژول‌ها است.</summary>
public sealed class AudienceMasterLabel
{
    private AudienceMasterLabel() { }
    internal AudienceMasterLabel(Guid masterId, Guid languageId, string text)
    {
        MasterId = masterId;
        LanguageId = languageId;
        Text = text;
    }

    /// <summary>مرجع مالک ترجمه.</summary>
    public Guid MasterId { get; private set; }
    /// <summary>شناسه زبان Registry.</summary>
    public Guid LanguageId { get; private set; }
    /// <summary>عنوان ترجمه‌شده.</summary>
    public string Text { get; private set; } = "";

    internal void Rename(string text) => Text = text;
}
