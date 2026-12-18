namespace DxfViewer.Api;

/// <summary>
/// Kullanıcıya gösterilen iletilerin dili. İsteğin Accept-Language başlığından seçilir (arayüz seçili dili gönderir):
/// ilk dil Türkçeyse ya da başlık yoksa Türkçe, öteki dillerde İngilizce. Arka plan işleri ve testler Türkçe yazar.
/// </summary>
public static class UiText
{
    private static readonly AsyncLocal<bool> EnglishFlag = new();

    /// <summary>Bu istekte (ve başlattığı işlerde) iletiler İngilizce mi.</summary>
    public static bool English
    {
        get => EnglishFlag.Value;
        set => EnglishFlag.Value = value;
    }

    /// <summary>Seçili dildeki metin.</summary>
    public static string Of(string tr, string en) => English ? en : tr;

    /// <summary>Accept-Language başlığının ilk dili İngilizce gösterim mi gerektiriyor (Türkçe dışındaki her dil).</summary>
    public static bool PrefersEnglish(string? acceptLanguage)
    {
        var first = acceptLanguage?.Split(',')[0].Split(';')[0].Trim();
        return first is { Length: > 0 } and not "*" && !first.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
    }
}
