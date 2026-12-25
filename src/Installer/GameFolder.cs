using GameFiles;
using Microsoft.Win32;

namespace Installer;

/// <summary>Пошук теки гри: поруч з інсталятором, у бібліотеках Steam, у користувача.</summary>
static class GameFolder
{
    const string SteamSubfolder = @"steamapps\common\Ratchet & Clank - Rift Apart";

    public static string? Find() => Candidates().FirstOrDefault(Game.IsGameFolder);

    public static string Ask()
    {
        Console.WriteLine("Теку гри не знайдено. Вставте шлях до теки, де лежить RiftApart.exe, і натисніть Enter.");
        Console.WriteLine("(У Steam: правою кнопкою на грі → «Керування» → «Переглянути локальні файли».)");
        while (true)
        {
            Console.Write("> ");
            string line = Console.ReadLine() ?? throw new InvalidOperationException("Теку гри не вказано.");
            string folder = line.Trim().Trim('"');
            if (Game.IsGameFolder(folder)) return folder;
            Console.WriteLine($"У цій теці немає {Game.ExeName} і toc. Спробуйте ще раз.");
        }
    }

    static IEnumerable<string> Candidates()
    {
        yield return AppContext.BaseDirectory;

        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if (key?.GetValue("SteamPath") is not string steam) yield break;
        yield return Path.Combine(steam, SteamSubfolder);
        foreach (string library in Libraries(Path.Combine(steam, "steamapps", "libraryfolders.vdf")))
            yield return Path.Combine(library, SteamSubfolder);
    }

    /// <summary>Значення рядків <c>"path"  "D:\\SteamLibrary"</c>.</summary>
    static IEnumerable<string> Libraries(string vdfPath) =>
        !File.Exists(vdfPath) ? [] :
            from line in File.ReadLines(vdfPath)
            let parts = line.Split('"')
            where parts is [_, "path", _, _, _]
            select parts[3].Replace(@"\\", @"\");
}
