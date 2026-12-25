using System.Diagnostics;
using System.Text;
using GameFiles;

namespace Installer;

static class Program
{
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
            Console.WriteLine("Натисни будь-яку клавішу, щоб закрити вікно.");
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
            Console.WriteLine("Якщо продовжити, вони перестануть працювати.");
        }

        ConsoleKey choice = ConsoleKey.Enter;
        if (oursInstalled)
        {
            Console.WriteLine("Українську локалізацію вже встановлено.");
            Console.WriteLine("[Enter] оновити   [D] видалити   [Esc] вийти");
            choice = WaitKey(ConsoleKey.Enter, ConsoleKey.D, ConsoleKey.Escape);
        }
        else if (others.Count > 0)
        {
            Console.WriteLine("[Enter] продовжити   [Esc] вийти");
            choice = WaitKey(ConsoleKey.Enter, ConsoleKey.Escape);
        }

        if (choice == ConsoleKey.Escape)
        {
            Console.WriteLine("Нічого не змінено.");
            return;
        }

        if (IsGameRunning())
            throw new InvalidOperationException("Гра запущена. Закрий її та спробуй ще раз.");

        if (choice == ConsoleKey.D)
        {
            game.Uninstall(PrintStep);
            Console.WriteLine();
            Console.WriteLine("Готово: локалізацію видалено, гра знову оригінальна.");
        }
        else
        {
            PrintStep("Читаю файл мода");
            var mod = ModFile.Load(modPath);
            game.Install(mod, PrintStep);
            Console.WriteLine();
            Console.WriteLine("Готово: локалізацію встановлено.");
            Console.WriteLine("Лишилося вибрати її в налаштуваннях гри: мова тексту «УКРАЇНСЬКА» (або «UKRAINIAN»).");
        }
    }

    static string FindModFile()
    {
        string[] files = Directory.GetFiles(AppContext.BaseDirectory, "*" + ModFile.Extension);
        return files.Length switch
        {
            1 => files[0],
            0 => throw new InvalidOperationException($"Поруч з інсталятором немає файла мода (*{ModFile.Extension}). Розпакуй увесь архів в одну теку."),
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
        const int sharingViolation = unchecked((int)0x80070020);
        const int lockViolation = unchecked((int)0x80070021);
        const int diskFull = unchecked((int)0x80070070);
        return e switch
        {
            UnauthorizedAccessException =>
                "Немає доступу до файлів гри. Якщо гра запущена, закрий її. Якщо ні, запусти інсталятор від імені адміністратора.",
            IOException { HResult: sharingViolation or lockViolation } =>
                "Файли гри зайняті іншою програмою. Закрий гру й інші програми для модів та спробуй ще раз.",
            FileNotFoundException or DirectoryNotFoundException =>
                "У теці гри бракує файлів. Перевір цілісність файлів гри в Steam і спробуй ще раз.",
            IOException { HResult: diskFull } => "На диску бракує місця.",
            InvalidDataException or InvalidOperationException => e.Message,
            _ => $"Не вдалося завершити роботу: {e.Message}",
        };
    }
}
