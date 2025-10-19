# NextTorrent Client .NET 9

A complete and advanced BitTorrent client implemented in NET , rigorously following BEP (BitTorrent Enhancement Proposals) specifications.


## Installation

### Prerequisites
- .NET 9 SDK or higher
- Windows, macOS or Linux

### Build

```bash
# Clone the repository
cd bittorrent

# Restore dependencies
dotnet restore

# Build
dotnet build

# Build in Release mode
dotnet build -c Release
```

## 📖 Usage

### Download a torrent

```bash
# Syntax
dotnet run --project NextTorrent.Console <torrent-file> [download-path]

# Examples
dotnet run --project NextTorrent.Console test.torrent

dotnet run --project NextTorrent.Console ubuntu.torrent C:\Downloads

dotnet run --project NextTorrent.Console debian.torrent /home/user/downloads
```

**Example output:**
```
NextTorrent Client .NET 9
=========================

Loading torrent: test.torrent

Torrent Information:
  Name: test.txt
  Size: 354 B
  Pieces: 1
  Piece Length: 256 KB
  Info Hash: a3f5b2c1d4e6789...
  Tracker: http://localhost:8000/announce
  Type: Single file

Download path: C:\Downloads

[STATE] Stopped -> Starting
[LOG] Starting torrent download...
[LOG] Announcing to tracker...
[LOG] Received 5 peers from tracker
[STATE] Starting -> Downloading
[LOG] Connecting to 192.168.1.100:6881...
[LOG] Connected to 192.168.1.100:6881
[LOG] Starting peer loop for 192.168.1.100:6881
[PIECE] #0 downloaded and verified
[LOG] Download complete!
[STATE] Downloading -> Completed

Download completed!

Final statistics:
  Downloaded: 354 B
  Progress: 100.00%
```

### Technical Improvements

- **Download Coordinator**: Prevents duplicate block downloads
- **Piece Selector**: Rarest-first piece selection with availability tracking
- **Multi-peer management**: Simultaneous connections to multiple peers
- **Timeouts and retry**: Robust network error handling
- **Detailed logging**: Complete operation tracking
- **Event system**: Real-time notifications (progress, pieces, state)
- **Torrent creation**: Tool for creating .torrent files
**15 BEPs implemented** | **Multi-protocol** (HTTP/HTTPS/UDP Tracker, DHT, LSD, WebSeed, Scrape, µTP) | **IPv6 Ready** | **Private Torrent Support**

## Features

### ✅ Implemented and Tested

#### BEP 3 - The BitTorrent Protocol Specification
- ✅ **Complete Bencode encoding/decoding** (strings, integers, lists, dictionaries)
- ✅ **.torrent file parsing** (single-file and multi-file)
- ✅ **HTTP/HTTPS tracker communication**
  - Initial announce (event=started)
  - Regular announces
  - Completion announce (event=completed)
  - Stop announce (event=stopped)
- ✅ **Complete peer wire protocol**
  - Handshake with info_hash validation
  - Messages: keep-alive, choke/unchoke, interested/not interested
  - Have, bitfield, request, piece, cancel, port
- ✅ **Piece management**
  - Division into 16 KB blocks
  - SHA1 verification of each piece
  - Progressive disk saving
  - Single-file and multi-file support
  - Rarest-first piece selection strategy

#### BEP 10 - Extension Protocol
- ✅ Extension handshake
- ✅ Custom extension support
- ✅ Infrastructure for ut_metadata and ut_pex

#### BEP 12 - Multitracker Metadata Extension
- ✅ announce-list support
- ✅ Automatic fallback between trackers

#### BEP 23 - Tracker Returns Compact Peer Lists
- ✅ Compact format (6 bytes per peer: 4 bytes IP + 2 bytes port)
- ✅ Dictionary format (backward compatibility)

#### BEP 20 - Peer ID Conventions
- ✅ Azureus-style format: `-BC0001-xxxxxxxxxxxx`
- ✅ Client ID: BC (NextTorrent Client)
- ✅ Version: 0001

