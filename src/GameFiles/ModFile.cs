using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace GameFiles;

/// <summary>Ассет у моді: 36-байтовий заголовок і дані.</summary>
public sealed record ModAsset(int Group, ulong Id, byte[] Header, byte[] Data)
{
    public static ModAsset FromText(int group, TextTable table)
    {
        byte[] data = table.ToBytes();
        byte[] header = new byte[Toc.HeaderSize];
        BinaryPrimitives.WriteUInt32LittleEndian(header, TextTable.ContentType);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)data.Length);
        return new ModAsset(group, TextTable.AssetId, header, data);
    }
}

/// <summary>Файл мода (format.md, розділ 7).</summary>
public sealed record ModFile(string Name, string Author, IReadOnlyList<ModAsset> Assets)
{
    public const string Extension = ".stage";
    public const string DefaultName = "Ukrainian Localization";
    public const string DefaultAuthor = "softwirefox";

    const string InfoName = "info.json";
    const string Game = "RCRA";

    public void Save(string path) => SafeFile.Write(path, stream =>
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var asset in Assets)
        {
            using var entry = Create($"{asset.Group}/{asset.Id:X16}");
            entry.Write(asset.Header);
            entry.Write(asset.Data);
        }

        using var info = Create(InfoName);
        using var json = new Utf8JsonWriter(info, new JsonWriterOptions { Indented = true });
        json.WriteStartObject();
        json.WriteString("game", Game);
        json.WriteString("name", Name);
        json.WriteString("author", Author);
        json.WriteStartArray("headerless");
        json.WriteEndArray();
        json.WriteEndObject();

        Stream Create(string name)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.SmallestSize);
            entry.LastWriteTime = new DateTime(2000, 1, 1); // однаковий вміст дає однаковий файл
            return entry.Open();
        }
    });

    public static ModFile Load(string path)
    {
        string fileName = Path.GetFileName(path);
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var assets = new List<ModAsset>();
            foreach (var entry in zip.Entries.Where(e => e.FullName != InfoName))
            {
                byte[] bytes = ReadEntry(entry);
                string[] parts = entry.FullName.Split('/');
                if (parts.Length != 2
                    || !byte.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out byte group)
                    || parts[1].Length != 16
                    || !ulong.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong id)
                    || bytes.Length < Toc.HeaderSize
                    || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) != bytes.Length - Toc.HeaderSize
                    || assets.Any(a => a.Group == group && a.Id == id))
                    throw new FormatException($"неправильний запис «{entry.FullName}»");
                assets.Add(new ModAsset(group, id, bytes[..Toc.HeaderSize], bytes[Toc.HeaderSize..]));
            }
            if (assets.Count == 0)
                throw new FormatException("усередині немає ассетів");

            var infoEntry = zip.GetEntry(InfoName) ?? throw new FormatException($"немає {InfoName}");
            using var info = JsonDocument.Parse(ReadEntry(infoEntry));
            if (Text("game") != Game)
                throw new FormatException("він для іншої гри");
            return new ModFile(Text("name"), Text("author"), assets);

            string Text(string property) =>
                info.RootElement.ValueKind == JsonValueKind.Object
                && info.RootElement.TryGetProperty(property, out var value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()!
                    : throw new FormatException($"в {InfoName} немає поля «{property}»");
        }
        catch (FormatException e) // наші перевірки вище й у ReadEntry
        {
            throw new InvalidDataException($"Файл мода {fileName} зіпсований: {e.Message}.", e);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or JsonException or NotSupportedException)
        {
            throw new InvalidDataException($"Файл мода {fileName} зіпсований: його обрізано або це не той файл.", e);
        }
    }

    static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        byte[] result = bytes.ToArray();
        if (result.Length != entry.Length || Crc32.OfZip(result) != entry.Crc32)
            throw new FormatException($"не збігається контрольна сума «{entry.FullName}»");
        return result;
    }
}
