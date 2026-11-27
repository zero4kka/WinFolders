using System.Globalization;

namespace WinFolders.Services;

/// <summary>
/// Lightweight built-in RU / EN localization with automatic Windows UI language detection.
/// </summary>
public static class LocalizationService
{
    public static string CurrentLanguage { get; private set; } = ResolveLanguage("auto");

    public static void SetLanguage(string? setting)
    {
        CurrentLanguage = ResolveLanguage(setting);
    }

    public static string ResolveLanguage(string? setting)
    {
        if (string.Equals(setting, "en", StringComparison.OrdinalIgnoreCase)) return "en";
        if (string.Equals(setting, "ru", StringComparison.OrdinalIgnoreCase)) return "ru";
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
            ? "ru"
            : "en";
    }

    public static bool IsRussian => CurrentLanguage == "ru";

    public static string T(string ru, string en) => IsRussian ? ru : en;
}
