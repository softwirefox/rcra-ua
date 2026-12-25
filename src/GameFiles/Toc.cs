using System.Buffers.Binary;
using System.Text;

namespace GameFiles;

/// <summary>Де лежать дані ассета: елемент секції розміщення (format.md, розділ 3.3).</summary>
public readonly record struct Placement(uint Size, uint Archive, uint Offset, int HeaderOffset);

/// <summary>Зміст гри, файл <c>toc</c> (format.md, розділ 3).</summary>
public sealed class Toc
{
    public const int GroupCount = 256;
    public const int HeaderSize = 36;

    const uint Magic = 0x34E89035;
    const uint ContentType = 0x4D7CF320;
    const uint GroupsId = 0xEDE8ADA9;
    const uint AssetIdsId = 0x506D7B8A;
    const uint PlacementsId = 0x65BCF461;
    const uint ArchivesId = 0x398ABFF0;
    const uint HeadersId = 0x654BDED9;

    const int ArchiveSize = 66;
    const int ArchivePathSize = 40;
    const int ArchiveUnknownEnd = 62;
    const string ModFolder = @"d\mods\";

    readonly record struct Group(uint First, uint Count);

    readonly SectionFile file;

    Toc(SectionFile file) => this.file = file;

    public static Toc Parse(byte[] bytes)
    {
        if (bytes.Length < 20 || Word(0) != Magic)
            throw new InvalidDataException("toc: це не той файл або він зіпсований (чужа сигнатура).");
        if (Word(4) != Word(16))
            throw new InvalidDataException("toc: два поля розміру не збігаються.");

        var toc = new Toc(SectionFile.Parse(bytes.AsSpan(8), ContentType, "toc"));

        var groups = toc.file.Items<Group>(GroupsId);
        if (groups.Length != GroupCount)
            throw new InvalidDataException($"toc: груп має бути {GroupCount}, а їх {groups.Length}.");
        foreach (var g in groups)
            if ((ulong)g.First + g.Count > (ulong)toc.AssetIds.Length)
                throw new InvalidDataException("toc: група виходить за межі списку ассетів.");
        if (toc.AssetIds.Length != toc.Placements.Length)
            throw new InvalidDataException("toc: кількість id і розміщень ассетів різна.");
        if (toc.file[ArchivesId].Length is var length && (length == 0 || length % ArchiveSize != 0))
            throw new InvalidDataException("toc: зіпсований список архівів.");
        return toc;

        uint Word(int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at));
    }

    public byte[] ToBytes()
    {
        byte[] container = file.ToBytes();
        byte[] result = new byte[8 + container.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(result, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)container.Length);
        container.CopyTo(result, 8);
        return result;
    }

    public ReadOnlySpan<ulong> AssetIds => file.Items<ulong>(AssetIdsId);

    public ReadOnlySpan<Placement> Placements => file.Items<Placement>(PlacementsId);

    /// <summary>Номер ассета в <see cref="Placements"/> або -1, якщо в цій групі його немає.</summary>
    public int Find(int group, ulong assetId)
    {
        var (first, count) = file.Items<Group>(GroupsId)[group];
        int index = AssetIds.Slice((int)first, (int)count).BinarySearch(assetId);
        return index < 0 ? -1 : (int)first + index;
    }

    /// <summary>Заголовок ассета (format.md, розділ 3.5).</summary>
    public Span<byte> Header(int asset)
    {
        int offset = Placements[asset].HeaderOffset;
        byte[] headers = file[HeadersId];
        if (offset < 0 || offset % HeaderSize != 0 || offset > headers.Length - HeaderSize)
            throw new InvalidDataException($"toc: ассет {asset} не має заголовка або його зсув зіпсовано.");
        return headers.AsSpan(offset, HeaderSize);
    }

    /// <summary>Шляхи архівів від теки гри.</summary>
    public IReadOnlyList<string> Archives
    {
        get
        {
            byte[] data = file[ArchivesId];
            var paths = new List<string>();
            for (int at = 0; at < data.Length; at += ArchiveSize)
                paths.Add(SectionFile.ReadString(data.AsSpan(at, ArchivePathSize), 0, Encoding.ASCII)
                    ?? throw new InvalidDataException("toc: зіпсований шлях до архіву."));
            return paths;
        }
    }

    /// <summary>Архіви модів. Якщо вони є, то <c>toc</c> уже не оригінальний.</summary>
    public IReadOnlyList<string> ModArchives =>
        [.. Archives.Where(path => path.StartsWith(ModFolder, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Дописує архів і повертає його номер.</summary>
    public int AddArchive(string path)
    {
        if (path.Length >= ArchivePathSize || !Ascii.IsValid(path))
            throw new ArgumentException($"Шлях до архіву має бути з латиниці й коротшим за {ArchivePathSize} символів.");

        byte[] old = file[ArchivesId];
        byte[] added = new byte[ArchiveSize];
        old.AsSpan(ArchivePathSize, ArchiveUnknownEnd - ArchivePathSize).CopyTo(added.AsSpan(ArchivePathSize));
        Encoding.ASCII.GetBytes(path, added);
        file[ArchivesId] = [.. old, .. added];
        return old.Length / ArchiveSize;
    }

    /// <summary>Копія заголовка ассета, у якій записано інший розмір даних.</summary>
    public byte[] HeaderFor(int asset, int size)
    {
        byte[] header = Header(asset).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), size);
        return header;
    }

    /// <summary>Спрямовує наявний ассет на інші дані. У його заголовку змінюється лише розмір.</summary>
    public void Redirect(int asset, int size, int archive, uint offset)
    {
        HeaderFor(asset, size).CopyTo(Header(asset));
        ref var placement = ref file.Items<Placement>(PlacementsId)[asset];
        placement = placement with { Size = (uint)size, Archive = (uint)archive, Offset = offset };
    }
}