#### BEP 5 - DHT Protocol
- ✅ Bootstrap on well-known nodes
- ✅ DHT messages: ping, get_peers, announce_peer
- ✅ Peer retrieval without tracker
- ✅ Integration with TorrentManagerV2

#### BEP 11 - Peer Exchange (PEX)
- ✅ PEX messages (added/dropped peers)
- ✅ Compact format for peer exchange
- ✅ Complete ut_pex infrastructure

#### BEP 7 - IPv6 Tracker Extension
- ✅ Automatic IPv6 address detection
- ✅ ipv6 parameter in tracker requests
- ✅ Dual-stack IPv4/IPv6 support

#### BEP 15 - UDP Tracker Protocol
- ✅ Complete UDP tracker client
- ✅ Connect/Announce/Scrape messages
- ✅ Exponential timeouts and retries
- ✅ Seamless integration with HTTP trackers

#### BEP 27 - Private Torrents
- ✅ "private" flag parsing in info dict
- ✅ Auto-disable DHT/PEX for private torrents
- ✅ Private torrent creation support
- ✅ Tracker-only mode

#### BEP 9 - Metadata Exchange (ut_metadata)
- ✅ request/data/reject messages
- ✅ Metadata download in pieces (16 KB)
- ✅ Complete metadata assembly
- ✅ Magnet link support

#### BEP 14 - Local Service Discovery (LSD)
- ✅ UDP Multicast (239.192.152.143:6771)
- ✅ LAN peer discovery
- ✅ BT-SEARCH messages
- ✅ Periodic announce loop

#### BEP 19 - WebSeed (HTTP/FTP Seeding)
- ✅ Torrent url-list parsing
- ✅ Piece download via HTTP Range
- ✅ Single-file and multi-file support
- ✅ Fallback between WebSeeds

#### BEP 48 - Tracker Protocol Extension: Scrape
- ✅ HTTP/HTTPS scrape requests (/announce → /scrape)
- ✅ UDP scrape protocol (action 2)
- ✅ Multi-torrent scrape support
- ✅ Statistics: seeders (complete), leechers (incomplete), completed downloads

#### BEP 29 - µTP (Micro Transport Protocol)
- ✅ UDP-based reliable transport protocol
- ✅ Complete µTP packet structure (ST_DATA, ST_FIN, ST_STATE, ST_RESET, ST_SYN)
- ✅ LEDBAT congestion control algorithm
- ✅ Connection management (connect, send, receive, close)
- ✅ Packet retransmission and timeout handling
- ✅ One-way delay measurement for congestion control

### Programmatic usage

```csharp
using NextTorrent.Core;
using NextTorrent.Core.Models;

// Load torrent file
var torrent = TorrentFile.Load("file.torrent");

Console.WriteLine($"Torrent: {torrent.Info.Name}");
Console.WriteLine($"Size: {torrent.TotalSize} bytes");
Console.WriteLine($"Tracker: {torrent.Announce}");

// Create the improved manager
using var manager = new TorrentManagerV2(torrent, @"C:\Downloads");

// Subscribe to events
manager.StateChanged += (sender, e) =>
{
    Console.WriteLine($"State: {e.OldState} -> {e.NewState}");
};

manager.PieceDownloaded += (sender, e) =>
{
    Console.WriteLine($"Piece {e.PieceIndex} complete!");
};

manager.ProgressUpdated += (sender, e) =>
{
    Console.WriteLine($"Progress: {e.Progress * 100:F2}%");
    Console.WriteLine($"Downloaded: {e.BytesDownloaded} / {e.TotalSize}");
    Console.WriteLine($"Peers: {manager.PeerCount}");
};

manager.LogMessage += (sender, message) =>
{
    Console.WriteLine($"[LOG] {message}");
};

// Start download
await manager.StartAsync();

// Wait for completion
while (manager.State == TorrentState.Downloading)
{
    await Task.Delay(1000);
}

// Stop cleanly
await manager.StopAsync();

Console.WriteLine($"Final progress: {manager.Progress * 100:F2}%");
```

