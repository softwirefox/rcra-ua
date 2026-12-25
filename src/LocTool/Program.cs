using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using GameFiles;

namespace LocTool;

static partial class Program
{
    const string Usage = """
        LocTool.exe --selftest [тека гри]
        LocTool.exe --build <тека гри> <csv> <код мови> <файл мода>
        """;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 0)
            return new Application().Run(new MainWindow());

        UseParentConsole();
        try
        {
            switch (args)
            {
                case ["--selftest"]:
                    return SelfTest.Run(null) ? 0 : 1;
                case ["--selftest", var folder]:
                    return SelfTest.Run(folder) ? 0 : 1;
                case ["--build", var folder, var csv, var code, var modPath]:
                    var result = Translation.Build(folder, ImportTable.Load(csv), GameLanguage.ByCode(code), modPath);
                    Console.WriteLine(result.Report);
                    return result.Created ? 0 : 1;
                default:
                    Console.WriteLine(Usage);
                    return 1;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"Помилка: {Explain(e)}");
            return 1;
        }
    }

    public static string Explain(Exception e)
    {
        const int sharingViolation = unchecked((int)0x80070020);
        const int diskFull = unchecked((int)0x80070070);
        return e switch
        {
            FileNotFoundException file => $"Немає файлу {file.FileName}.",
            DirectoryNotFoundException => "Немає теки з таким файлом. Перевірте шлях.",
            UnauthorizedAccessException => "Немає доступу до файлу або теки. Можливо, файл лише для читання.",
            IOException { HResult: sharingViolation } =>
                "Файл відкрито в іншій програмі, наприклад в Excel. Закрийте його там і спробуйте ще раз.",
            IOException { HResult: diskFull } => "На диску бракує місця.",
            _ => e.Message,
        };
    }

    /// <summary>Віконна програма не має своєї консолі, тож пишемо в консоль, з якої її запустили.</summary>
    static void UseParentConsole()
    {
        const int outputHandle = -11;
        const int parentProcess = -1;
        if (GetStdHandle(outputHandle) == 0) AttachConsole(parentProcess);
        Console.OutputEncoding = Encoding.UTF8;
    }

    [DllImport("kernel32.dll")]
    static extern nint GetStdHandle(int handle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AttachConsole(int processId);
}
