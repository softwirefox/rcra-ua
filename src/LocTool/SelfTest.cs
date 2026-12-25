using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using GameFiles;

namespace LocTool;

/// <summary>Самоперевірка. З текою гри проходить і розділ 9 format.md; у саму теку нічого не пише.</summary>
static class SelfTest
{
    const int TableCount = 32;
    const string TextArchive = @"d\localization";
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
        Test("Файл мода: запис, читання, зіпсовані файли", ModFiles);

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

    static void ModFiles()
    {
        InTemporaryFolder(folder =>
        {
            string path = Path.Combine(folder, "test" + ModFile.Extension);
            var texts = new Dictionary<string, string> { ["A"] = " &quot;Ґава&quot;<br> ", ["B"] = "우크라이나어 😀" };
            new ModFile("Назва", "Автор", new Dictionary<int, Dictionary<string, string>> { [16] = texts }).Save(path);
            var mod = ModFile.Load(path);
            Check(mod is { Name: "Назва", Author: "Автор", Texts.Count: 1 } && mod.Texts[16].SequenceEqual(texts), "прочитано не те, що записано");

            const string info = """{"name":"n","author":"a"}""";
            Fails("неправильний запис", ("info.json", info), ("256.json", "{}"));
            Fails("неправильний запис", ("info.json", info), ("-8.json", "{}"));
            Fails("неправильний запис", ("info.json", info), ("../8.json", "{}"));
            Fails("неправильний запис", ("info.json", info), ("8.json", "{}"), ("08.json", "{}"));
            Fails("неправильний запис", ("info.json", info), ("16/BE55D94F171BF8DE", "старий формат"));
            Fails("немає info.json", ("8.json", "{}"));
            Fails("немає info.json", ("info.json", "{}"), ("8.json", "{}"));
            Fails("немає текстів", ("info.json", info));
            Fails("двічі", ("info.json", info), ("8.json", """{"A":"1","A":"2"}"""));
            Fails("null", ("info.json", info), ("8.json", """{"A":null}"""));
            foreach (string json in (string[])["", "[]", "{\"A\":1}", "{\"A\":\"b", "{\"A\":\"\\ud800\"}", "{\"A\":\"\u00ff\"}"])
                Fails("JSON-об'єктом", ("info.json", info), ("8.json", json));

            // Latin1 дає по байту на символ, тож \u00ff вище стає байтом, якого в UTF-8 не буває.
            void Fails(string problem, params (string Name, string Text)[] entries)
            {
                File.Delete(path);
                using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
                    foreach (var (name, text) in entries)
                    {
                        using var stream = zip.CreateEntry(name).Open();
                        stream.Write(Encoding.Latin1.GetBytes(text));
                    }
                CheckFails(() => ModFile.Load(path), problem);
            }
        });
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
            Check(table.ToBytes().AsSpan().SequenceEqual(original), $"група {group}: байти відрізняються");
            CheckHeader(toc, index, original.Length);
            if (knownVersion && KnownTableHashes.TryGetValue(group, out string? hash))
                Check(Hash(original) == hash, $"група {group}: інша контрольна сума");
            foreach (string key in GameLanguage.All.SelectMany(language => language.NameKeys))
                Check(table.IndexOf(key) >= 0, $"група {group}: немає ключа {key}");
        }
    }

    /// <summary>Заголовок таблиці тексту: тип, розмір і нулі.</summary>
    static void CheckHeader(Toc toc, int asset, int size)
    {
        byte[] expected = new byte[Toc.HeaderSize];
        BinaryPrimitives.WriteUInt32LittleEndian(expected, TextTable.ContentType);
        BinaryPrimitives.WriteInt32LittleEndian(expected.AsSpan(4), size);
        Check(toc.Header(asset).SequenceEqual(expected), $"ассет {asset}: не той заголовок");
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

    static void ModInTemporaryFolder(Game game, byte[] tocBytes) => InTemporaryFolder(folder =>
    {
        string csvPath = Path.Combine(folder, "test.csv");
        string modPath = Path.Combine(folder, "test" + ModFile.Extension);
        var target = GameLanguage.ByCode("en_uk");

        // Експорт і одразу імпорт не дають змін, тож і мода немає.
        Translation.Export(game.Folder, [target, GameLanguage.ByCode("ja")], csvPath);
        var result = Translation.Build(game.Folder, ImportTable.Load(csvPath), target, modPath);
        Check(!result.Created && !File.Exists(modPath), "мод без змін усе одно створено");

        // LANGUAGE_DANISH перекладено тим самим текстом, що й у грі: у мод він потрапити не має.
        var original = game.ReadTexts(game.ReadOriginalToc(), target.Group);
        string same = original.Texts[original.IndexOf("LANGUAGE_DANISH")];
        File.WriteAllText(csvPath, $"key,uk,de\nLANGUAGE_FRENCH,ФРАНЦУЗЬКА,\nLANGUAGE_DANISH,{same},\nNO_SUCH_KEY,а,б\n");
        result = Translation.Build(game.Folder, ImportTable.Load(csvPath), target, modPath);
        Check(result.Created && result.Report.Contains("NO_SUCH_KEY"), "немає мода або невідомого ключа у звіті");
        var mod = ModFile.Load(modPath);
        Check(mod.Texts.Count == GameLanguage.All.Count, $"таблиць у моді {mod.Texts.Count}");
        foreach (var language in GameLanguage.All)
        {
            var expected = new Dictionary<string, string> { ["LANGUAGE_ENGLISHUK"] = language.UkrainianName };
            if (language == target)
                expected = new() { ["LANGUAGE_FRENCH"] = "ФРАНЦУЗЬКА", ["LANGUAGE_ENGLISHUK"] = "УКРАЇНСЬКА" };
            Check(mod.Texts[language.Group].OrderBy(p => p.Key).SequenceEqual(expected.OrderBy(p => p.Key)), $"{language.Code}: у моді не ті тексти");
        }

        byte[] damaged = File.ReadAllBytes(modPath);
        damaged[damaged.Length / 2] ^= 1;
        File.WriteAllBytes(modPath, damaged);
        CheckFails(() => ModFile.Load(modPath), "зіпсований");

        string sandboxToc = Path.Combine(folder, "toc");
        File.WriteAllBytes(sandboxToc, tocBytes);
        Directory.CreateDirectory(Path.Combine(folder, "d"));
        File.Copy(Path.Combine(game.Folder, TextArchive), Path.Combine(folder, TextArchive));
        var sandbox = new Game(folder);

        CheckFails(() => sandbox.Install(WithText(mod, 201, "A", "б"), _ => { }), "немає таблиці");
        CheckFails(() => sandbox.Install(WithText(mod, 8, "INVALID", "\0"), _ => { }), "нульовий символ");
        Check(File.ReadAllBytes(sandboxToc).AsSpan().SequenceEqual(tocBytes) && !File.Exists(sandboxToc + ".BAK")
            && !Directory.Exists(Path.Combine(folder, @"d\mods")), "непридатний мод щось змінив");

        sandbox.Install(mod, _ => { });
        byte[] installed = File.ReadAllBytes(sandboxToc);
        CompareWithOriginal(sandbox, game, mod);

        string stagePath = Path.Combine(folder, "test.stage");
        sandbox.SaveStage(mod, stagePath, _ => { });
        CompareStage(sandbox, stagePath, mod);
        Check(File.ReadAllBytes(sandboxToc).AsSpan().SequenceEqual(installed), "файл .stage змінив toc");

        // Повторне встановлення читає тексти через toc.BAK. Невідомий ключ нічого не змінює, але його видно.
        var log = new List<string>();
        sandbox.Install(WithText(mod, 16, "NO_SUCH_KEY", "а"), log.Add);
        Check(log.Any(step => step.EndsWith("цій версії гри: 1")), "невідомого ключа немає у виводі");
        Check(File.ReadAllBytes(sandboxToc).AsSpan().SequenceEqual(installed), "повторне встановлення дало інший toc");
        CompareWithOriginal(sandbox, game, mod);

        sandbox.Uninstall(_ => { });
        Check(File.ReadAllBytes(sandboxToc).AsSpan().SequenceEqual(tocBytes), "після видалення toc не оригінальний");
        Check(!File.Exists(Path.Combine(folder, Game.ModArchive)), "архів мода не видалено");
    });

    /// <summary>У .stage лежать ті самі таблиці, що встановлено в гру, із заголовками.</summary>
    static void CompareStage(Game installed, string stagePath, ModFile mod)
    {
        var toc = installed.ReadToc();
        using var zip = ZipFile.OpenRead(stagePath);
        Check(zip.Entries.Count == mod.Texts.Count + 1 && zip.GetEntry("info.json") != null, ".stage: не ті файли");
        foreach (int group in mod.Texts.Keys)
        {
            int asset = toc.Find(group, TextTable.AssetId);
            using var stream = zip.GetEntry($"{group}/BE55D94F171BF8DE")!.Open();
            var content = new MemoryStream();
            stream.CopyTo(content);
            Check(content.ToArray().AsSpan().SequenceEqual([.. toc.Header(asset), .. installed.ReadAsset(toc, asset)]), $".stage: група {group}");
        }
    }

    static ModFile WithText(ModFile mod, int group, string key, string text)
    {
        var texts = mod.Texts.ToDictionary(pair => pair.Key, pair => new Dictionary<string, string>(pair.Value));
        texts.TryAdd(group, []);
        texts[group][key] = text;
        return mod with { Texts = texts };
    }

    /// <summary>Тексти з мода на місці, а решта текстів і решта гри — як в оригіналі.</summary>
    static void CompareWithOriginal(Game sandbox, Game game, ModFile mod)
    {
        var before = game.ReadOriginalToc();
        var after = sandbox.ReadToc();
        Check(after.Archives.SequenceEqual([.. before.Archives, Game.ModArchive]), "не той список архівів");
        Check(after.AssetIds.SequenceEqual(before.AssetIds), "змінилися id ассетів");

        var changed = new HashSet<int>();
        foreach (var (group, texts) in mod.Texts)
        {
            int asset = after.Find(group, TextTable.AssetId);
            changed.Add(asset);
            CheckHeader(after, asset, (int)after.Placements[asset].Size);
            var (old, current) = (game.ReadTexts(before, group), sandbox.ReadTexts(after, group));
            Check(old.Keys.SequenceEqual(current.Keys), $"група {group}: змінилися ключі");
            for (int i = 0; i < old.Keys.Count; i++)
            {
                Check(current.Texts[i] == texts.GetValueOrDefault(old.Keys[i], old.Texts[i]), $"група {group}: не той текст {old.Keys[i]}");
                Check(current.Flag(i) == old.Flag(i), $"група {group}: не той прапорець {old.Keys[i]}");
            }
        }

        for (int i = 0; i < before.Placements.Length; i++)
        {
            if (changed.Contains(i)) continue;
            Check(after.Placements[i] == before.Placements[i], $"змінилося розміщення ассета {i}");
            Check(before.Placements[i].HeaderOffset < 0 || after.Header(i).SequenceEqual(before.Header(i)), $"змінився заголовок ассета {i}");
        }
    }

    static void InTemporaryFolder(Action<string> action)
    {
        string folder = Directory.CreateTempSubdirectory("LocTool-selftest-").FullName;
        try
        {
            action(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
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
