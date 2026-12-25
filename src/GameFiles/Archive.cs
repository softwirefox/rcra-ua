using System.Buffers.Binary;

namespace GameFiles;

/// <summary>Читання даних з архіву гри, стисненого чи звичайного (format.md, розділ 4).</summary>
public static class Archive
{
    const int HeaderSize = 32;
    const int BlockEntrySize = 32;
    const int MaxBlockSize = 262_144;
    const byte Lz4Method = 3;

    public static byte[] Read(string path, long offset, int size)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        string name = Path.GetFileName(path);

        byte[] header = new byte[HeaderSize];
        bool compressed = file.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) == HeaderSize
            && header.AsSpan().StartsWith("DSAR"u8);
        return compressed
            ? ReadCompressed(file, name, header, offset, size)
            : ReadAt(file, name, offset, size);
    }

    static byte[] ReadCompressed(FileStream file, string name, byte[] header, long offset, int size)
    {
        uint blockCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
        byte[] table = ReadAt(file, name, HeaderSize, (long)blockCount * BlockEntrySize);

        byte[] result = new byte[size];
        int done = 0;
        for (int at = 0; at < table.Length && done < size; at += BlockEntrySize)
        {
            var entry = table.AsSpan(at, BlockEntrySize);
            long start = BinaryPrimitives.ReadInt64LittleEndian(entry);
            long packedOffset = BinaryPrimitives.ReadInt64LittleEndian(entry[8..]);
            uint unpackedSize = BinaryPrimitives.ReadUInt32LittleEndian(entry[16..]);
            uint packedSize = BinaryPrimitives.ReadUInt32LittleEndian(entry[20..]);

            long wanted = offset + done;
            if (wanted >= start + unpackedSize) continue;
            if (wanted < start || unpackedSize > MaxBlockSize)
                throw new InvalidDataException($"Архів {name}: зіпсований список блоків.");
            if (entry[24] != Lz4Method)
                throw new InvalidDataException($"Архів {name}: невідомий спосіб стиснення {entry[24]}.");

            byte[] block = new byte[unpackedSize];
            if (!Lz4.TryDecode(ReadAt(file, name, packedOffset, packedSize), block))
                throw new InvalidDataException($"Архів {name}: блок не розпаковується, файл зіпсований.");

            int from = (int)(wanted - start);
            int count = Math.Min(block.Length - from, size - done);
            block.AsSpan(from, count).CopyTo(result.AsSpan(done));
            done += count;
        }
        if (done < size)
            throw new InvalidDataException($"Архів {name}: дані виходять за кінець архіву.");
        return result;
    }

    static byte[] ReadAt(FileStream file, string name, long offset, long size)
    {
        if (offset < 0 || offset > file.Length || size > file.Length - offset)
            throw new InvalidDataException($"Архів {name}: дані виходять за кінець файлу.");
        byte[] result = new byte[size];
        file.Position = offset;
        file.ReadExactly(result);
        return result;
    }
}

/// <summary>Декодер «сирого» блоку LZ4 за описом LZ4 Block Format.</summary>
static class Lz4
{
    const int MinMatch = 4;

    /// <summary>Розпаковує блок, який має точно заповнити <paramref name="target"/>.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> target)
    {
        int read = 0, written = 0;
        while (read < source.Length)
        {
            int token = source[read++];

            if (!TryReadLength(source, ref read, token >> 4, out int literals)) return false;
            if (literals > source.Length - read || literals > target.Length - written) return false;
            source.Slice(read, literals).CopyTo(target[written..]);
            read += literals;
            written += literals;

            // Остання послідовність складається лише з літералів.
            if (read == source.Length) return written == target.Length;

            if (source.Length - read < 2) return false;
            int distance = BinaryPrimitives.ReadUInt16LittleEndian(source[read..]);
            read += 2;
            if (!TryReadLength(source, ref read, token & 15, out int match)) return false;
            match += MinMatch;
            if (distance == 0 || distance > written || match > target.Length - written) return false;

            // Копія може перекривати саму себе, тому лише побайтово.
            for (int i = 0; i < match; i++, written++)
                target[written] = target[written - distance];
        }
        return false;
    }

    static bool TryReadLength(ReadOnlySpan<byte> source, ref int read, int start, out int length)
    {
        length = start;
        if (start < 15) return true;
        while (read < source.Length)
        {
            byte next = source[read++];
            length += next;
            if (next < 255) return true;
        }
        return false;
    }
}
