using System.Diagnostics;
using System.Text;
using GameFiles;

namespace Installer;

static class Program
{
    const string StageName = "rcra-ua.stage";
    const int SharingViolation = unchecked((int)0x80070020);

    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (!Console.IsInputRedirected) Console.InputEncoding = Encoding.Unicode; // інакше шлях з кирилицею не прочитати
        Console.WriteLine("Українська локалізація Ratchet & Clank: Rift Apart");
        Console.WriteLine();

        int exitCode = 0;
        try
        {
            Run();
        }
        catch (Exception e)
        {
            Console.WriteLine();
            Console.WriteLine($"Помилка. {Explain(e)}");
            exitCode = 1;
        }

        if (!Console.IsInputRedirected)
        {
            Console.WriteLine();
            Console.WriteLine("Натисніть будь-яку клавішу, щоб закрити вікно.");
            Console.ReadKey(intercept: true);
        }
        return exitCode;
    }

    static void Run()
    {
        string modPath = FindModFile();
        Console.WriteLine($"Файл мода: {Path.GetFileName(modPath)}");

        string folder = GameFolder.Find() ?? GameFolder.Ask();
        Console.WriteLine($"Тека гри: {folder}");
        Console.WriteLine();
        var game = new Game(folder);

        var installed = game.ReadToc().ModArchives;
        var others = installed.Where(path => !path.Equals(Game.ModArchive, StringComparison.OrdinalIgnoreCase)).ToList();
        bool oursInstalled = others.Count < installed.Count;

        if (others.Count > 0)
        {
            Console.WriteLine($"У грі стоять інші моди: {string.Join(", ", others)}");
        }

        ConsoleKey choice = ConsoleKey.Enter;
        if (oursInstalled)
        {
            Console.WriteLine("Українську локалізацію вже встановлено.");
            if (others.Count > 0)
                Console.WriteLine("Якщо її оновити чи видалити, інші моди перестануть працювати.");
            Console.WriteLine("[Enter] оновити");
            Console.WriteLine("[D]     видалити");
            Console.WriteLine($"[S]     створити файл {StageName} для мод-менеджера");
            Console.WriteLine("[Esc]   вийти");
            choice = WaitKey(ConsoleKey.Enter, ConsoleKey.D, ConsoleKey.S, ConsoleKey.Escape);
        }
        else if (others.Count > 0)
        {
            Console.WriteLine("[Enter] поставити лише українську локалізацію, інші моди перестануть працювати");
            Console.WriteLine($"[S]     створити файл {StageName} для мод-менеджера, щоб усе працювало разом");
            Console.WriteLine("[Esc]   вийти");
            choice = WaitKey(ConsoleKey.Enter, ConsoleKey.S, ConsoleKey.Escape);
        }

        if (choice == ConsoleKey.Escape)
        {
            Console.WriteLine("Нічого не змінено.");
            return;
        }

        if (choice == ConsoleKey.S)
        {
            SaveStage(game, modPath);
            return;
        }

        if (IsGameRunning())
            throw new InvalidOperationException("Гра запущена. Закрийте її та спробуйте ще раз.");

        if (choice == ConsoleKey.D)
        {
            game.Uninstall(PrintStep);
            Console.WriteLine();
            Console.WriteLine("Готово: локалізацію видалено, гра знову оригінальна.");
        }
        else
        {
            game.Install(ReadMod(modPath), PrintStep);
            Console.WriteLine();
            Console.WriteLine("Готово: локалізацію встановлено.");
            Console.WriteLine("Лишилося вибрати її в налаштуваннях гри: мова тексту «УКРАЇНСЬКА» (або «UKRAINIAN»).");
        }
    }

    static void SaveStage(Game game, string modPath)
    {
        string path = Path.Combine(AppContext.BaseDirectory, StageName);
        try
        {
            game.SaveStage(ReadMod(modPath), path, PrintStep);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException { HResult: SharingViolation })
        {
            throw new InvalidOperationException($"Не вдалося записати {StageName} поруч з інсталятором. " +
                "Закрийте програму, яка користується цим файлом, або перенесіть інсталятор разом із файлом мода в іншу теку.", e);
        }
        Console.WriteLine();
        Console.WriteLine($"Готово: {path}");
        Console.WriteLine("Додайте цей файл у свій мод-менеджер. Сама гра не змінилася.");
    }

    static ModFile ReadMod(string path)
    {
        PrintStep("Читаю файл мода");
        return ModFile.Load(path);
    }

    static string FindModFile()
    {
        string[] files = Directory.GetFiles(AppContext.BaseDirectory, "*" + ModFile.Extension);
        return files.Length switch
        {
            1 => files[0],
            0 => throw new InvalidOperationException($"Поруч з інсталятором немає файла мода (*{ModFile.Extension}). Розпакуйте весь архів в одну теку."),
            _ => throw new InvalidOperationException($"Поруч з інсталятором кілька файлів мода, а має бути один: {string.Join(", ", files.Select(Path.GetFileName))}."),
        };
    }

    /// <summary>
    /// Чекає одну з клавіш. ConsoleKey — це фізична клавіша, тож розкладка не важлива.
    /// Якщо ввід перенаправлено, читає назви клавіш рядками, а його кінець — це вихід.
    /// </summary>
    static ConsoleKey WaitKey(params ConsoleKey[] allowed)
    {
        while (true)
        {
            ConsoleKey key;
            if (!Console.IsInputRedirected)
                key = Console.ReadKey(intercept: true).Key;
            else if (Console.ReadLine() is not { } line)
                return ConsoleKey.Escape;
            else if (!Enum.TryParse(line.Trim(), ignoreCase: true, out key))
                continue;

            if (allowed.Contains(key)) return key;
        }
    }

    static bool IsGameRunning() =>
        Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Game.ExeName)).Length > 0;

    static void PrintStep(string step) => Console.WriteLine($"• {step}");

    static string Explain(Exception e)
    {
        const int lockViolation = unchecked((int)0x80070021);
        const int diskFull = unchecked((int)0x80070070);
        return e switch
        {
            UnauthorizedAccessException =>
                "Немає доступу до файлів гри. Якщо гра запущена, закрийте її. Якщо ні, запустіть інсталятор від імені адміністратора.",
            IOException { HResult: SharingViolation or lockViolation } =>
                "Файли гри зайняті іншою програмою. Закрийте гру й інші програми для модів та спробуйте ще раз.",
            FileNotFoundException or DirectoryNotFoundException =>
                "У теці гри бракує файлів. Перевірте цілісність файлів гри в Steam і спробуйте ще раз.",
            IOException { HResult: diskFull } => "На диску бракує місця.",
            InvalidDataException or InvalidOperationException => e.Message,
            _ => $"Не вдалося завершити роботу: {e.Message}",
        };
    }
}
