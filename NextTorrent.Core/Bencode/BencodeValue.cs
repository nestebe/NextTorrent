namespace NextTorrent.Core.Bencode;

/// <summary>
/// Base class for all Bencode value types
/// </summary>
public abstract class BencodeValue
{
    public abstract BencodeType Type { get; }

    public virtual BencodeString? AsString() => this as BencodeString;
    public virtual BencodeInteger? AsInteger() => this as BencodeInteger;
    public virtual BencodeList? AsList() => this as BencodeList;
    public virtual BencodeDictionary? AsDictionary() => this as BencodeDictionary;

    public abstract byte[] Encode();
}

/// <summary>
/// Represents a Bencode string (byte array)
/// Format: &lt;length&gt;:&lt;contents&gt;
/// </summary>
public class BencodeString : BencodeValue
{
    public byte[] Value { get; }

    public override BencodeType Type => BencodeType.String;

    public BencodeString(byte[] value)
    {
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    public BencodeString(string value) : this(System.Text.Encoding.UTF8.GetBytes(value))
    {
    }

    public string ToUtf8String() => System.Text.Encoding.UTF8.GetString(Value);

    public override byte[] Encode()
    {
        var length = System.Text.Encoding.ASCII.GetBytes(Value.Length.ToString());
        var result = new byte[length.Length + 1 + Value.Length];

        Buffer.BlockCopy(length, 0, result, 0, length.Length);
        result[length.Length] = (byte)':';
        Buffer.BlockCopy(Value, 0, result, length.Length + 1, Value.Length);

        return result;
    }

    public override string ToString() => $"\"{ToUtf8String()}\"";
}

/// <summary>
/// Represents a Bencode integer
/// Format: i&lt;number&gt;e
/// </summary>
public class BencodeInteger : BencodeValue
{
    public long Value { get; }

    public override BencodeType Type => BencodeType.Integer;

    public BencodeInteger(long value)
    {
        Value = value;
    }

    public override byte[] Encode()
    {
        return System.Text.Encoding.ASCII.GetBytes($"i{Value}e");
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Represents a Bencode list
/// Format: l&lt;elements&gt;e
/// </summary>
public class BencodeList : BencodeValue
{
    public List<BencodeValue> Values { get; }

    public override BencodeType Type => BencodeType.List;

    public BencodeList()
    {
        Values = new List<BencodeValue>();
    }

    public BencodeList(IEnumerable<BencodeValue> values)
    {
        Values = new List<BencodeValue>(values);
    }

    public void Add(BencodeValue value) => Values.Add(value);

    public override byte[] Encode()
    {
        using var ms = new MemoryStream();
        ms.WriteByte((byte)'l');

        foreach (var value in Values)
        {
            var encoded = value.Encode();
            ms.Write(encoded, 0, encoded.Length);
        }

        ms.WriteByte((byte)'e');
        return ms.ToArray();
    }

    public override string ToString() => $"[{string.Join(", ", Values)}]";
}

/// <summary>
/// Represents a Bencode dictionary
/// Format: d&lt;key&gt;&lt;value&gt;...e
/// Keys must be strings and sorted
/// </summary>
public class BencodeDictionary : BencodeValue
{
    public SortedDictionary<string, BencodeValue> Values { get; }

    public override BencodeType Type => BencodeType.Dictionary;

    public BencodeDictionary()
    {
        Values = new SortedDictionary<string, BencodeValue>(StringComparer.Ordinal);
    }

    public void Add(string key, BencodeValue value)
    {
        Values[key] = value;
    }

    public bool TryGetValue(string key, out BencodeValue? value)
    {
        return Values.TryGetValue(key, out value);
    }

    public BencodeValue? this[string key]
    {
        get => Values.TryGetValue(key, out var value) ? value : null;
        set
        {
            if (value != null)
                Values[key] = value;
        }
    }

    public override byte[] Encode()
    {
        using var ms = new MemoryStream();
        ms.WriteByte((byte)'d');

        foreach (var kvp in Values)
        {
            var keyBytes = new BencodeString(kvp.Key).Encode();
            ms.Write(keyBytes, 0, keyBytes.Length);

            var valueBytes = kvp.Value.Encode();
            ms.Write(valueBytes, 0, valueBytes.Length);
        }

        ms.WriteByte((byte)'e');
        return ms.ToArray();
    }

    public override string ToString()
    {
        var items = string.Join(", ", Values.Select(kvp => $"{kvp.Key}: {kvp.Value}"));
        return $"{{{items}}}";
    }
}

public enum BencodeType
{
    String,
    Integer,
    List,
    Dictionary
}
