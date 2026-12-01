using System;

namespace PipingAgent.UI
{
    public enum UiLanguage
    {
        Vi,
        En
    }

    /// <summary>
    /// Trung tâm chuyển ngữ song ngữ Việt / Anh cho toàn bộ giao diện (Ribbon, Cài đặt, Build Studio, Bảng điều khiển).
    /// </summary>
    public static class UiText
    {
        public static UiLanguage CurrentLanguage { get; private set; } = UiLanguage.Vi;

        public static bool IsEnglish => CurrentLanguage == UiLanguage.En;

        public static string CurrentLanguageCode => IsEnglish ? "en" : "vi";

        public static string NormalizeCode(string? code) =>
            string.Equals(code?.Trim(), "en", StringComparison.OrdinalIgnoreCase)
            || string.Equals(code?.Trim(), "en-us", StringComparison.OrdinalIgnoreCase)
                ? "en"
                : "vi";

        public static void SetLanguage(string? code) =>
            SetLanguage(NormalizeCode(code) == "en" ? UiLanguage.En : UiLanguage.Vi);

        public static void SetLanguage(UiLanguage language)
        {
            CurrentLanguage = language;
        }

        public static string T(string vi, string en) => IsEnglish ? en : vi;
    }
}
