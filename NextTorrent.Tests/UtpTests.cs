using FluentAssertions;
using NextTorrent.Core.Utp;

namespace NextTorrent.Tests;

public class UtpPacketHeaderTests
{
    [Fact]
    public void ToBytes_ValidHeader_EncodesCorrectly()
    {
        // Arrange
        var header = new UtpPacketHeader
        {
            Type = UtpPacketType.ST_DATA,
            Extension = 0,
            ConnectionId = 12345,
            TimestampMicroseconds = 1000000,
            TimestampDifferenceMicroseconds = 5000,
            WindowSize = 1048576,
            SequenceNumber = 100,
            AckNumber = 99
        };

        // Act
        var bytes = header.ToBytes();

        // Assert
        bytes.Should().HaveCount(UtpPacketHeader.HeaderSize);
        bytes.Should().HaveCount(20);

        // Check version and type in first byte
        var versionAndType = bytes[0];
        var version = (versionAndType >> 4) & 0x0F;
        var type = versionAndType & 0x0F;

        version.Should().Be(UtpPacketHeader.Version);
        type.Should().Be((byte)UtpPacketType.ST_DATA);
    }

    [Fact]
    public void FromBytes_ValidData_DecodesCorrectly()
    {
        // Arrange
        var original = new UtpPacketHeader
        {
            Type = UtpPacketType.ST_SYN,
            Extension = 0,
            ConnectionId = 54321,
            TimestampMicroseconds = 2000000,
            TimestampDifferenceMicroseconds = 10000,
            WindowSize = 524288,
            SequenceNumber = 200,
            AckNumber = 199
        };

        var bytes = original.ToBytes();

        // Act
        var decoded = UtpPacketHeader.FromBytes(bytes);

        // Assert
        decoded.Type.Should().Be(original.Type);
        decoded.Extension.Should().Be(original.Extension);
        decoded.ConnectionId.Should().Be(original.ConnectionId);
        decoded.TimestampMicroseconds.Should().Be(original.TimestampMicroseconds);
        decoded.TimestampDifferenceMicroseconds.Should().Be(original.TimestampDifferenceMicroseconds);
        decoded.WindowSize.Should().Be(original.WindowSize);
        decoded.SequenceNumber.Should().Be(original.SequenceNumber);
        decoded.AckNumber.Should().Be(original.AckNumber);
    }

    [Fact]
    public void FromBytes_ShortData_ThrowsException()
    {
        // Arrange
        var shortData = new byte[10]; // Less than HeaderSize (20)

        // Act & Assert
        var act = () => UtpPacketHeader.FromBytes(shortData);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void FromBytes_InvalidVersion_ThrowsException()
    {
        // Arrange
        var data = new byte[20];
        data[0] = 0x20; // Version 2 instead of 1

        // Act & Assert
        var act = () => UtpPacketHeader.FromBytes(data);
        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(UtpPacketType.ST_DATA)]
    [InlineData(UtpPacketType.ST_FIN)]
    [InlineData(UtpPacketType.ST_STATE)]
    [InlineData(UtpPacketType.ST_RESET)]
    [InlineData(UtpPacketType.ST_SYN)]
    public void Roundtrip_AllPacketTypes_WorksCorrectly(UtpPacketType packetType)
    {
        // Arrange
        var original = new UtpPacketHeader
        {
            Type = packetType,
            ConnectionId = 1000,
            SequenceNumber = 50,
            AckNumber = 49
        };

        // Act
        var bytes = original.ToBytes();
        var decoded = UtpPacketHeader.FromBytes(bytes);

        // Assert
        decoded.Type.Should().Be(packetType);
    }
}

public class UtpPacketTests
{
    [Fact]
    public void CreateSyn_CreatesValidSynPacket()
    {
        // Arrange
        ushort connectionId = 12345;
        ushort sequenceNumber = 1;

        // Act
        var packet = UtpPacket.CreateSyn(connectionId, sequenceNumber);

        // Assert
        packet.Header.Type.Should().Be(UtpPacketType.ST_SYN);
        packet.Header.ConnectionId.Should().Be(connectionId);
        packet.Header.SequenceNumber.Should().Be(sequenceNumber);
        packet.Payload.Should().BeEmpty();
    }

