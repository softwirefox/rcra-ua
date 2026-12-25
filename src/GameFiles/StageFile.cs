using System.IO.Compression;
using System.Text.Json;

namespace GameFiles;

/// <summary>Файл <c>.stage</c> для мод-менеджерів (format.md, розділ 7.1): повні таблиці замість самих змін.</summary>
static class StageFile
{
    public static void Save(string path, ModFile mod, Toc toc, IEnumerable<BuiltTable> tables) => SafeFile.Write(path, stream =>
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var table in tables)
        {
            using var entry = Create($"{table.Group}/{TextTable.AssetId:X16}");
            entry.Write(toc.HeaderFor(table.Asset, table.Data.Length));
            entry.Write(table.Data);
        }

        using var info = Create("info.json");
        using var json = new Utf8JsonWriter(info, ModFile.Readable);
        json.WriteStartObject();
        json.WriteString("game", "RCRA");
        json.WriteString("name", mod.Name);
        json.WriteString("author", mod.Author);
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
}
