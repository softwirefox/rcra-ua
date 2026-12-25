using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GameFiles;

/// <summary>Файл мода (format.md, розділ 7): лише змінені тексти, без текстів самої гри.</summary>
/// <param name="Texts">Номер групи → ключ → новий текст у тому вигляді, як його зберігає гра.</param>
public sealed record ModFile(string Name, string Author, IReadOnlyDictionary<int, Dictionary<string, string>> Texts)
{
    public const string Extension = ".mod";
    public const string DefaultName = "Ukrainian Localization";
    public const string DefaultAuthor = "softwirefox";

    const string InfoName = "info.json";
    const string TextsExtension = ".json";
    const int MaxEntrySize = 64 << 20; // значно більше за будь-яку таблицю гри

    // Без цього кирилиця й &quot; перетворилися б на \uXXXX.
    internal static readonly JsonWriterOptions Readable = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public void Save(string path) => SafeFile.Write(path, stream =>
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        Write(InfoName, new() { ["name"] = Name, ["author"] = Author });
        foreach (var (group, texts) in Texts.OrderBy(pair => pair.Key))
            Write(group + TextsExtension, texts);

        void Write(string name, Dictionary<string, string> strings)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.SmallestSize);
            entry.LastWriteTime = new DateTime(2000, 1, 1); // однаковий вміст дає однаковий файл
            using var target = entry.Open();
            using var json = new Utf8JsonWriter(target, Readable);
            json.WriteStartObject();
            foreach (var (key, value) in strings) json.WriteString(key, value);
            json.WriteEndObject();
        }
    });

    /// <summary>Читає мод. Файл прийшов від когось іншого, тож усе в ньому перевіряється.</summary>
    public static ModFile Load(string path)
    {
        string fileName = Path.GetFileName(path);
        try
        {
            using var zip = ZipFile.OpenRead(path);
            Dictionary<string, string>? info = null;
            var texts = new Dictionary<int, Dictionary<string, string>>();
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName == InfoName && info == null)
                    info = ReadStrings(entry);
                else if (TryParseGroup(entry.FullName, out int group) && !texts.ContainsKey(group))
                    texts.Add(group, ReadStrings(entry));
                else
                    throw new FormatException($"неправильний запис «{entry.FullName}»");
            }
            if (info == null || !info.TryGetValue("name", out string? name) || !info.TryGetValue("author", out string? author))
                throw new FormatException($"немає {InfoName} з назвою й автором");
            if (texts.Count == 0)
                throw new FormatException("усередині немає текстів");
            return new ModFile(name, author, texts);
        }
        catch (FormatException e) // наші перевірки, зокрема в ReadStrings
        {
            throw new InvalidDataException($"Файл мода {fileName} зіпсований: {e.Message}.", e);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException)
        {
            throw new InvalidDataException($"Файл мода {fileName} зіпсований: його обрізано або це не той файл.", e);
        }
    }

    static bool TryParseGroup(string name, out int group)
    {
        group = -1;
        return name.EndsWith(TextsExtension, StringComparison.Ordinal)
            && int.TryParse(name[..^TextsExtension.Length], NumberStyles.None, CultureInfo.InvariantCulture, out group)
            && group < Toc.GroupCount;
    }

    /// <summary>Читає JSON-об'єкт, у якому всі значення — рядки.</summary>
    static Dictionary<string, string> ReadStrings(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxEntrySize)
            throw new FormatException($"«{entry.FullName}» завеликий");
        byte[] bytes = new byte[entry.Length];
        using (var stream = entry.Open())
        {
            stream.ReadExactly(bytes);
            if (stream.ReadByte() >= 0 || Crc32.OfZip(bytes) != entry.Crc32)
                throw new FormatException($"не збігається контрольна сума «{entry.FullName}»");
        }

        try
        {
            using var json = JsonDocument.Parse(bytes);
            var strings = new Dictionary<string, string>();
            foreach (var property in json.RootElement.EnumerateObject())
                if (!strings.TryAdd(property.Name, property.Value.GetString() ?? throw new FormatException($"у «{entry.FullName}» є null")))
                    throw new FormatException($"у «{entry.FullName}» двічі є ключ «{property.Name}»");
            return strings;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // Не JSON, не об'єкт, значення не рядок або текст не в UTF-8.
            throw new FormatException($"«{entry.FullName}» має бути JSON-об'єктом із текстами в UTF-8", e);
        }
    }
}