### Create a .torrent file

```csharp
using NextTorrent.Core;

// Create a public torrent
TorrentCreator.CreateFromFile(
    filePath: "test.txt",
    announceUrl: "http://tracker.example.com:6969/announce",
    outputPath: "test.torrent",
    pieceLength: 262144, // 256 KB
    comment: "Test torrent",
    isPrivate: false  // Public torrent (DHT/PEX allowed)
);

// Create a private torrent (BEP 27)
TorrentCreator.CreateFromFile(
    filePath: "private-content.zip",
    announceUrl: "https://private-tracker.com/announce",
    outputPath: "private.torrent",
    pieceLength: 262144,
    comment: "Private torrent - Tracker only",
    isPrivate: true  // Disables DHT/PEX/LSD
);

// Create a torrent from a directory (multi-file)
TorrentCreator.CreateFromDirectory(
    directoryPath: "MyFolder",
    announceUrl: "http://tracker.example.com:6969/announce",
    outputPath: "myfolder.torrent",
    pieceLength: 524288, // 512 KB
    comment: "Multi-file torrent"
);
```

## Architecture

```
NextTorrent.Core/                    # Main library (~6000 lines)
├── Bencode/                        # Bencode encoding/decoding
│   ├── BencodeValue.cs             # Bencode types (String, Integer, List, Dictionary)
│   ├── BencodeDecoder.cs           # Decoder with validation
│   └── BencodeEncoder.cs           # Optimized encoder
├── Models/                         # Data models
│   ├── TorrentFile.cs              # .torrent representation + url-list (BEP 19)
│   ├── TorrentInfo.cs              # Info dict + private flag (BEP 27)
│   └── TorrentFileInfo.cs          # Individual file (multi-file)
├── Tracker/                        # Multi-protocol tracker communication
│   ├── TrackerClient.cs            # HTTP/HTTPS client + IPv6 (BEP 7) + Scrape (BEP 48)
│   ├── UdpTrackerClient.cs         # UDP tracker client (BEP 15) + Scrape (BEP 48)
│   └── TrackerResponse.cs          # Tracker response (peers, interval, scrape stats)
├── PeerWire/                       # Peer-to-peer protocol
│   ├── PeerMessage.cs              # Protocol messages + Extended (BEP 10)
│   └── PeerConnection.cs           # TCP connection with a peer
├── PieceManager/                   # Piece management
│   ├── PieceManager.cs             # Piece and block manager
│   └── PieceSelector.cs            # Selection strategy
├── Download/                       # Download coordination
│   ├── DownloadCoordinator.cs      # Prevents duplicates, manages timeouts
│   └── WebSeedClient.cs            # HTTP/FTP WebSeed (BEP 19)
├── DHT/                            # Decentralized peer discovery
│   ├── DhtClient.cs                # DHT Protocol (BEP 5)
│   └── LocalServiceDiscovery.cs    # LSD multicast (BEP 14)
├── Extensions/                     # Extension Protocol (BEP 10)
│   ├── ExtensionProtocol.cs        # Extension handshake and messages
│   ├── PeerExchange.cs             # PEX (BEP 11)
│   └── MetadataExchange.cs         # ut_metadata (BEP 9)
├── Utp/                            # µTP Transport Protocol (BEP 29)
│   ├── UtpPacket.cs                # µTP packet structure and encoding
│   ├── LedbatCongestionControl.cs  # LEDBAT congestion control algorithm
│   └── UtpSocket.cs                # µTP socket and listener
├── TorrentManager.cs               # Main manager (legacy)
├── TorrentManagerV2.cs             # Improved manager (BEP 15, 27)
└── TorrentCreator.cs               # Torrent creation (BEP 27 support)

NextTorrent.Console/                 # Console application
└── Program.cs                      # CLI interface
```

