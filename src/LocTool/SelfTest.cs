using System.IO;
using System.Security.Cryptography;
using System.Text;
using GameFiles;

namespace LocTool;

/// <summary>Самоперевірка. З текою гри проходить і розділ 9 format.md; у саму теку нічого не пише.</summary>
static class SelfTest
{
    const int TableCount = 32;
    const string KnownTocHash = "d664d16a512985c2c51342cabbc52069d00c9583fc5c578efedf3c2cd84c626f";

    static readonly Dictionary<int, string> KnownTableHashes = new()
    {
        [8] = "4b413e3ade9c318c6d7e32034dae76cea9fb67f66ffb0b349b48df60c79e47d2",
        [16] = "fa0078ec7030eb56394fb2a4e458249794b97c9bfecb5babc7166137db58dd7b",
    };

    static int failures;

    public static bool Run(string? gameFolder)
    {
        failures = 0;
        Test("CSV: запис і читання", CsvRoundTrip);
        Test("CSV: зіпсовані файли", CsvErrors);
        Test("CSV: розпізнавання колонок", CsvColumns);
        Test("Лапки й переноси рядків", TextConversion);
        Test("Порівняння тегів і плейсхолдерів", MarkupComparison);
        Test("Хеші ключів", KeyHashes);

        if (gameFolder == null)
        {
            Console.WriteLine("Теку гри не вказано, тож файли гри не перевірено.");
        }
        else
        {
            var game = Translation.OpenGame(gameFolder);
            string tocPath = game.FindOriginalToc();
            byte[] tocBytes = File.ReadAllBytes(tocPath);
            bool knownVersion = Hash(tocBytes) == KnownTocHash;
            Console.WriteLine($"Оригінал: {tocPath}");
            if (!knownVersion) Console.WriteLine("Це інша версія гри, ніж в описі: контрольні суми не порівнюю.");

            Test("toc: читання й запис байт у байт", () => TocRoundTrip(tocBytes));
            Test($"{TableCount} таблиці тексту: читання й запис байт у байт", () => TablesRoundTrip(game, knownVersion));
            Test("Заміна одного тексту не зачіпає решти", () => ReplaceOneText(game));
            Test("Зіпсовані toc і таблиця дають помилку", () => DamagedFiles(game, tocBytes));
            Test("Мод: створення з CSV, встановлення, видалення", () => ModInTemporaryFolder(game, tocBytes));
        }

        Console.WriteLine(failures == 0 ? "Усі перевірки пройдено." : $"Не пройдено перевірок: {failures}.");
        return failures == 0;
    }

    static void CsvRoundTrip()
    {
        string[][] rows = [["key", "en_us"], ["A", " \"лапки\", кома "], ["B", "два\r\nрядки"], ["C", ""], ["", ""]];
        var writer = new StringWriter();
        foreach (var row in rows) Csv.Write(writer, row);
        Check(writer.ToString().StartsWith("\"key\",\"en_us\"\r\n\"A\",\" \"\"лапки\"\", кома \"\r\n"), "запис не за форматом");
        CheckSame(rows, Csv.Parse(writer.ToString()));

        CheckSame([["a", " b "], [""], ["c", ""], ["d", "e"]], Csv.Parse("a, b \n\nc,\rd,e"));
        CheckSame([["a", ""]], Csv.Parse("a,"));
        Check(Csv.Parse("").Count == 0, "порожній файл");

        static void CheckSame(string[][] expected, List<string[]> actual) =>
            Check(expected.Length == actual.Count && expected.Zip(actual).All(p => p.First.SequenceEqual(p.Second)), "прочитано не те, що записано");
    }

    static void CsvErrors()
    {
        CheckFails(() => Csv.Parse("a,b\r\n\"c"), "запис 2");
        CheckFails(() => Csv.Parse("\"a\"b"), "запис 1");
        CheckFails(() => Csv.Parse("a\"b"), "запис 1");
        CheckFails(() => ImportTable.Parse("", ""), "порожній");
        CheckFails(() => ImportTable.Parse("", "key,uk\nA,1\nB,2\nA,3"), "запис 4");
        CheckFails(() => ImportTable.Parse("", "key,uk\nA,1,2"), "запис 2");
        CheckFails(() => ImportTable.Parse("", "key,uk,ua"), "колонок перекладу");
        CheckFails(() => ImportTable.Parse("", "A,B,C"), "двох колонок");
        CheckFails(() => ImportTable.Parse("", "key"), "лише колонка key");
        CheckFails(() => Translation.Build("", ImportTable.Parse("", "key,uk,en_uk"), GameLanguage.ByCode("en_uk"), ""), "ту саму мову");
        CheckFails(() => Translation.Build("", ImportTable.Parse("", "key,de,de"), GameLanguage.ByCode("en_uk"), ""), "ту саму мову");
    }

    static void CsvColumns()
    {
        var table = ImportTable.Parse("", "key,de,uk\nA,1,2\n\n");
        Check(table.Columns[0].Language?.Code == "de" && table.Translation?.Name == "uk" && table.Rows.Count == 1, "файл із заголовком");
        table = ImportTable.Parse("", "A,1\nB,2");
        Check(table.Translation?.Index == 1 && table.Rows.Count == 2, "файл без заголовка");
    }

