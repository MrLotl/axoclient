using System.Buffers.Binary;
using System.Text.Json;
using AxoClient.Remote.Security;

namespace AxoClient.Remote
{
    // Ein verbundenes AxoClient aus Sicht des Server-Programms.
    public sealed class HostPeer : IDisposable
    {
        private readonly RelaySocket _relay;
        private readonly uint _conn;
        private readonly SecureSession _session;
        private readonly SemaphoreSlim _lock = new(1, 1);

        internal HostPeer(RelaySocket relay, uint conn, string keyId, SecureSession session)
        {
            _relay = relay;
            _conn = conn;
            KeyId = keyId;
            _session = session;
        }

        public string KeyId { get; }

        internal bool Ready { get; set; }

        internal string? Open(ReadOnlySpan<byte> part) => _session.Open(part);

        public async Task Send(string text)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var part in _session.Seal(text))
                {
                    await _relay.Send(Frame(_conn, part));
                }
            }
            catch (Exception exception) when (RelaySocket.IsConnectionError(exception))
            {
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task Close()
        {
            try
            {
                await _relay.Send(JsonSerializer.Serialize(new { type = "close", conn = _conn }));
            }
            catch (Exception exception) when (RelaySocket.IsConnectionError(exception))
            {
            }
        }

        internal static byte[] Frame(uint conn, byte[] data)
        {
            var frame = new byte[data.Length + 4];
            BinaryPrimitives.WriteUInt32BigEndian(frame, conn);
            data.CopyTo(frame, 4);
            return frame;
        }

        public void Dispose() => _session.Dispose();
    }
}
