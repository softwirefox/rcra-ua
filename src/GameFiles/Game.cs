namespace GameFiles;

/// <summary>Повна таблиця тексту з мода. Asset — її номер у <c>toc</c>.</summary>
sealed record BuiltTable(int Group, int Asset, byte[] Data);

/// <summary>Тека гри: читання ассетів, встановлення й видалення мода.</summary>
public sealed class Game(string folder)
{
    public const string ExeName = "RiftApart.exe";

    /// <summary>Наш архів від теки гри, так само він записаний у <c>toc</c>.</summary>
    public const string ModArchive = @"d\mods\ukrainian";

    const string RepairAdvice =
        "У Steam: властивості гри → «Встановлені файли» → «Перевірити цілісність файлів гри», потім спробуйте ще раз.";

    readonly string tocPath = Path.Combine(folder, "toc");
    readonly string backupPath = Path.Combine(folder, "toc.BAK");
    readonly string modPath = Path.Combine(folder, ModArchive);

    public string Folder => folder;

    public static bool IsGameFolder(string folder) =>
        File.Exists(Path.Combine(folder, ExeName)) && File.Exists(Path.Combine(folder, "toc"));

    public Toc ReadToc() => Toc.Parse(File.ReadAllBytes(tocPath));

    /// <summary>Файл зі змістом без модів: сам <c>toc</c>, якщо він чистий, інакше <c>toc.BAK</c>.</summary>
    public string FindOriginalToc()
    {
        if (ReadToc().ModArchives.Count == 0) return tocPath;

        if (!File.Exists(backupPath))
            throw new InvalidDataException($"Файл toc змінено модом, а оригіналу toc.BAK немає. {RepairAdvice}");
        if (Toc.Parse(File.ReadAllBytes(backupPath)).ModArchives.Count != 0)
            throw new InvalidDataException($"І toc, і його копія toc.BAK змінені модом. {RepairAdvice}");
        return backupPath;
    }

    public Toc ReadOriginalToc() => Toc.Parse(File.ReadAllBytes(FindOriginalToc()));

    public byte[] ReadAsset(Toc toc, int asset)
    {
        var placement = toc.Placements[asset];
        var archives = toc.Archives;
        if (placement.Archive >= archives.Count || placement.Size > int.MaxValue)
            throw new InvalidDataException($"toc: зіпсоване розміщення ассета {asset}.");
        return Archive.Read(Path.Combine(folder, archives[(int)placement.Archive]), placement.Offset, (int)placement.Size);
    }

    public TextTable ReadTexts(Toc toc, int group)
    {
        int asset = toc.Find(group, TextTable.AssetId);
        if (asset < 0)
            throw new InvalidDataException($"toc: у групі {group} немає таблиці тексту.");
        return new TextTable(ReadAsset(toc, asset), $"Таблиця групи {group}");
    }

    /// <summary>
    /// Встановлює мод замість усіх, що стоять. Нові таблиці складаються в пам'яті з оригінальних,
    /// тож непридатний мод або файл гри зупиняє роботу ще до першого запису. Далі після кожного кроку
    /// гра лишається робочою: новий <c>toc</c> з'являється останнім, коли все інше вже на диску.
    /// </summary>
    public void Install(ModFile mod, Action<string> log)
    {
        bool modded = FindOriginalToc() != tocPath;
        var toc = ReadOriginalToc();

        var tables = BuildTables(toc, mod, log);
        int archive = toc.AddArchive(ModArchive);
        uint offset = 0;
        foreach (var table in tables)
        {
            toc.Redirect(table.Asset, table.Data.Length, archive, offset);
            offset = checked(offset + (uint)table.Data.Length);
        }

        if (modded)
        {
            RestoreToc(log);
        }
        else
        {
            log("Зберігаю оригінальний toc у toc.BAK");
            SafeFile.Copy(tocPath, backupPath);
        }

        log($"Записую тексти в {ModArchive}");
        Directory.CreateDirectory(Path.GetDirectoryName(modPath)!);
        SafeFile.Write(modPath, stream =>
        {
            foreach (var table in tables) stream.Write(table.Data);
        });

        log("Оновлюю toc");
        SafeFile.Write(tocPath, stream => stream.Write(toc.ToBytes()));
    }

    /// <summary>Записує файл для мод-менеджера з тими самими таблицями, що й під час встановлення. Гру лише читає.</summary>
    public void SaveStage(ModFile mod, string path, Action<string> log)
    {
        var toc = ReadOriginalToc();
        var tables = BuildTables(toc, mod, log);
        log($"Створюю {Path.GetFileName(path)}");
        StageFile.Save(path, mod, toc, tables);
    }

    /// <summary>Складає повні таблиці з оригінальних текстів гри та змін із мода.</summary>
    List<BuiltTable> BuildTables(Toc original, ModFile mod, Action<string> log)
    {
        log("Складаю таблиці тексту з файлів гри та мода");
        var tables = new List<BuiltTable>();
        var missing = new HashSet<string>();
        foreach (var (group, changes) in mod.Texts.OrderBy(pair => pair.Key))
        {
            var table = ReadTexts(original, group);
            missing.UnionWith(table.Apply(changes));
            tables.Add(new BuiltTable(group, original.Find(group, TextTable.AssetId), table.ToBytes()));
        }
        if (missing.Count > 0)
            log($"Пропущено ключів, яких немає в цій версії гри: {missing.Count}");
        return tables;
    }

    /// <summary>Повертає оригінальний <c>toc</c> і видаляє наш архів.</summary>
    public void Uninstall(Action<string> log)
    {
        if (FindOriginalToc() != tocPath) RestoreToc(log);
        log($"Видаляю {ModArchive}");
        File.Delete(modPath);
    }

    void RestoreToc(Action<string> log)
    {
        log("Відновлюю оригінальний toc із toc.BAK");
        SafeFile.Copy(backupPath, tocPath);
    }
}
