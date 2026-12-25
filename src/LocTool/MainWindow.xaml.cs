using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using GameFiles;
using Microsoft.Win32;

namespace LocTool;

public partial class MainWindow : Window
{
    const string CsvFilter = "CSV|*.csv";

    public MainWindow()
    {
        InitializeComponent();
        ExportList.ItemsSource = GameLanguage.All;
        TargetBox.ItemsSource = GameLanguage.All;

        var settings = Settings.Load();
        FolderBox.Text = settings.GameFolder;
        foreach (var language in GameLanguage.All.Where(l => settings.ExportLanguages.Contains(l.Code)))
            ExportList.SelectedItems.Add(language);
        TargetBox.SelectedItem = GameLanguage.Find(settings.TargetLanguage) ?? GameLanguage.ByCode(Settings.Default.TargetLanguage);

        Closing += (_, _) => new Settings(FolderBox.Text, [.. ExportLanguages.Select(l => l.Code)], Target.Code).Save();
    }

    IReadOnlyList<GameLanguage> ExportLanguages => [.. GameLanguage.All.Where(ExportList.SelectedItems.Contains)];

    GameLanguage Target => (GameLanguage)TargetBox.SelectedItem;

    void SelectAll(object sender, RoutedEventArgs e) => ExportList.SelectAll();

    void SelectNone(object sender, RoutedEventArgs e) => ExportList.UnselectAll();

    void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Тека гри", InitialDirectory = FolderBox.Text };
        if (dialog.ShowDialog(this) == true) FolderBox.Text = dialog.FolderName;
    }

    async void ExportCsv(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = CsvFilter, FileName = "texts.csv" };
        if (dialog.ShowDialog(this) != true) return;

        var (folder, languages) = (FolderBox.Text, ExportLanguages);
        await Run(() => Translation.Export(folder, languages, dialog.FileName));
    }

    async void ImportCsv(object sender, RoutedEventArgs e)
    {
        var open = new OpenFileDialog { Filter = CsvFilter };
        if (open.ShowDialog(this) != true) return;

        ImportTable? import = null;
        await Run(() =>
        {
            import = ImportTable.Load(open.FileName);
            return $"Прочитано записів: {import.Rows.Count}.";
        });
        if (import == null) return;

        var (folder, target) = (FolderBox.Text, Target);
        if (import.Translation is { } column && MessageBox.Show(this,
                $"Колонку «{column.Name}» буде записано замість мови {target.Name}. Продовжити?",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var save = new SaveFileDialog
        {
            Filter = $"Файл мода|*{ModFile.Extension}",
            FileName = ModFile.DefaultName + ModFile.Extension,
        };
        if (save.ShowDialog(this) != true) return;
        await Run(() => Translation.Build(folder, import, target, save.FileName).Report);
    }

    /// <summary>Виконує довгу роботу у фоні й показує її звіт або помилку.</summary>
    async Task Run(Func<string> job)
    {
        Controls.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        Progress.IsIndeterminate = true;
        ReportBox.Foreground = SystemColors.ControlTextBrush;
        ReportBox.Text = "Працюю…";
        try
        {
            ReportBox.Text = await Task.Run(job);
        }
        catch (Exception e)
        {
            ReportBox.Foreground = Brushes.Firebrick;
            ReportBox.Text = $"Помилка: {Program.Explain(e)}";
        }
        Progress.IsIndeterminate = false;
        Progress.Visibility = Visibility.Hidden;
        Controls.IsEnabled = true;
    }
}

/// <summary>Те, що вікно пам'ятає між запусками.</summary>
sealed record Settings(string GameFolder, string[] ExportLanguages, string TargetLanguage)
{
    public static readonly Settings Default = new("", ["en_us"], "en_uk");

    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocTool", "settings.json");

    // Без налаштувань програма працює так само, тож помилки тут не варті уваги користувача.
    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) is
                { GameFolder: not null, ExportLanguages: not null, TargetLanguage: not null } settings ? settings : Default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return Default;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
