using System.Text;

namespace GameFiles;

/// <summary>
/// Таблиця тексту однієї мови (format.md, розділ 5). Змінювати можна лише тексти:
/// ключі, хеші й прапорці переносяться такими, як були.
/// </summary>
public sealed class TextTable
{
    public const ulong AssetId = 0xBE55D94F171BF8DE;
    public const uint ContentType = 0x122BB0AB;

    const uint CountId = 0xD540A903;
    const uint HashesId = 0x06A58050;
    const uint SortedHashesId = 0xC43731B5;
    const uint SortedIndexesId = 0x0CD2CFE9;
    const uint KeyOffsetsId = 0xA4EA55B2;
    const uint TextOffsetsId = 0xF80DEEB4;
    const uint FlagsId = 0xB0653243;
    const uint KeyPoolId = 0x4D73CEBD;
    const uint TextPoolId = 0x70A382B8;

    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    readonly SectionFile file;
    readonly string[] keys;
    readonly string[] texts;
    readonly Dictionary<string, int> indexes = [];

    /// <param name="bytes">Дані ассета без 36-байтового заголовка.</param>
    /// <param name="name">Як назвати таблицю в повідомленнях про помилки.</param>
    public TextTable(byte[] bytes, string name)
    {
        file = SectionFile.Parse(bytes, ContentType, name);

        var counts = file.Items<uint>(CountId);
        var hashes = file.Items<uint>(HashesId);
        var sortedHashes = file.Items<uint>(SortedHashesId);
        var sortedIndexes = file.Items<ushort>(SortedIndexesId);
        var keyOffsets = file.Items<uint>(KeyOffsetsId);
        var textOffsets = file.Items<uint>(TextOffsetsId);
        int count = hashes.Length;
        if (counts.Length != 1 || counts[0] != count || sortedHashes.Length != count || sortedIndexes.Length != count
            || keyOffsets.Length != count || textOffsets.Length != count || file[FlagsId].Length != 4 * count)
            throw new InvalidDataException($"{name}: розміри секцій не відповідають кількості записів.");

        keys = new string[count];
        texts = new string[count];
        for (int i = 0; i < count; i++)
        {
            keys[i] = SectionFile.ReadString(file[KeyPoolId], keyOffsets[i], Encoding.ASCII)
                ?? throw new InvalidDataException($"{name}: ключ запису {i} за межами файлу.");
            if (Crc32.OfKey(keys[i]) != hashes[i] || !indexes.TryAdd(keys[i], i))
                throw new InvalidDataException($"{name}: зіпсований ключ запису {i}.");
            try
            {
                texts[i] = SectionFile.ReadString(file[TextPoolId], textOffsets[i], StrictUtf8)
                    ?? throw new InvalidDataException($"{name}: текст «{keys[i]}» за межами файлу.");
            }
            catch (DecoderFallbackException)
            {
                throw new InvalidDataException($"{name}: текст «{keys[i]}» зіпсований, це не UTF-8.");
            }
        }

        for (int i = 0; i < count; i++)
            if (sortedIndexes[i] >= count || hashes[sortedIndexes[i]] != sortedHashes[i]
                || i > 0 && sortedHashes[i] < sortedHashes[i - 1])
                throw new InvalidDataException($"{name}: зіпсований список хешів.");
    }

    /// <summary>Ключі в порядку записів.</summary>
    public IReadOnlyList<string> Keys => keys;

    /// <summary>Тексти в порядку записів, у тому вигляді, як їх зберігає гра.</summary>
    public IReadOnlyList<string> Texts => texts;

    /// <summary>Номер запису або -1.</summary>
    public int IndexOf(string key) => indexes.GetValueOrDefault(key, -1);

    /// <summary>Прапорець запису. Його зміст невідомий.</summary>
    public byte Flag(int index) => file[FlagsId][index];

    /// <summary>Замінює текст. Повертає false, якщо він такий самий.</summary>
    public bool SetText(int index, string text)
    {
        if (text.Contains('\0'))
            throw new InvalidDataException($"У тексті «{keys[index]}» є нульовий символ.");
        if (texts[index] == text) return false;
        texts[index] = text;
        return true;
    }

    /// <summary>Замінює тексти за ключами. Повертає ключі, яких у таблиці немає.</summary>
    public List<string> Apply(IReadOnlyDictionary<string, string> changes)
    {
        var missing = new List<string>();
        foreach (var (key, text) in changes)
        {
            int index = IndexOf(key);
            if (index < 0) missing.Add(key);
            else SetText(index, text);
        }
        return missing;
    }

    public byte[] ToBytes()
    {
        var pool = new MemoryStream();
        pool.WriteByte(0); // спільний порожній рядок
        var offsets = file.Items<uint>(TextOffsetsId);
        for (int i = 0; i < texts.Length; i++)
        {
            offsets[i] = texts[i].Length == 0 ? 0 : (uint)pool.Position;
            if (texts[i].Length == 0) continue;
            pool.Write(StrictUtf8.GetBytes(texts[i]));
            pool.WriteByte(0);
        }
        file[TextPoolId] = pool.ToArray();
        return file.ToBytes();
    }
}