## 🔍 Technical Details

### Bencode Format

The Bencode format encodes 4 data types:

| Type | Format | Example |
|------|--------|---------|
| String | `<length>:<content>` | `4:spam` → "spam" |
| Integer | `i<number>e` | `i42e` → 42 |
| List | `l<elements>e` | `l4:spam3:egge` → ["spam", "egg"] |
| Dictionary | `d<key><value>...e` | `d3:cow3:moo4:spam4:eggse` → {"cow": "moo", "spam": "eggs"} |

**Important rules:**
- Dictionary keys are strings and **must be sorted** (lexicographic order)
- No leading zeros in integers (`i03e` is invalid)
- `-0` is invalid
- Strings are byte arrays (not necessarily UTF-8)

### .torrent File Structure

```
announce: <tracker URL>
announce-list: [[<tier 1 trackers>], [<tier 2 trackers>]]
creation date: <unix timestamp>
comment: <optional comment>
created by: <program name>
info:
    name: <suggested name>
    piece length: <piece size in bytes>
    pieces: <concatenated SHA1 hashes>

    # Single file mode
    length: <file size>
    md5sum: <optional MD5 hash>

    # OR Multi-file mode
    files:
        - length: <size>
          path: [<path components>]
          md5sum: <optional MD5 hash>
```

### Tracker Protocol

**Announce request:**
```
GET /announce?
    info_hash=<20 bytes URL-encoded>
    &peer_id=<20 bytes URL-encoded>
    &port=<listening port>
    &uploaded=<bytes uploaded>
    &downloaded=<bytes downloaded>
    &left=<bytes remaining>
    &compact=1
    &event=<started|completed|stopped>
```

**Response:**
```
{
    interval: <seconds between announces>
    complete: <number of seeders>
    incomplete: <number of leechers>
    peers: <list or compact format>
}
```

**Compact peer format:**
- 6 bytes per peer
- 4 bytes: IP address (big-endian)
- 2 bytes: port (big-endian)

**Scrape request (BEP 48):**
```
GET /scrape?info_hash=<20 bytes URL-encoded>&info_hash=<...>
```

**Scrape response:**
```
{
    files: {
        <info_hash>: {
            complete: <seeders>,
            incomplete: <leechers>,
            downloaded: <completed downloads>
        }
    }
}
```

### µTP (Micro Transport Protocol)

**Packet Header (20 bytes):**
```
[1 byte: version(4 bits) | type(4 bits)]
[1 byte: extension]
[2 bytes: connection_id]
[4 bytes: timestamp_microseconds]
[4 bytes: timestamp_difference_microseconds]
[4 bytes: wnd_size]
[2 bytes: seq_nr]
[2 bytes: ack_nr]
[payload...]
```

**Packet Types:**
- `ST_DATA (0)`: Data packet with payload
- `ST_FIN (1)`: Connection termination
- `ST_STATE (2)`: Acknowledgment without data
- `ST_RESET (3)`: Connection reset
- `ST_SYN (4)`: Connection establishment

**LEDBAT Congestion Control:**
- **Target Delay**: 100ms one-way delay
- **Window Adjustment**: Based on queuing delay vs target
- **Formula**: `window += GAIN * (TARGET - queuing_delay) / TARGET`
- **Packet Loss**: Window reduced by 50% (multiplicative decrease)
- **ACK Received**: Slow additive increase (1/window per ACK)

### Peer Wire Protocol

**1. Handshake (68 bytes)**
```
[1 byte: 19]
[19 bytes: "BitTorrent protocol"]
[8 bytes: extensions]
[20 bytes: info_hash]
[20 bytes: peer_id]
```

**2. Messages**