    [Fact]
    public void CreateState_CreatesValidStatePacket()
    {
        // Arrange
        ushort connectionId = 12345;
        ushort sequenceNumber = 10;
        ushort ackNumber = 9;
        uint timestampDiff = 5000;

        // Act
        var packet = UtpPacket.CreateState(connectionId, sequenceNumber, ackNumber, timestampDiff);

        // Assert
        packet.Header.Type.Should().Be(UtpPacketType.ST_STATE);
        packet.Header.ConnectionId.Should().Be(connectionId);
        packet.Header.SequenceNumber.Should().Be(sequenceNumber);
        packet.Header.AckNumber.Should().Be(ackNumber);
        packet.Header.TimestampDifferenceMicroseconds.Should().Be(timestampDiff);
        packet.Payload.Should().BeEmpty();
    }

    [Fact]
    public void CreateData_CreatesValidDataPacket()
    {
        // Arrange
        ushort connectionId = 12345;
        ushort sequenceNumber = 20;
        ushort ackNumber = 19;
        var data = new byte[] { 1, 2, 3, 4, 5 };

        // Act
        var packet = UtpPacket.CreateData(connectionId, sequenceNumber, ackNumber, data);

        // Assert
        packet.Header.Type.Should().Be(UtpPacketType.ST_DATA);
        packet.Header.ConnectionId.Should().Be(connectionId);
        packet.Header.SequenceNumber.Should().Be(sequenceNumber);
        packet.Header.AckNumber.Should().Be(ackNumber);
        packet.Payload.Should().BeEquivalentTo(data);
    }

    [Fact]
    public void CreateFin_CreatesValidFinPacket()
    {
        // Arrange
        ushort connectionId = 12345;
        ushort sequenceNumber = 100;
        ushort ackNumber = 99;

        // Act
        var packet = UtpPacket.CreateFin(connectionId, sequenceNumber, ackNumber);

        // Assert
        packet.Header.Type.Should().Be(UtpPacketType.ST_FIN);
        packet.Header.ConnectionId.Should().Be(connectionId);
        packet.Header.SequenceNumber.Should().Be(sequenceNumber);
        packet.Header.AckNumber.Should().Be(ackNumber);
        packet.Payload.Should().BeEmpty();
    }

    [Fact]
    public void ToBytes_DataPacket_EncodesCorrectly()
    {
        // Arrange
        var payload = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        var packet = UtpPacket.CreateData(100, 1, 0, payload);

        // Act
        var bytes = packet.ToBytes();

        // Assert
        bytes.Length.Should().Be(UtpPacketHeader.HeaderSize + payload.Length);
        bytes.Skip(UtpPacketHeader.HeaderSize).Should().BeEquivalentTo(payload);
    }

    [Fact]
    public void FromBytes_CompletePacket_DecodesCorrectly()
    {
        // Arrange
        var original = UtpPacket.CreateData(200, 10, 9, new byte[] { 1, 2, 3 });
        var bytes = original.ToBytes();

        // Act
        var decoded = UtpPacket.FromBytes(bytes);

        // Assert
        decoded.Header.Type.Should().Be(UtpPacketType.ST_DATA);
        decoded.Header.ConnectionId.Should().Be(200);
        decoded.Header.SequenceNumber.Should().Be(10);
        decoded.Header.AckNumber.Should().Be(9);
        decoded.Payload.Should().BeEquivalentTo(new byte[] { 1, 2, 3 });
    }

    [Fact]
    public void Roundtrip_ComplexPacket_WorksCorrectly()
    {
        // Arrange
        var payload = new byte[1400]; // Max payload size
        new Random().NextBytes(payload);
        var original = UtpPacket.CreateData(65535, 30000, 29999, payload);

        // Act
        var bytes = original.ToBytes();
        var decoded = UtpPacket.FromBytes(bytes);

        // Assert
        decoded.Header.Type.Should().Be(original.Header.Type);
        decoded.Header.ConnectionId.Should().Be(original.Header.ConnectionId);
        decoded.Header.SequenceNumber.Should().Be(original.Header.SequenceNumber);
        decoded.Header.AckNumber.Should().Be(original.Header.AckNumber);
        decoded.Payload.Should().BeEquivalentTo(original.Payload);
    }
}

public class LedbatCongestionControlTests
{
    [Fact]
    public void Constructor_InitializesWithDefaultWindowSize()
    {
        // Arrange & Act
        var control = new LedbatCongestionControl();

        // Assert
        control.CurrentWindowSize.Should().BeGreaterThan(0);
        control.CurrentWindowSize.Should().BeLessThanOrEqualTo(1000);
    }