    static void TextConversion()
    {
        Check(Markup.ToGame(" \"а\"\r\nб\nв ") == " &quot;а&quot;<br>б<br>в ", "у формат гри");
        Check(Markup.ToCsv("&quot;а&quot;<br>") == "\"а\"<br>", "у формат CSV");
    }

    static void MarkupComparison()
    {
        Same("<ts=&quot;0.049;5.076&quot;>Hi<br><b>%s</b> %d", "<b>%d %s</b><ts=&quot;1;2&quot;>");
        Same("50% bolts", "50% болтів");
        Same("50% damage, 5% sale", "50 відсотків");
        Same("a<br>b<br>", "ab");
        Different("<b>a</b>", "<b>a");
        Different("%s %s", "%s");
        Different("100%%", "100%");
        Different("%.1f", "%d");
        Different("a", "a <i>");

        static void Same(string original, string translation) =>
            Check(Markup.Compare(original, translation) == null, $"зайве попередження: {original} | {translation}");
        static void Different(string original, string translation) =>
            Check(Markup.Compare(original, translation) != null, $"немає попередження: {original} | {translation}");
    }

    static void KeyHashes()
    {
        Check(Crc32.OfKey("INVALID") == 0x0A8BDE3E, "INVALID");
        Check(Crc32.OfKey("LANGUAGE_ENGLISH") == 0x53DD0861, "LANGUAGE_ENGLISH");
        Check(Crc32.OfKey("TEXTLANGUAGE_TITLE") == 0x7A8106DA, "TEXTLANGUAGE_TITLE");
        Check(Crc32.OfZip("123456789"u8) == 0xCBF43926, "звичайна CRC-32");
    }

    static void TocRoundTrip(byte[] original)
    {
        byte[] rebuilt = Toc.Parse(original).ToBytes();
        Check(original.AsSpan().StartsWith(rebuilt), "байти відрізняються");
        Check(original.AsSpan(rebuilt.Length).IndexOfAnyExcept((byte)0) < 0, "після контейнера є не лише нулі");
    }

    static void TablesRoundTrip(Game game, bool knownVersion)
    {
        var toc = game.ReadOriginalToc();
        var groups = Enumerable.Range(0, Toc.GroupCount).Where(group => toc.Find(group, TextTable.AssetId) >= 0).ToList();
        Check(groups.Count == TableCount, $"таблиць {groups.Count}");
        foreach (int group in groups)
        {
            int index = toc.Find(group, TextTable.AssetId);
            byte[] original = game.ReadAsset(toc, index);
            var table = new TextTable(original, $"Таблиця групи {group}");
            var asset = ModAsset.FromText(group, table);
            Check(asset.Data.AsSpan().SequenceEqual(original), $"група {group}: байти відрізняються");
            Check(asset.Header.AsSpan().SequenceEqual(toc.Header(index)), $"група {group}: заголовок відрізняється");
            if (knownVersion && KnownTableHashes.TryGetValue(group, out string? hash))
                Check(Hash(original) == hash, $"група {group}: інша контрольна сума");
            foreach (string key in GameLanguage.All.SelectMany(language => language.NameKeys))
                Check(table.IndexOf(key) >= 0, $"група {group}: немає ключа {key}");
        }
    }

    static void ReplaceOneText(Game game)
    {
        const string text = "Довший за оригінал текст із літерою ґ";
        var original = game.ReadTexts(game.ReadOriginalToc(), 16);
        var changed = game.ReadTexts(game.ReadOriginalToc(), 16);
        int index = changed.IndexOf("LANGUAGE_ENGLISHUK");
        Check(changed.SetText(index, text), "текст не змінився");

        var reread = new TextTable(changed.ToBytes(), "Змінена таблиця");
        Check(reread.Keys.SequenceEqual(original.Keys), "змінилися ключі");
        for (int i = 0; i < original.Keys.Count; i++)
        {
            Check(reread.Texts[i] == (i == index ? text : original.Texts[i]), $"не той текст {original.Keys[i]}");
            Check(reread.Flag(i) == original.Flag(i), $"не той прапорець {original.Keys[i]}");
        }
    }

    static void DamagedFiles(Game game, byte[] tocBytes)
    {
        CheckFails(() => Toc.Parse([]), "зіпсований");
        CheckFails(() => Toc.Parse(tocBytes[..^100_000]), "обрізано");
        CheckFails(() => Toc.Parse([0, .. tocBytes[1..]]), "сигнатура");

        var toc = game.ReadOriginalToc();
        byte[] table = game.ReadAsset(toc, toc.Find(8, TextTable.AssetId));
        CheckFails(() => new TextTable(table[..^1], "Таблиця"), "обрізано");
        CheckFails(() => new TextTable([0, .. table[1..]], "Таблиця"), "сигнатура");
        // Будь-яке зіпсоване число в заголовку чи списку секцій має бути помічене.
        for (int at = 0; at < 16 + 9 * 12; at += 4)
        {
            byte[] damaged = [.. table];
            damaged[at + 3] ^= 0x7F;
            CheckFails(() => new TextTable(damaged, "Таблиця"), "");
        }
    }

