using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Remote.Security;

namespace AxoClient.Remote
{
    // Die Seite von AxoClient: eine verschlüsselte Verbindung zu einem Server-Programm.
    public sealed class RemoteLink : IDisposable
    {
        private readonly RelaySocket _relay;
        private readonly SecureHandshake _handshake;
        private readonly byte[] _secret;
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
        private readonly SemaphoreSlim _lock = new(1, 1);
        private SecureSession? _session;
        private long _lastId;

        private RemoteLink(RelaySocket relay, string keyId, byte[] secret)
        {
            _relay = relay;
            _secret = secret;
            _handshake = new SecureHandshake(keyId);
        }

        public event Action<string, JsonElement>? EventReceived;

        // Unter dieser Adresse sieht der Dienst diesen PC im Internet.
        public string? PublicIp { get; private set; }

        public IReadOnlyList<string> Ice { get; private set; } = [];

        // Endet mit der Verbindung.
        public Task Closed { get; private set; } = Task.CompletedTask;

        public static async Task<RemoteLink> Connect(string baseUrl, string room, string? token, string keyId, byte[] secret, CancellationToken cancellationToken,
            string kind = "remote")
        {
            RelaySocket relay;
            try
            {
                relay = await RelaySocket.Connect(baseUrl, $"{kind}/{room}", host: false, token, cancellationToken);
            }
            catch (Exception exception) when (RelaySocket.IsConnectionError(exception) && !cancellationToken.IsCancellationRequested)
            {
                throw new AxoException("remote.serviceOffline", inner: exception);
            }

            var link = new RemoteLink(relay, keyId, secret);
            try
            {
                link.Closed = link.receive();
                await link._relay.Send(link._handshake.CreateHello());
                await link._ready.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
                return link;
            }
            catch (TimeoutException)
            {
                link.Dispose();
                throw new AxoException("remote.offline");
            }
            catch (Exception exception) when (RelaySocket.IsConnectionError(exception) && !cancellationToken.IsCancellationRequested)
            {
                link.Dispose();
                throw new AxoException("remote.offline");
            }
            catch
            {
                link.Dispose();
                throw;
            }
        }

        public async Task<JsonElement> Call(string type, object? data, CancellationToken cancellationToken = default)
        {
            var id = Interlocked.Increment(ref _lastId);
            var pending = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = pending;
            try
            {
                await send(JsonSerializer.Serialize(new { id, type, data }, JsonSerializerOptions.Web));
                if (Closed.IsCompleted)
                {
                    throw new AxoException("remote.lost");
                }

                return await pending.Task.WaitAsync(cancellationToken);
            }
            catch (Exception exception) when (RelaySocket.IsConnectionError(exception) && !cancellationToken.IsCancellationRequested)
            {
                throw new AxoException("remote.lost");
            }
            finally
            {
                _pending.TryRemove(id, out _);
            }
        }

        private async Task send(string text)
        {
            await _lock.WaitAsync();
            try
            {
                foreach (var part in _session!.Seal(text))
                {
                    await _relay.Send(part);
                }
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task receive()
        {
            var error = "remote.lost";
            try
            {
                await _relay.Receive(onData, onControl, CancellationToken.None);
                if (_session == null)
                {
                    error = _relay.CloseCode switch { RelaySocket.NoHost => "remote.offline", 4429 => "remote.busy", _ => "remote.refused" };
                }
            }
            catch (Exception exception) when (RelaySocket.IsConnectionError(exception) || exception is CryptographicException or JsonException or KeyNotFoundException)
            {
            }
            finally
            {
                _ready.TrySetException(new AxoException(error));
                _ = _ready.Task.Exception;
                foreach (var pending in _pending.Values)
                {
                    pending.TrySetException(new AxoException("remote.lost"));
                }
            }
        }

        private Task onControl(string text)
        {
            PublicIp = RelaySocket.IpOf(text) ?? PublicIp;
            Ice = RelaySocket.IceOf(text);
            return Task.CompletedTask;
        }

        private Task onData(byte[] data)
        {
            if (_session == null)
            {
                _session = _handshake.Finish(data, _secret);
                if (_session == null)
                {
                    _ready.TrySetException(new AxoException("remote.refused"));
                    throw new CryptographicException("Die andere Seite kennt das Geheimnis nicht");
                }

                _ready.TrySetResult();
                return Task.CompletedTask;
            }

            if (_session.Open(data) is not { } text)
            {
                return Task.CompletedTask;
            }

            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.GetProperty("kind").GetString() == "event")
            {
                EventReceived?.Invoke(root.GetProperty("type").GetString() ?? "", root.GetProperty("data").Clone());
            }
            else if (_pending.TryRemove(root.GetProperty("id").GetInt64(), out var pending))
            {
                if (root.GetProperty("ok").GetBoolean())
                {
                    pending.TrySetResult(root.GetProperty("data").Clone());
                }
                else
                {
                    pending.TrySetException(new AxoException(root.GetProperty("error").Deserialize<TextRef>(JsonSerializerOptions.Web) ?? new TextRef("errors.unexpected")));
                }
            }

            return Task.CompletedTask;
        }

        public async Task Close()
        {
            await _relay.Close();
            Dispose();
        }

        public void Dispose()
        {
            _relay.Dispose();
            _handshake.Dispose();
        }
    }
}
