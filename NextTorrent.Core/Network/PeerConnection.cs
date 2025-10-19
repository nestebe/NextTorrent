using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextTorrent.Core.Network.Messages;

namespace NextTorrent.Core.Network
{
    /// <summary>
    /// Manages a TCP connection to a BitTorrent peer
    /// </summary>
    public class PeerConnection : IDisposable
    {
        private const int HandshakeLength = 68;
        private const int BlockSize = 16384; // 16 KB standard block size
        private const int MaxPipelineRequests = 10;

        private readonly Peer _peer;
        private TcpClient? _client;
        private NetworkStream? _stream;
        private CancellationTokenSource? _cts;

        public Peer Peer => _peer;
        public bool IsConnected => _client?.Connected ?? false;
        public bool IsChoked { get; private set; } = true;
        public bool AmInterested { get; private set; } = false;
        public byte[]? Bitfield { get; private set; }

        private long _downloadedBytes = 0;
        private long _uploadedBytes = 0;
        public long DownloadedBytes => _downloadedBytes;
        public long UploadedBytes => _uploadedBytes;

        public PeerConnection(Peer peer)
        {
            _peer = peer;
        }

        /// <summary>
        /// Connect to peer and perform handshake
        /// </summary>
        public async Task<bool> ConnectAsync(byte[] infoHash, byte[] peerId, int timeoutMs = 5000)
        {
            try
            {
                _client = new TcpClient();
                _cts = new CancellationTokenSource(timeoutMs);

                await _client.ConnectAsync(_peer.EndPoint.Address, _peer.EndPoint.Port, _cts.Token);
                _stream = _client.GetStream();

                // Send handshake
                await SendHandshakeAsync(infoHash, peerId);

                // Receive handshake
                var success = await ReceiveHandshakeAsync(infoHash);
                if (!success)
                {
                    Dispose();
                    return false;
                }

                return true;
            }
            catch (Exception)
            {
                Dispose();
                return false;
            }
        }

        private async Task SendHandshakeAsync(byte[] infoHash, byte[] peerId)
        {
            var handshake = new byte[HandshakeLength];
            handshake[0] = 19; // Protocol name length

            var protocol = Encoding.ASCII.GetBytes("BitTorrent protocol");
            Array.Copy(protocol, 0, handshake, 1, 19);

            // 8 reserved bytes (offset 20-27) are zero

            // Info hash (offset 28-47)
            Array.Copy(infoHash, 0, handshake, 28, 20);

            // Peer ID (offset 48-67)
            Array.Copy(peerId, 0, handshake, 48, 20);

            await _stream!.WriteAsync(handshake);
            _uploadedBytes += handshake.Length;
        }

        private async Task<bool> ReceiveHandshakeAsync(byte[] expectedInfoHash)
        {
            var handshake = new byte[HandshakeLength];
            var bytesRead = await ReadExactlyAsync(handshake, HandshakeLength);

            if (bytesRead != HandshakeLength)
                return false;

            _downloadedBytes += bytesRead;

            // Verify protocol
            if (handshake[0] != 19)
                return false;

            var protocol = Encoding.ASCII.GetString(handshake, 1, 19);
            if (protocol != "BitTorrent protocol")
                return false;

            // Verify info hash
            var receivedInfoHash = handshake.AsSpan(28, 20);
            if (!receivedInfoHash.SequenceEqual(expectedInfoHash))
                return false;

            // Store peer ID
            _peer.PeerId = handshake[48..68];

            return true;
        }

        /// <summary>
        /// Read messages from peer in a loop
        /// </summary>
        public async Task StartReceivingAsync(Action<PeerMessage> messageHandler, CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested && IsConnected)
                {
                    var message = await ReceiveMessageAsync(cancellationToken);
                    if (message == null)
                        break;

                    // Handle state-changing messages
                    HandleInternalMessage(message);

                    // Notify handler
                    messageHandler?.Invoke(message);
                }
            }
            catch (Exception)
            {
                // Connection closed or error
            }
        }

        private void HandleInternalMessage(PeerMessage message)
        {
            switch (message)
            {
                case ChokeMessage:
                    IsChoked = true;
                    break;
                case UnchokeMessage:
                    IsChoked = false;
                    break;
                case BitfieldMessage bitfield:
                    Bitfield = bitfield.Bitfield;
                    break;
                case HaveMessage have:
                    // Update bitfield
                    if (Bitfield != null)
                    {
                        var byteIndex = have.PieceIndex / 8;
                        var bitIndex = 7 - (have.PieceIndex % 8);
                        if (byteIndex < Bitfield.Length)
                        {
                            Bitfield[byteIndex] |= (byte)(1 << bitIndex);
                        }
                    }
                    break;
            }
        }

        /// <summary>
        /// Send a message to the peer
        /// </summary>
        public async Task SendMessageAsync(PeerMessage message)
        {
            if (!IsConnected || _stream == null)
                throw new InvalidOperationException("Not connected to peer");

            var data = message.Encode();
            await _stream.WriteAsync(data);
            _uploadedBytes += data.Length;
        }

        /// <summary>
        /// Receive a single message from the peer
        /// </summary>
        public async Task<PeerMessage?> ReceiveMessageAsync(CancellationToken cancellationToken = default)
        {
            if (!IsConnected || _stream == null)
                return null;

            try
            {
                // Read message length (4 bytes, big-endian)
                var lengthBuffer = new byte[4];
                var bytesRead = await ReadExactlyAsync(lengthBuffer, 4, cancellationToken);
                if (bytesRead != 4)
                    return null;

                var length = (lengthBuffer[0] << 24) | (lengthBuffer[1] << 16) |
                            (lengthBuffer[2] << 8) | lengthBuffer[3];

                // Keep-alive message
                if (length == 0)
                    return new KeepAliveMessage();

                // Read message payload
                var payload = new byte[length];
                bytesRead = await ReadExactlyAsync(payload, length, cancellationToken);
                if (bytesRead != length)
                    return null;

                _downloadedBytes += 4 + length;

                return PeerMessage.Decode(payload);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>
        /// Send interested message
        /// </summary>
        public async Task SendInterestedAsync()
        {
            AmInterested = true;
            await SendMessageAsync(new InterestedMessage());
        }

        /// <summary>
        /// Request a block of data
        /// </summary>
        public async Task RequestBlockAsync(int pieceIndex, int offset, int length)
        {
            if (IsChoked)
                throw new InvalidOperationException("Peer is choking us");

            await SendMessageAsync(new RequestMessage
            {
                PieceIndex = pieceIndex,
                Offset = offset,
                Length = length
            });
        }

        /// <summary>
        /// Check if peer has a specific piece
        /// </summary>
        public bool HasPiece(int pieceIndex)
        {
            if (Bitfield == null)
                return false;

            var byteIndex = pieceIndex / 8;
            var bitIndex = 7 - (pieceIndex % 8);

            if (byteIndex >= Bitfield.Length)
                return false;

            return (Bitfield[byteIndex] & (1 << bitIndex)) != 0;
        }

        private async Task<int> ReadExactlyAsync(byte[] buffer, int count, CancellationToken cancellationToken = default)
        {
            if (_stream == null)
                return 0;

            int totalRead = 0;
            while (totalRead < count)
            {
                var read = await _stream.ReadAsync(buffer.AsMemory(totalRead, count - totalRead), cancellationToken);
                if (read == 0)
                    break; // Connection closed

                totalRead += read;
            }

            return totalRead;
        }

        public void Dispose()
        {
            _cts?.Cancel();
            _stream?.Dispose();
            _client?.Dispose();
            _cts?.Dispose();
        }
    }
}
