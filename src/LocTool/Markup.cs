using System.Text.RegularExpressions;

namespace LocTool;

/// <summary>Розмітка всередині текстів гри: лапки, переноси, теги й плейсхолдери.</summary>
static partial class Markup
{
    public static string ToCsv(string text) => text.Replace("&quot;", "\"");

    public static string ToGame(string text) =>
        text.Replace("\"", "&quot;").Replace("\r\n", "<br>").Replace("\n", "<br>").Replace("\r", "<br>");

    /// <summary>Чим розмітка перекладу відрізняється від оригіналу, або null, якщо все гаразд.</summary>
    public static string? Compare(string original, string translation)
    {
        var expected = Marks(original);
        var actual = Marks(translation);
        string[] problems =
        [
            .. Describe("бракує", Subtract(expected, actual)),
            .. Describe("зайве", Subtract(actual, expected)),
        ];
        return problems.Length == 0 ? null : string.Join("; ", problems);
    }

    static List<string> Marks(string text) =>
        [.. MarkPattern().Matches(text).Select(match => match.Value).Where(mark => !LineBreakPattern().IsMatch(mark))];

    static IEnumerable<string> Describe(string problem, List<string> marks) =>
        marks.Count == 0 ? [] : [$"{problem} {ToCsv(string.Join(" ", marks))}"];

    /// <summary>Різниця з урахуванням повторів. Числа в тегах не порівнюються.</summary>
    static List<string> Subtract(List<string> from, List<string> what)
    {
        var rest = what.Select(WithoutNumbers).ToList();
        return [.. from.Where(mark => !rest.Remove(WithoutNumbers(mark)))];
    }

    static string WithoutNumbers(string mark) => mark[0] == '<' ? NumberPattern().Replace(mark, "0") : mark;

    // Прапорців printf тут немає навмисно: інакше «50% de…» чи «50%-os» здавалися б плейсхолдерами.
    [GeneratedRegex(@"<[^<>]+>|%(?:%|\d*(?:\.\d+)?[sdiufx])")]
    private static partial Regex MarkPattern();

    [GeneratedRegex(@"^<br\s*/?>$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineBreakPattern();

    [GeneratedRegex(@"-?\d+(?:\.\d+)?")]
    private static partial Regex NumberPattern();
}
