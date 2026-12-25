using System.IO;
using System.Text;

namespace LocTool;

/// <summary>CSV за RFC 4180.</summary>
static class Csv
{
    public static void Write(TextWriter writer, IEnumerable<string> cells) =>
        writer.Write(string.Join(',', cells.Select(cell => $"\"{cell.Replace("\"", "\"\"")}\"")) + "\r\n");

    /// <summary>Записи разом із порожніми рядками, щоб номер запису збігався з номером рядка в редакторі таблиць.</summary>
    public static List<string[]> Parse(string text)
    {
        var records = new List<string[]>();
        var record = new List<string>();
        int at = 0;
        while (at < text.Length)
        {
            record.Add(text[at] == '"' ? ReadQuoted() : ReadPlain());

            if (at < text.Length && text[at] == ',')
            {
                at++;
                if (at == text.Length) record.Add("");
                else continue;
            }
            else if (at < text.Length)
            {
                at += text.AsSpan(at).StartsWith("\r\n") ? 2 : 1;
            }
            records.Add([.. record]);
            record.Clear();
        }
        return records;

        string ReadPlain()
        {
            int start = at;
            while (at < text.Length && text[at] is not (',' or '\r' or '\n'))
                if (text[at++] == '"')
                    throw Error("лапки посеред клітинки без лапок");
            return text[start..at];
        }

        string ReadQuoted()
        {
            var cell = new StringBuilder();
            at++;
            while (true)
            {
                int quote = text.IndexOf('"', at);
                if (quote < 0) throw Error("немає лапок у кінці клітинки");
                cell.Append(text, at, quote - at);
                at = quote + 1;
                if (at == text.Length || text[at] is ',' or '\r' or '\n') return cell.ToString();
                if (text[at++] != '"') throw Error("зайві символи після лапок");
                cell.Append('"');
            }
        }

        InvalidDataException Error(string problem) => new($"CSV, запис {records.Count + 1}: {problem}.");
    }
}

/// <summary>Колонка з текстами. Без мови — колонка перекладу.</summary>
sealed record ImportColumn(int Index, string Name, GameLanguage? Language);

/// <summary>CSV, підготовлений до імпорту: колонки розпізнано, ключі перевірено.</summary>
sealed record ImportTable(string Path, IReadOnlyList<ImportColumn> Columns, IReadOnlyList<string[]> Rows)
{
    public ImportColumn? Translation => Columns.FirstOrDefault(column => column.Language == null);

    public static ImportTable Load(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path, new UTF8Encoding(false, throwOnInvalidBytes: true));
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("CSV має бути в кодуванні UTF-8.");
        }
        return Parse(path, text);
    }

    public static ImportTable Parse(string path, string text)
    {
        var records = Csv.Parse(text);
        if (records.Count == 0) throw new InvalidDataException("CSV порожній.");

        string[] header = records[0];
        bool hasHeader = header[0].Trim().Equals("key", StringComparison.OrdinalIgnoreCase);
        List<ImportColumn> columns;
        if (hasHeader)
        {
            columns = [.. header.Select((name, i) => new ImportColumn(i, name, GameLanguage.Find(name))).Skip(1)];
            if (columns.Count == 0)
                throw new InvalidDataException("У CSV є лише колонка key, текстів немає.");
            if (columns.Where(c => c.Language == null).Skip(1).Any())
                throw new InvalidDataException("У CSV дві або більше колонок перекладу, а може бути одна: "
                    + string.Join(", ", columns.Where(c => c.Language == null).Select(c => $"«{c.Name}»")) + ".");
        }
        else
        {
            if (header.Length != 2)
                throw new InvalidDataException("CSV без заголовка key має складатися з двох колонок через кому: ключ і переклад.");
            columns = [new ImportColumn(1, "переклад", null)];
        }

        var rows = new List<string[]>();
        var seen = new HashSet<string>();
        for (int i = hasHeader ? 1 : 0; i < records.Count; i++)
        {
            string[] cells = records[i];
            if (cells is [""]) continue;
            if (cells.Length != header.Length)
                throw new InvalidDataException($"CSV, запис {i + 1}: клітинок {cells.Length}, а має бути {header.Length}.");
            if (!seen.Add(cells[0]))
                throw new InvalidDataException($"CSV, запис {i + 1}: ключ «{cells[0]}» уже був вище.");
            rows.Add(cells);
        }
        return new ImportTable(path, columns, rows);
    }
}
