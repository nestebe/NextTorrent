using FluentAssertions;
using NextTorrent.Core.Bencode;
using System.Text;

namespace NextTorrent.Tests;

public class BencodeDecoderTests
{
    [Fact]
    public void DecodeString_SimpleString_ReturnsCorrectValue()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("4:spam");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeString>();
        var stringValue = (BencodeString)result;
        stringValue.ToUtf8String().Should().Be("spam");
    }

    [Fact]
    public void DecodeString_EmptyString_ReturnsEmptyValue()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("0:");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeString>();
        var stringValue = (BencodeString)result;
        stringValue.ToUtf8String().Should().BeEmpty();
    }

    [Fact]
    public void DecodeInteger_PositiveInteger_ReturnsCorrectValue()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("i42e");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeInteger>();
        var intValue = (BencodeInteger)result;
        intValue.Value.Should().Be(42);
    }

    [Fact]
    public void DecodeInteger_NegativeInteger_ReturnsCorrectValue()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("i-42e");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeInteger>();
        var intValue = (BencodeInteger)result;
        intValue.Value.Should().Be(-42);
    }

    [Fact]
    public void DecodeInteger_Zero_ReturnsZero()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("i0e");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeInteger>();
        var intValue = (BencodeInteger)result;
        intValue.Value.Should().Be(0);
    }

    [Fact]
    public void DecodeList_SimpleList_ReturnsCorrectValues()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("l4:spam4:eggse");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeList>();
        var listValue = (BencodeList)result;
        listValue.Values.Should().HaveCount(2);
        ((BencodeString)listValue.Values[0]).ToUtf8String().Should().Be("spam");
        ((BencodeString)listValue.Values[1]).ToUtf8String().Should().Be("eggs");
    }

    [Fact]
    public void DecodeList_EmptyList_ReturnsEmptyList()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("le");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeList>();
        var listValue = (BencodeList)result;
        listValue.Values.Should().BeEmpty();
    }

    [Fact]
    public void DecodeDictionary_SimpleDictionary_ReturnsCorrectValues()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("d3:cow3:moo4:spam4:eggse");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeDictionary>();
        var dictValue = (BencodeDictionary)result;
        dictValue.Values.Should().HaveCount(2);
        ((BencodeString)dictValue.Values["cow"]).ToUtf8String().Should().Be("moo");
        ((BencodeString)dictValue.Values["spam"]).ToUtf8String().Should().Be("eggs");
    }

    [Fact]
    public void DecodeDictionary_EmptyDictionary_ReturnsEmptyDictionary()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("de");

        // Act
        var result = BencodeDecoder.Decode(data);

        // Assert
        result.Should().BeOfType<BencodeDictionary>();
        var dictValue = (BencodeDictionary)result;
        dictValue.Values.Should().BeEmpty();
    }

    [Fact]
    public void Decode_InvalidFormat_ThrowsException()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes("invalid");

        // Act & Assert
        var act = () => BencodeDecoder.Decode(data);
        act.Should().Throw<Exception>();
    }
}

public class BencodeEncoderTests
{
    [Fact]
    public void EncodeString_SimpleString_ReturnsCorrectEncoding()
    {
        // Arrange
        var value = new BencodeString("spam");

        // Act
        var result = BencodeEncoder.Encode(value);

        // Assert
        Encoding.UTF8.GetString(result).Should().Be("4:spam");
    }

    [Fact]
    public void EncodeString_EmptyString_ReturnsCorrectEncoding()
    {
        // Arrange
        var value = new BencodeString("");

        // Act
        var result = BencodeEncoder.Encode(value);

        // Assert
        Encoding.UTF8.GetString(result).Should().Be("0:");
    }

    [Fact]
    public void EncodeInteger_PositiveInteger_ReturnsCorrectEncoding()
    {
        // Arrange
        var value = new BencodeInteger(42);

        // Act
        var result = BencodeEncoder.Encode(value);

        // Assert
        Encoding.UTF8.GetString(result).Should().Be("i42e");
    }

    [Fact]
    public void EncodeInteger_NegativeInteger_ReturnsCorrectEncoding()
    {
        // Arrange
        var value = new BencodeInteger(-42);

        // Act
        var result = BencodeEncoder.Encode(value);

        // Assert
        Encoding.UTF8.GetString(result).Should().Be("i-42e");
    }

    [Fact]
    public void EncodeInteger_Zero_ReturnsCorrectEncoding()
    {
        // Arrange
        var value = new BencodeInteger(0);

        // Act
        var result = BencodeEncoder.Encode(value);

        // Assert
        Encoding.UTF8.GetString(result).Should().Be("i0e");
    }

    [Fact]
    public void EncodeAndDecode_ComplexStructure_Roundtrip()
    {
        // Arrange
        var original = new BencodeDictionary();
        original.Add("announce", new BencodeString("http://tracker.example.com:6969/announce"));

        var infoDict = new BencodeDictionary();
        infoDict.Add("name", new BencodeString("test.txt"));
        infoDict.Add("length", new BencodeInteger(1024));
        infoDict.Add("piece length", new BencodeInteger(262144));

        original.Add("info", infoDict);

        // Act
        var encoded = BencodeEncoder.Encode(original);
        var decoded = BencodeDecoder.Decode(encoded);

        // Assert
        decoded.Should().BeOfType<BencodeDictionary>();
        var decodedDict = (BencodeDictionary)decoded;
        ((BencodeString)decodedDict.Values["announce"]).ToUtf8String().Should().Be("http://tracker.example.com:6969/announce");

        var decodedInfoDict = (BencodeDictionary)decodedDict.Values["info"];
        ((BencodeString)decodedInfoDict.Values["name"]).ToUtf8String().Should().Be("test.txt");
        ((BencodeInteger)decodedInfoDict.Values["length"]).Value.Should().Be(1024);
        ((BencodeInteger)decodedInfoDict.Values["piece length"]).Value.Should().Be(262144);
    }
}