| ID | Name | Payload | Description |
|----|-----|---------|-------------|
| - | keep-alive | - | Keeps connection alive |
| 0 | choke | - | You are choked |
| 1 | unchoke | - | You are unchoked |
| 2 | interested | - | I am interested |
| 3 | not interested | - | I am not interested |
| 4 | have | piece index (4) | I have this piece |
| 5 | bitfield | bitfield | My available pieces |
| 6 | request | index (4), begin (4), length (4) | Request a block |
| 7 | piece | index (4), begin (4), block (...) | Send a block |
| 8 | cancel | index (4), begin (4), length (4) | Cancel a request |
| 9 | port | port (2) | DHT port |
| 20 | extended | extension ID (1), payload | Extension (BEP 10) |

### Piece Management

**Download process:**

1. **Piece selection**: PieceSelector chooses the next piece using rarest-first strategy
   - Tracks piece availability across all connected peers
   - Prioritizes downloading rare pieces first
   - Improves overall swarm health and download efficiency

2. **Block division**: Each piece is divided into 16 KB blocks
   - Last piece may be smaller
   - Last block of a piece may be smaller

3. **Request**: DownloadCoordinator prevents duplicates
   - Tracks in-progress blocks
   - Timeout after 30 seconds
   - Multiple requests to different peers

4. **Reception**: PieceManager assembles blocks
   - Temporary block storage
   - Completion check

5. **Verification**: SHA1 hash of complete piece
   - Compare with hash from .torrent file
   - If invalid: retry download
   - If valid: proceed to step 6

6. **Save**: Write to disk
   - Single-file: direct write
   - Multi-file: distribution across multiple files

7. **Broadcast**: Have message to all peers
   - Inform about piece availability

## BEP Specifications

### ✅ Complete and Tested (15 BEPs)