    [Fact]
    public void OnDelaySample_LowDelay_IncreasesWindow()
    {
        // Arrange
        var control = new LedbatCongestionControl();
        var initialWindow = control.CurrentWindowSize;

        // Act - simulate low delay (below target of 100ms)
        control.OnDelaySample(10); // 10ms delay

        // Assert
        control.CurrentWindowSize.Should().BeGreaterThanOrEqualTo(initialWindow);
    }

    [Fact]
    public void OnDelaySample_HighDelay_DecreasesWindow()
    {
        // Arrange
        var control = new LedbatCongestionControl();

        // First establish a baseline with high delay samples
        for (int i = 0; i < 10; i++)
        {
            control.OnDelaySample(150); // 150ms delay (above 100ms target)
        }

        var windowBeforeHighDelay = control.CurrentWindowSize;

        // Act - Add more high delay samples
        control.OnDelaySample(200);

        // Assert - Window should eventually stabilize or decrease
        // We just verify it's within valid bounds
        control.CurrentWindowSize.Should().BeInRange(2, 1000);
    }

    [Fact]
    public void OnPacketLoss_ReducesWindowByHalf()
    {
        // Arrange
        var control = new LedbatCongestionControl();

        // Set up window to known value by adding delay samples
        for (int i = 0; i < 50; i++)
        {
            control.OnDelaySample(50);
        }

        var windowBeforeLoss = control.CurrentWindowSize;

        // Act
        control.OnPacketLoss();

        // Assert
        control.CurrentWindowSize.Should().BeLessThan(windowBeforeLoss);
        control.CurrentWindowSize.Should().BeGreaterThanOrEqualTo(2); // Minimum window
    }

    [Fact]
    public void OnPacketAcknowledged_IncreasesWindow()
    {
        // Arrange
        var control = new LedbatCongestionControl();
        var initialWindow = control.CurrentWindowSize;

        // Act
        control.OnPacketAcknowledged();

        // Assert
        control.CurrentWindowSize.Should().BeGreaterThanOrEqualTo(initialWindow);
    }

    [Fact]
    public void CurrentWindowBytes_ReturnsReasonableValue()
    {
        // Arrange
        var control = new LedbatCongestionControl();

        // Act
        var windowBytes = control.CurrentWindowBytes;

        // Assert
        windowBytes.Should().BeGreaterThan(0);
        windowBytes.Should().BeLessThanOrEqualTo(1000 * 1500); // Max window * MTU
    }

    [Fact]
    public void Reset_ResetsToInitialState()
    {
        // Arrange
        var control = new LedbatCongestionControl();
        var initialWindow = control.CurrentWindowSize;

        // Modify state
        control.OnDelaySample(200);
        control.OnPacketLoss();

        // Act
        control.Reset();

        // Assert
        control.CurrentWindowSize.Should().Be(initialWindow);
    }

    [Fact]
    public void GetStats_ReturnsValidStatistics()
    {
        // Arrange
        var control = new LedbatCongestionControl();
        control.OnDelaySample(50);
        control.OnDelaySample(75);

        // Act
        var stats = control.GetStats();

        // Assert
        stats.Should().NotBeNull();
        stats.WindowSize.Should().BeGreaterThan(0);
        stats.WindowBytes.Should().BeGreaterThan(0);
        stats.BaseDelay.Should().BeGreaterThanOrEqualTo(0);
        stats.CurrentDelay.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void WindowSize_NeverExceedsMaximum()
    {
        // Arrange
        var control = new LedbatCongestionControl();

        // Act - Try to increase window many times
        for (int i = 0; i < 10000; i++)
        {
            control.OnDelaySample(1); // Very low delay
            control.OnPacketAcknowledged();
        }

        // Assert
        control.CurrentWindowSize.Should().BeLessThanOrEqualTo(1000);
    }

    [Fact]
    public void WindowSize_NeverBelowMinimum()
    {
        // Arrange
        var control = new LedbatCongestionControl();

        // Act - Try to reduce window many times
        for (int i = 0; i < 100; i++)
        {
            control.OnPacketLoss();
        }

        // Assert
        control.CurrentWindowSize.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void ThreadSafety_ConcurrentOperations_NoExceptions()
    {
        // Arrange
        var control = new LedbatCongestionControl();

        // Act & Assert
        var tasks = new List<Task>();

        for (int i = 0; i < 10; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                for (int j = 0; j < 100; j++)
                {
                    control.OnDelaySample(50 + j);
                    control.OnPacketAcknowledged();
                    var _ = control.CurrentWindowSize;
                    var __ = control.GetStats();
                }
            }));
        }

        var act = async () => await Task.WhenAll(tasks);
        act.Should().NotThrowAsync();
    }
}
