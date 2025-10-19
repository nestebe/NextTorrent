namespace NextTorrent.Core.Bencode;

/// <summary>
/// Encoder for Bencode format
/// </summary>
public static class BencodeEncoder
{
    /// <summary>
    /// Encodes a BencodeValue to byte array
    /// </summary>
    public static byte[] Encode(BencodeValue value)
    {
        if (value == null)
            throw new ArgumentNullException(nameof(value));

        return value.Encode();
    }

    /// <summary>
    /// Encodes a BencodeValue to a stream
    /// </summary>
    public static void Encode(BencodeValue value, Stream stream)
    {
        var encoded = Encode(value);
        stream.Write(encoded, 0, encoded.Length);
    }

    /// <summary>
    /// Encodes a BencodeValue to a file
    /// </summary>
    public static void EncodeToFile(BencodeValue value, string filePath)
    {
        var encoded = Encode(value);
        File.WriteAllBytes(filePath, encoded);
    }

    /// <summary>
    /// Creates a BencodeString from a string
    /// </summary>
    public static BencodeString String(string value) => new(value);

    /// <summary>
    /// Creates a BencodeString from bytes
    /// </summary>
    public static BencodeString String(byte[] value) => new(value);

    /// <summary>
    /// Creates a BencodeInteger
    /// </summary>
    public static BencodeInteger Integer(long value) => new(value);

    /// <summary>
    /// Creates a BencodeList
    /// </summary>
    public static BencodeList List(params BencodeValue[] values) => new(values);

    /// <summary>
    /// Creates a BencodeDictionary
    /// </summary>
    public static BencodeDictionary Dictionary() => new();

    /// <summary>
    /// Creates a BencodeDictionary with initial values
    /// </summary>
    public static BencodeDictionary Dictionary(params (string key, BencodeValue value)[] items)
    {
        var dict = new BencodeDictionary();
        foreach (var (key, value) in items)
        {
            dict.Add(key, value);
        }
        return dict;
    }
}
