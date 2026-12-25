using System.IO;
using System.Text;
using GameFiles;

namespace LocTool;

sealed record BuildResult(bool Created, string Report);

/// <summary>Експорт текстів у CSV і створення файла мода з CSV.</summary>
static class Translation
{
    const string LanguageNameHere = "УКРАЇНСЬКА";
    const int ShownInReport = 10;

    public static Game OpenGame(string folder) =>
        Game.IsGameFolder(folder)
            ? new Game(folder)
            : throw new InvalidDataException($"У теці «{folder}» немає {Game.ExeName} і toc. Виберіть теку гри.");

    public static string Export(string gameFolder, IReadOnlyList<GameLanguage> languages, string csvPath)
    {
        if (languages.Count == 0) throw new InvalidDataException("Позначте хоча б одну мову для експорту.");
        var game = OpenGame(gameFolder);
        var toc = game.ReadOriginalToc();
        var tables = languages.Select(language => game.ReadTexts(toc, language.Group)).ToList();
        var keys = tables[0].Keys;

        SafeFile.Write(csvPath, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
            Csv.Write(writer, ["key", .. languages.Select(language => language.Code)]);
            foreach (string key in keys)
                Csv.Write(writer, [key, .. tables.Select(table => Markup.ToCsv(table.Texts[Require(table, key)]))]);
        });
        return $"Експортовано текстів: {keys.Count}, мов: {languages.Count}.\n{csvPath}";
    }

    /// <param name="target">Мова, замість якої записати колонку перекладу.</param>
    public static BuildResult Build(string gameFolder, ImportTable import, GameLanguage target, string modPath)
    {
        var columns = import.Columns.Select(column => (column.Index, Language: column.Language ?? target)).ToList();
        var repeated = columns.GroupBy(column => column.Language).FirstOrDefault(group => group.Count() > 1);
        if (repeated != null)
            throw new InvalidDataException($"Дві колонки CSV записуються в ту саму мову: {repeated.Key.Name}.");

        var game = OpenGame(gameFolder);
        var toc = game.ReadOriginalToc();
        var tables = new Dictionary<GameLanguage, TextTable>();
        var changes = new Dictionary<int, Dictionary<string, string>>(); // те саме, що ModFile.Texts
        var report = new StringBuilder();
        var warnings = new List<string>();

        foreach (var (index, language) in columns)
        {
            var table = Table(language);
            int count = 0;
            foreach (string[] row in import.Rows)
            {
                int entry = table.IndexOf(row[0]);
                if (entry < 0 || row[index].Length == 0) continue;
                string text = Markup.ToGame(row[index]);
                if (Markup.Compare(table.Texts[entry], text) is { } problem)
                    warnings.Add($"{language.Code}\t{row[0]}\t{problem}");
                if (Change(language, entry, text)) count++;
            }
            report.AppendLine($"{language.Name}: змінено текстів — {count} із {table.Keys.Count}.");
        }

        var anyTable = Table(columns[0].Language); // набір ключів у всіх мовах однаковий
        var unknown = import.Rows.Select(row => row[0]).Where(key => anyTable.IndexOf(key) < 0).ToList();
        if (unknown.Count > 0)
            report.AppendLine($"Невідомих ключів пропущено — {unknown.Count}: {Shorten(unknown, ", ")}");

        if (changes.Count == 0)
        {
            report.AppendLine("Змін немає, файл мода не створено.");
            ReportWarnings();
            return new BuildResult(false, report.ToString());
        }

        if (import.Translation != null && changes.ContainsKey(target.Group))
        {
            RenameLanguage();
            report.AppendLine($"Мова {target.Name} у меню гри тепер називається «{LanguageNameHere}».");
        }

        new ModFile(ModFile.DefaultName, ModFile.DefaultAuthor, changes).Save(modPath);
        report.AppendLine($"Готово, таблиць у моді — {changes.Count}: {modPath}");
        ReportWarnings();
        return new BuildResult(true, report.ToString());

        TextTable Table(GameLanguage language) =>
            tables.TryGetValue(language, out var table) ? table : tables[language] = game.ReadTexts(toc, language.Group);

        // У мод іде лише те, що справді відрізняється від тексту гри.
        bool Change(GameLanguage language, int entry, string text)
        {
            var table = Table(language);
            if (!table.SetText(entry, text)) return false;
            if (!changes.TryGetValue(language.Group, out var texts)) changes[language.Group] = texts = [];
            texts[table.Keys[entry]] = text;
            return true;
        }

        void ReportWarnings()
        {
            string path = Path.ChangeExtension(import.Path, ".warnings.txt");
            File.Delete(path); // міг лишитися від попереднього імпорту
            if (warnings.Count == 0) return;
            File.WriteAllLines(path, warnings, new UTF8Encoding(true));
            report.AppendLine().AppendLine($"Теги або плейсхолдери не збігаються з оригіналом — {warnings.Count}. Повний список: {path}");
            report.Append(Shorten(warnings, Environment.NewLine));
        }

        // Назва заміненої мови є в таблиці кожної мови, і в кожній її треба написати по-своєму.
        void RenameLanguage()
        {
            foreach (var language in GameLanguage.All)
                foreach (string key in target.NameKeys)
                    Change(language, Require(Table(language), key), language == target ? LanguageNameHere : language.UkrainianName);
        }
    }

    static int Require(TextTable table, string key) =>
        table.IndexOf(key) is >= 0 and var index ? index : throw new InvalidDataException($"У таблиці тексту немає ключа {key}.");

    static string Shorten(List<string> items, string separator) =>
        string.Join(separator, items.Take(ShownInReport)) + (items.Count > ShownInReport ? separator + "…" : "");
}