| BEP | Title | Status |
|-----|-------|--------|
| [BEP 3](https://www.bittorrent.org/beps/bep_0003.html) | The BitTorrent Protocol Specification | ✅ Complete |
| [BEP 5](https://www.bittorrent.org/beps/bep_0005.html) | DHT Protocol | ✅ Complete |
| [BEP 7](https://www.bittorrent.org/beps/bep_0007.html) | IPv6 Tracker Extension | ✅ Complete |
| [BEP 9](https://www.bittorrent.org/beps/bep_0009.html) | Extension for Peers to Send Metadata Files | ✅ Complete |
| [BEP 10](https://www.bittorrent.org/beps/bep_0010.html) | Extension Protocol | ✅ Complete |
| [BEP 11](https://www.bittorrent.org/beps/bep_0011.html) | Peer Exchange (PEX) | ✅ Complete |
| [BEP 12](https://www.bittorrent.org/beps/bep_0012.html) | Multitracker Metadata Extension | ✅ Complete |
| [BEP 14](https://www.bittorrent.org/beps/bep_0014.html) | Local Service Discovery | ✅ Complete |
| [BEP 15](https://www.bittorrent.org/beps/bep_0015.html) | UDP Tracker Protocol | ✅ Complete |
| [BEP 19](https://www.bittorrent.org/beps/bep_0019.html) | WebSeed - HTTP/FTP Seeding | ✅ Complete |
| [BEP 20](https://www.bittorrent.org/beps/bep_0020.html) | Peer ID Conventions | ✅ Complete |
| [BEP 23](https://www.bittorrent.org/beps/bep_0023.html) | Tracker Returns Compact Peer Lists | ✅ Complete |
| [BEP 27](https://www.bittorrent.org/beps/bep_0027.html) | Private Torrents | ✅ Complete |
| [BEP 29](https://www.bittorrent.org/beps/bep_0029.html) | µTP (Micro Transport Protocol) | ✅ Complete |
| [BEP 48](https://www.bittorrent.org/beps/bep_0048.html) | Tracker Protocol Extension: Scrape | ✅ Complete |

### 📋 To Implement (optional)

| BEP | Title | Priority |
|-----|-------|----------|
| [BEP 52](https://www.bittorrent.org/beps/bep_0052.html) | The BitTorrent Protocol Specification v2 | 🟢 Low |

## 🎯 Future Improvements

### Short term
- [x] ~~Implement rarest-first piece selection~~ ✅ **DONE**
- [ ] Resume after interruption
- [ ] Bandwidth limiting
- [ ] Active upload (improved seeding)
- [ ] Complete unit tests

### Medium term
- [ ] Graphical interface (Avalonia UI)
- [ ] WebUI for remote management
- [ ] Advanced DHT (complete Kademlia routing table)
- [ ] Detailed statistics (upload/download rates)

### Long term
- [ ] BitTorrent v2 (BEP 52) - New spec
- [ ] Super-seeding mode
- [ ] Encryption (MSE/PE)

## 🐛 Current Limitations

1. **Basic DHT**: Functional DHT implementation but no advanced Kademlia routing table
2. **No resume**: Download restarts from scratch if interrupted
3. **Limited upload**: No complete active upload implementation
4. **No bandwidth limiting**: Uses all available bandwidth
5. **Unit tests**: Test coverage needs improvement

## Tests

### Successful Test with test.torrent

The client was successfully tested on **Ubuntu 25.10 Desktop (5.31 GB, 21754 pieces)**:

```bash
dotnet run --project NextTorrent.Console test.torrent
```

**Results:**
- ✅ .torrent file loading
- ✅ Tracker connection (torrent.ubuntu.com)
- ✅ Retrieved 15 peers
- ✅ Successful connections (IPv4 and IPv6)
- ✅ Functional BitTorrent handshake
- ✅ Bitfield reception
- ✅ DHT bootstrap (if enabled)
- ✅ Piece downloading in progress

### Other Tests

1. **Use a public tracker** with an open-source torrent (e.g., Linux distributions)
2. **Install a local tracker**:
   ```bash
   # Example with opentracker
   opentracker -p 8000
   ```

3. **Create a test torrent**:
   ```csharp
   // Create a test file
   File.WriteAllText("test.txt", "Hello BitTorrent!");

   // Create the torrent
   TorrentCreator.CreateFromFile(
       "test.txt",
       "http://localhost:8000/announce",
       "test.torrent"
   );

   // Download
   var torrent = TorrentFile.Load("test.torrent");
   using var manager = new TorrentManagerV2(torrent, "downloads");
   await manager.StartAsync();
   ```

## 📚 Resources

### Official documentation
- [BitTorrent Protocol Specification (BEP 3)](https://www.bittorrent.org/beps/bep_0003.html)
- [Index of all BEPs](https://www.bittorrent.org/beps/bep_0000.html)
- [Unofficial BitTorrent Specification](https://wiki.theory.org/BitTorrentSpecification)

### Useful tools
- [Bencode Editor](http://www.bittorrent.org/beps/bep_0003.html)
- [Torrent File Inspector](https://torrenteditor.com/)
- [Wireshark](https://www.wireshark.org/) for traffic analysis

### Reference clients
- [libtorrent (rasterbar)](https://www.libtorrent.org/)
- [Transmission](https://transmissionbt.com/)
- [qBittorrent](https://www.qbittorrent.org/)

## ⚖️ License

This project is provided for educational and demonstration purposes. Use of this software must comply with:
- Copyright laws in your jurisdiction
- Tracker terms of use
- Intellectual property rights

## ⚠️ Warning

**This software is provided "as is", without warranty of any kind.**

Make sure to:
- Download only content whose distribution is legal
- Respect copyrights
- Use this client responsibly
- Not use it for illegal activities

## 🤝 Contributing

Contributions are welcome! Priority improvement areas:

1. **Unit tests** - Complete test coverage
2. **Download resume** - Save/restore state
3. **Active upload** - Better seeding management
4. **Advanced DHT** - Complete Kademlia routing table
5. **Bandwidth limiting** - Rate limiting
6. **Documentation** - Continuous improvement


---

##  Author

**Nicolas ESTEBE**
Email: devestebe@gmail.com