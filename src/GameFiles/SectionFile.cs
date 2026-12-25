using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace GameFiles;

/// <summary>Контейнер із секціями (format.md, розділ 2). Секції тримає у фізичному порядку.</summary>
public sealed class SectionFile
{
    const uint Magic = 0x44415431;
    const int HeaderSize = 16;
    const int EntrySize = 12;

    readonly string name;
    readonly uint contentType;
    readonly byte[] label;
    readonly List<(uint Id, byte[] Data)> sections;

    SectionFile(string name, uint contentType, byte[] label, List<(uint, byte[])> sections)
    {
        this.name = name;
        this.contentType = contentType;
        this.label = label;
        this.sections = sections;
    }

    /// <param name="bytes">Контейнер. Зайві байти після нього ігноруються.</param>
    /// <param name="contentType">Очікуваний тип вмісту.</param>
    /// <param name="name">Як назвати файл у повідомленнях про помилки.</param>
    public static SectionFile Parse(ReadOnlySpan<byte> bytes, uint contentType, string name)
    {
        if (bytes.Length < HeaderSize || U32(bytes, 0) != Magic || U32(bytes, 4) != contentType)
            throw new InvalidDataException($"{name}: це не той файл або він зіпсований (чужа сигнатура).");

        uint size = U32(bytes, 8);
        uint count = U32(bytes, 12);
        if (size > bytes.Length)
            throw new InvalidDataException($"{name}: файл обрізано, є {bytes.Length} байтів із {size}.");
        bytes = bytes[..(int)size];
        long tableEnd = HeaderSize + (long)count * EntrySize;
        if (count == 0 || tableEnd > size)
            throw new InvalidDataException($"{name}: зіпсований список секцій.");

        var entries = new List<(uint Id, uint Offset, uint Size)>();
        for (int at = HeaderSize; at < tableEnd; at += EntrySize)
            entries.Add((U32(bytes, at), U32(bytes, at + 4), U32(bytes, at + 8)));
        entries = [.. entries.OrderBy(e => e.Offset).ThenBy(e => e.Size)];

        var sections = new List<(uint, byte[])>();
        long previousEnd = tableEnd;
        foreach (var e in entries)
        {
            long end = (long)e.Offset + e.Size;
            if (e.Offset < previousEnd || e.Offset % 16 != 0 || end > size)
                throw new InvalidDataException($"{name}: секція 0x{e.Id:X8} лежить за межами файлу або поверх іншої.");
            sections.Add((e.Id, bytes[(int)e.Offset..(int)end].ToArray()));
            previousEnd = end;
        }

        var afterTable = bytes[(int)tableEnd..(int)entries[0].Offset];
        int labelLength = afterTable.IndexOf((byte)0);
        if (labelLength < 0)
            throw new InvalidDataException($"{name}: немає підпису після списку секцій.");

        return new SectionFile(name, contentType, afterTable[..labelLength].ToArray(), sections);
    }

    /// <summary>Байти секції. Їх можна змінювати на місці або замінити цілком.</summary>
    public byte[] this[uint id]
    {
        get => sections[IndexOf(id)].Data;
        set => sections[IndexOf(id)] = (id, value);
    }

    /// <summary>Секція як масив елементів. Зміни в ньому змінюють секцію.</summary>
    public Span<T> Items<T>(uint id) where T : unmanaged
    {
        byte[] data = this[id];
        if (data.Length % Marshal.SizeOf<T>() != 0)
            throw new InvalidDataException($"{name}: секція 0x{id:X8} має неправильний розмір.");
        return MemoryMarshal.Cast<byte, T>(data.AsSpan());
    }

    public byte[] ToBytes()
    {
        int tableEnd = HeaderSize + sections.Count * EntrySize;
        var offsets = new Dictionary<uint, int>();
        int size = tableEnd + label.Length + 1;
        foreach (var (id, data) in sections)
        {
            offsets[id] = Align16(size);
            size = checked(offsets[id] + data.Length);
        }

        byte[] result = new byte[size];
        Put(result, 0, Magic);
        Put(result, 4, contentType);
        Put(result, 8, (uint)size);
        Put(result, 12, (uint)sections.Count);
        label.CopyTo(result, tableEnd);

        int at = HeaderSize;
        foreach (var (id, data) in sections.OrderBy(s => s.Id))
        {
            Put(result, at, id);
            Put(result, at + 4, (uint)offsets[id]);
            Put(result, at + 8, (uint)data.Length);
            at += EntrySize;
            data.CopyTo(result, offsets[id]);
        }
        return result;
    }

    int IndexOf(uint id)
    {
        int index = sections.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new InvalidDataException($"{name}: немає секції 0x{id:X8}.");
    }

    static int Align16(int value) => checked(value + 15) & ~15;
    static uint U32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
    static void Put(byte[] bytes, int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), value);

    /// <summary>Рядок із нулем у кінці, що починається з заданого місця. Нуля немає — null.</summary>
    internal static string? ReadString(ReadOnlySpan<byte> bytes, uint at, Encoding encoding)
    {
        if (at >= bytes.Length) return null;
        bytes = bytes[(int)at..];
        int length = bytes.IndexOf((byte)0);
        return length < 0 ? null : encoding.GetString(bytes[..length]);
    }
}
