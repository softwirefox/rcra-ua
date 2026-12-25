using System.IO;

namespace LocTool;

/// <summary>Мова з меню гри: група, ключ назви в меню та слово «українська» цією мовою.</summary>
/// <param name="UkrainianName">Як цією мовою пишеться «українська».</param>
/// <param name="NameKeys">Ключі, під якими лежить назва цієї мови в меню.</param>
sealed record GameLanguage(int Number, string Code, string Name, string UkrainianName, params string[] NameKeys)
{
    public int Group => Number * 8;

    public static readonly IReadOnlyList<GameLanguage> All =
    [
        new(1, "en_us", "English", "UKRAINIAN", "LANGUAGE_ENGLISH"),
        new(2, "en_uk", "English (UK)", "UKRAINIAN", "LANGUAGE_ENGLISHUK"),
        new(3, "da", "Danish", "UKRAINSK", "LANGUAGE_DANISH"),
        new(4, "nl", "Dutch", "OEKRAÏENS", "LANGUAGE_DUTCH"),
        new(5, "fi", "Finnish", "UKRAINA", "LANGUAGE_FINNISH"),
        new(6, "fr", "French", "UKRAINIEN", "LANGUAGE_FRENCH"),
        new(7, "de", "German", "UKRAINISCH", "LANGUAGE_GERMAN"),
        new(8, "it", "Italian", "UCRAINO", "LANGUAGE_ITALIAN"),
        new(9, "ja", "Japanese", "UKRAINIAN", "LANGUAGE_JAPANESE"),
        new(10, "ko", "Korean", "우크라이나어", "LANGUAGE_KOREAN"),
        new(11, "no", "Norwegian", "UKRAINSK", "LANGUAGE_NORWEGIAN"),
        new(12, "pl", "Polish", "UKRAIŃSKI", "LANGUAGE_POLISH"),
        new(13, "pt", "Portuguese", "UCRANIANO", "LANGUAGE_PORTUGESE", "LANGUAGE_PORTUGUESE"),
        new(14, "ru", "Russian", "УКРАИНСКИЙ", "LANGUAGE_RUSSIAN"),
        new(15, "es", "Spanish", "UCRANIANO", "LANGUAGE_SPANISH"),
        new(16, "sv", "Swedish", "UKRAINSKA", "LANGUAGE_SWEDISH"),
        new(17, "pt_br", "Brazilian", "UCRANIANO", "LANGUAGE_BR_PORTUGUESE"),
        new(19, "tr", "Turkish", "UKRAYNACA", "LANGUAGE_TURKISH"),
        new(20, "es_la", "Latin Spanish", "UCRANIANO", "LANGUAGE_LA_SPANISH"),
        new(21, "zh_hans", "Simplified Chinese", "乌克兰语", "LANGUAGE_CHINESE_S"),
        new(22, "zh_hant", "Traditional Chinese", "烏克蘭文", "LANGUAGE_CHINESE_T"),
        new(24, "cs", "Czech", "UKRAJINŠTINA", "LANGUAGE_CZECH"),
        new(25, "hu", "Hungarian", "UKRÁN", "LANGUAGE_HUNGARIAN"),
        new(26, "el", "Greek", "ΟΥΚΡΑΝΙΚΑ", "LANGUAGE_GREEK"),
        new(27, "ro", "Romanian", "UCRAINEANĂ", "LANGUAGE_ROMANIAN"),
        new(31, "hr", "Croatian", "UKRAJINSKI", "LANGUAGE_CROATIAN"),
    ];

    public static GameLanguage? Find(string code) =>
        All.FirstOrDefault(language => language.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));

    public static GameLanguage ByCode(string code) =>
        Find(code) ?? throw new InvalidDataException($"Невідомий код мови «{code}». Є такі: {string.Join(", ", All.Select(l => l.Code))}.");
}
