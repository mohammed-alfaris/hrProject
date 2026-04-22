using System.Globalization;

namespace PulseHr.Api.Localization;

public static class LanguageExtensions
{
    /// <summary>
    /// Returns the Arabic name if the current request culture is Arabic, otherwise the English name.
    /// </summary>
    public static string Localized(string? nameAr, string? nameEn)
        => IsArabic() ? (nameAr ?? nameEn ?? string.Empty) : (nameEn ?? nameAr ?? string.Empty);

    public static bool IsArabic()
        => CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "ar";
}