    static void ModInTemporaryFolder(Game game, byte[] tocBytes)
    {
        string folder = Directory.CreateTempSubdirectory("LocTool-selftest-").FullName;
        try
        {
            string csvPath = Path.Combine(folder, "test.csv");
            string modPath = Path.Combine(folder, "test" + ModFile.Extension);
            var target = GameLanguage.ByCode("en_uk");

            // Експорт і одразу імпорт не дають змін, тож і мода немає.
            Translation.Export(game.Folder, [target, GameLanguage.ByCode("ja")], csvPath);
            var result = Translation.Build(game.Folder, ImportTable.Load(csvPath), target, modPath);
            Check(!result.Created && !File.Exists(modPath), "мод без змін усе одно створено");

            File.WriteAllText(csvPath, "key,uk,de\nLANGUAGE_FRENCH,ФРАНЦУЗЬКА,\nNO_SUCH_KEY,а,б\n");
            result = Translation.Build(game.Folder, ImportTable.Load(csvPath), target, modPath);
            Check(result.Created && result.Report.Contains("NO_SUCH_KEY"), "немає мода або невідомого ключа у звіті");
            var mod = ModFile.Load(modPath);
            Check(mod.Assets.Count == GameLanguage.All.Count, $"таблиць у моді {mod.Assets.Count}");

            byte[] damaged = File.ReadAllBytes(modPath);
            damaged[damaged.Length / 2] ^= 1;
            File.WriteAllBytes(modPath, damaged);
            CheckFails(() => ModFile.Load(modPath), "зіпсований");

            string sandboxToc = Path.Combine(folder, "toc");
            File.WriteAllBytes(sandboxToc, tocBytes);
            var sandbox = new Game(folder);
            sandbox.Install(mod, _ => { });
            CompareTocs(sandbox, game, mod);
            foreach (var language in GameLanguage.All)
            {
                var table = sandbox.ReadTexts(sandbox.ReadToc(), language.Group);
                string expected = language == target ? "УКРАЇНСЬКА" : language.UkrainianName;
                Check(table.Texts[table.IndexOf("LANGUAGE_ENGLISHUK")] == expected, $"{language.Code}: не та назва мови");
                Check(language != target || table.Texts[table.IndexOf("LANGUAGE_FRENCH")] == "ФРАНЦУЗЬКА", "немає перекладу");
            }

            byte[] installed = File.ReadAllBytes(sandboxToc);
            sandbox.Install(mod, _ => { });
            Check(File.ReadAllBytes(sandboxToc).AsSpan().SequenceEqual(installed), "повторне встановлення дало інший toc");

            sandbox.Uninstall(_ => { });
            Check(File.ReadAllBytes(sandboxToc).AsSpan().SequenceEqual(tocBytes), "після видалення toc не оригінальний");
            Check(!File.Exists(Path.Combine(folder, Game.ModArchive)), "архів мода не видалено");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static void CompareTocs(Game sandbox, Game game, ModFile mod)
    {
        var before = game.ReadOriginalToc();
        var after = sandbox.ReadToc();
        Check(after.Archives.SequenceEqual([.. before.Archives, Game.ModArchive]), "не той список архівів");
        Check(after.AssetIds.SequenceEqual(before.AssetIds), "змінилися id ассетів");

        var installed = mod.Assets.ToDictionary(asset => before.Find(asset.Group, asset.Id));
        for (int i = 0; i < before.Placements.Length; i++)
        {
            if (installed.TryGetValue(i, out var asset))
            {
                Check(sandbox.ReadAsset(after, i).AsSpan().SequenceEqual(asset.Data), $"група {asset.Group}: не ті дані");
                Check(after.Header(i).SequenceEqual(asset.Header), $"група {asset.Group}: не той заголовок");
            }
            else
            {
                Check(after.Placements[i] == before.Placements[i], $"змінилося розміщення ассета {i}");
                Check(before.Placements[i].HeaderOffset < 0 || after.Header(i).SequenceEqual(before.Header(i)), $"змінився заголовок ассета {i}");
            }
        }
    }

    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    static void Test(string name, Action body)
    {
        try
        {
            body();
            Console.WriteLine($"[ок]      {name}");
        }
        catch (Exception e)
        {
            failures++;
            Console.WriteLine($"[ПОМИЛКА] {name}: {e.Message}");
        }
    }

    static void Check(bool condition, string problem)
    {
        if (!condition) throw new Exception(problem);
    }

    /// <summary>Дія має завершитися зрозумілою помилкою з таким фрагментом.</summary>
    static void CheckFails(Action action, string fragment)
    {
        try
        {
            action();
        }
        catch (InvalidDataException e) when (e.Message.Contains(fragment))
        {
            return;
        }
        throw new Exception($"немає помилки «{fragment}»");
    }
}
