namespace NextTorrent.Core.Bencode;

/// <summary>
/// Decoder for Bencode format
/// </summary>
public class BencodeDecoder
{
    private byte[] _data;
    private int _position;

    public BencodeDecoder(byte[] data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _position = 0;
    }

    /// <summary>
    /// Decodes Bencode data into a BencodeValue
    /// </summary>
    public static BencodeValue Decode(byte[] data)
    {
        var decoder = new BencodeDecoder(data);
        return decoder.DecodeNext();
    }

    /// <summary>
    /// Decodes Bencode data from a stream
    /// </summary>
    public static BencodeValue Decode(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return Decode(ms.ToArray());
    }

    /// <summary>
    /// Decodes Bencode data from a file
    /// </summary>
    public static BencodeValue DecodeFromFile(string filePath)
    {
        var data = File.ReadAllBytes(filePath);
        return Decode(data);
    }

    private BencodeValue DecodeNext()
    {
        if (_position >= _data.Length)
            throw new InvalidOperationException("Unexpected end of data");

        var currentByte = (char)_data[_position];

        return currentByte switch
        {
            'i' => DecodeInteger(),
            'l' => DecodeList(),
            'd' => DecodeDictionary(),
            >= '0' and <= '9' => DecodeString(),
            _ => throw new InvalidOperationException($"Invalid Bencode data at position {_position}: unexpected '{currentByte}'")
        };
    }

    private BencodeInteger DecodeInteger()
    {
        // Format: i<number>e
        _position++; // Skip 'i'

        var start = _position;
        while (_position < _data.Length && (char)_data[_position] != 'e')
        {
            _position++;
        }

        if (_position >= _data.Length)
            throw new InvalidOperationException("Unterminated integer");

        var numberStr = System.Text.Encoding.ASCII.GetString(_data, start, _position - start);

        // Validate integer format
        if (string.IsNullOrEmpty(numberStr))
            throw new InvalidOperationException("Empty integer");

        if (numberStr.Length > 1 && numberStr[0] == '0')
            throw new InvalidOperationException("Invalid integer: leading zeros not allowed");

        if (numberStr.Length > 2 && numberStr[0] == '-' && numberStr[1] == '0')
            throw new InvalidOperationException("Invalid integer: -0 not allowed");

        if (!long.TryParse(numberStr, out var value))
            throw new InvalidOperationException($"Invalid integer: {numberStr}");

        _position++; // Skip 'e'

        return new BencodeInteger(value);
    }

    private BencodeString DecodeString()
    {
        // Format: <length>:<contents>
        var start = _position;
        while (_position < _data.Length && (char)_data[_position] != ':')
        {
            _position++;
        }

        if (_position >= _data.Length)
            throw new InvalidOperationException("Unterminated string length");

        var lengthStr = System.Text.Encoding.ASCII.GetString(_data, start, _position - start);

        if (!int.TryParse(lengthStr, out var length) || length < 0)
            throw new InvalidOperationException($"Invalid string length: {lengthStr}");

        _position++; // Skip ':'

        if (_position + length > _data.Length)
            throw new InvalidOperationException("String length exceeds data bounds");

        var value = new byte[length];
        Buffer.BlockCopy(_data, _position, value, 0, length);
        _position += length;

        return new BencodeString(value);
    }

    private BencodeList DecodeList()
    {
        // Format: l<elements>e
        _position++; // Skip 'l'

        var list = new BencodeList();

        while (_position < _data.Length && (char)_data[_position] != 'e')
        {
            list.Add(DecodeNext());
        }

        if (_position >= _data.Length)
            throw new InvalidOperationException("Unterminated list");

        _position++; // Skip 'e'

        return list;
    }

    private BencodeDictionary DecodeDictionary()
    {
        // Format: d<key><value>...e
        _position++; // Skip 'd'

        var dictionary = new BencodeDictionary();
        string? lastKey = null;

        while (_position < _data.Length && (char)_data[_position] != 'e')
        {
            var key = DecodeNext();
            if (key is not BencodeString keyString)
                throw new InvalidOperationException("Dictionary keys must be strings");

            var keyStr = keyString.ToUtf8String();

            // Validate key ordering (keys must be sorted)
            if (lastKey != null && string.CompareOrdinal(lastKey, keyStr) >= 0)
                throw new InvalidOperationException($"Dictionary keys must be sorted: '{lastKey}' should come before '{keyStr}'");

            lastKey = keyStr;

            var value = DecodeNext();
            dictionary.Add(keyStr, value);
        }

        if (_position >= _data.Length)
            throw new InvalidOperationException("Unterminated dictionary");

        _position++; // Skip 'e'

        return dictionary;
    }
}
