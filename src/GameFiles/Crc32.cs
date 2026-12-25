using System.Text;

namespace GameFiles;

/// <summary>CRC-32 із відбитим поліномом: для хешів ключів і для перевірки zip.</summary>
public static class Crc32
{
    const uint Polynomial = 0xEDB88320;

    static readonly uint[] Table = BuildTable();

    /// <summary>Хеш ключа тексту (format.md, розділ 5): своє початкове значення, без інверсії в кінці.</summary>
    public static uint OfKey(string key) => Update(Polynomial, Encoding.ASCII.GetBytes(key));

    /// <summary>Звичайна CRC-32, як у zip.</summary>
    public static uint OfZip(ReadOnlySpan<byte> bytes) => ~Update(uint.MaxValue, bytes);

    static uint Update(uint state, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
            state = Table[(byte)(state ^ b)] ^ (state >> 8);
        return state;
    }

    static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ Polynomial : value >> 1;
            table[i] = value;
        }
        return table;
    }
}
