using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Chat-Schlüssel. Die eigenen entstehen beim ersten Gebrauch je Konto und liegen per DPAPI im Token-Speicher. Beim
    /// Dienst hinterlegt werden nur die öffentlichen, unterschrieben mit dem Spieler-Zertifikat von Mojang.
    /// Schlüssel anderer prüft der Launcher selbst gegen Mojangs Schlüssel, bevor er für sie verschlüsselt oder ihren
    /// Unterschriften glaubt. So kann der Dienst nicht mitlesen, auch wenn er es wollte.
    /// </summary>
    public sealed class ChatKeys : IChatKeys, IDisposable
    {
        private static readonly TimeSpan _cacheTime = TimeSpan.FromMinutes(2);
        private readonly IOnlineClient _client;
        private readonly IAccountManager _accounts;
        private readonly ITokenStore _tokens;
        private readonly IUuidHelper _uuidHelper;
        private readonly IAppLog _appLog;
        private readonly IChatCrypto _crypto;
        private readonly SemaphoreSlim _uploadLock = new(1, 1);
        private readonly Lock _lock = new();
        private readonly Dictionary<string, ChatDeviceKeys> _own = [];
        private readonly Dictionary<string, (DateTime Fetched, IReadOnlyList<DeviceKey> Keys)> _cache = [];
        private readonly Dictionary<string, bool> _verified = [];
        private string? _uploadedFor;

        public ChatKeys(IOnlineClient client, IAccountManager accounts, ITokenStore tokens, IUuidHelper uuidHelper, IChatCrypto crypto, IAppLog appLog)
        {
            _crypto = crypto;
            _client = client;
            _accounts = accounts;
            _tokens = tokens;
            _uuidHelper = uuidHelper;
            _appLog = appLog;
        }

        /// <summary>Kompakte UUID des aktiven Kontos.</summary>
        public string Me => _uuidHelper.RequireUuid(_accounts.Active?.Uuid ?? throw new AxoException("service.notSignedIn"));

        /// <summary>Eigene Schlüssel des aktiven Kontos; beim ersten Aufruf erzeugt und gespeichert.</summary>
        public ChatDeviceKeys Own
        {
            get
            {
                var uuid = Me;
                lock (_lock)
                {
                    if (_own.TryGetValue(uuid, out var existing))
                    {
                        return existing;
                    }

                    var storeKey = "chatkeys:" + uuid;
                    ChatDeviceKeys? keys = null;
                    if (_tokens.Get(storeKey) is JsonObject stored
                        && stored["agreement"]?.GetValue<string>() is { } agreement && stored["signing"]?.GetValue<string>() is { } signing)
                    {
                        try
                        {
                            keys = _crypto.ImportKeys(agreement, signing);
                        }
                        catch (Exception exception) when (exception is CryptographicException or FormatException)
                        {
                            _appLog.Warn("Chat-Schlüssel nicht lesbar, es werden neue erzeugt", exception);
                        }
                    }
                    if (keys == null)
                    {
                        // Neue Schlüssel: Nachrichten, die für die alten verschlüsselt waren, sind auf diesem Gerät nicht mehr lesbar
                        keys = _crypto.CreateKeys();
                        var (newAgreement, newSigning) = _crypto.ExportKeys(keys);
                        _tokens.Set(storeKey, new JsonObject { ["agreement"] = newAgreement, ["signing"] = newSigning });
                    }
                    _own[uuid] = keys;
                    return keys;
                }
            }
        }

        public async Task EnsureUploaded(CancellationToken cancellationToken)
        {
            var token = await _client.Token(cancellationToken);
            var marker = Me + ":" + token;
            if (_uploadedFor == marker)
            {
                return;
            }

            await _uploadLock.WaitAsync(cancellationToken);
            try
            {
                if (_uploadedFor == marker)
                {
                    return;
                }

                var own = Own;
                var certificate = await _client.Certificate(cancellationToken);
                using var player = RSA.Create();
                player.ImportPkcs8PrivateKey(certificate.PrivateKey, out _);
                var agreement = Convert.ToBase64String(own.AgreementSpki);
                var signing = Convert.ToBase64String(own.SigningSpki);
                var signature = player.SignData(Encoding.UTF8.GetBytes(_crypto.BindingMessage(certificate.Uuid, agreement, signing)),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                CryptographicOperations.ZeroMemory(certificate.PrivateKey);
                await _client.Send(HttpMethod.Put, "/keys", new
                {
                    agreement,
                    signing,
                    certificate = new { key = certificate.PublicKey, signature = certificate.PublicKeySignature, expiresAt = certificate.ExpiresAt },
                    signature = Convert.ToBase64String(signature)
                }, cancellationToken);
                // Ein 401 beim Hochladen hat das Token erneuert; das zählt dann beim nächsten Mal
                _uploadedFor = Me + ":" + await _client.Token(cancellationToken);
                lock (_lock)
                {
                    _cache.Remove(Me);
                }
            }
            finally
            {
                _uploadLock.Release();
            }
        }

        public async Task<IReadOnlyList<DeviceKey>> KeysOf(string uuid, bool refresh, CancellationToken cancellationToken)
        {
            uuid = _uuidHelper.RequireUuid(uuid);
            lock (_lock)
            {
                if (!refresh && _cache.TryGetValue(uuid, out var cached) && DateTime.UtcNow - cached.Fetched < _cacheTime)
                {
                    return cached.Keys;
                }
            }

            var response = await _client.Send<DeviceKeysResponse>(HttpMethod.Get, "/keys/" + uuid, cancellationToken: cancellationToken);
            return remember(uuid, response?.Keys ?? []);
        }

        public async Task<IReadOnlyDictionary<string, IReadOnlyList<DeviceKey>>> PartyKeys(CancellationToken cancellationToken)
        {
            var response = await _client.Send<PartyKeysResponse>(HttpMethod.Get, "/party/keys", cancellationToken: cancellationToken)
                           ?? throw new AxoException("service.error");
            return response.Members.ToDictionary(entry => entry.Key, entry => remember(entry.Key, entry.Value));
        }

        private IReadOnlyList<DeviceKey> remember(string uuid, List<DeviceKey> keys)
        {
            var verified = keys.Where(key => isAuthentic(uuid, key)).ToList();
            if (verified.Count < keys.Count)
            {
                _appLog.Warn($"Chat: {keys.Count - verified.Count} Schlüssel von {uuid} ließen sich nicht prüfen und werden nicht verwendet");
            }

            lock (_lock)
            {
                _cache[uuid] = (DateTime.UtcNow, verified);
            }
            return verified;
        }

        private bool isAuthentic(string uuid, DeviceKey key)
        {
            var cacheKey = string.Join(":", uuid, key.Kid, key.Agreement, key.Signing, key.Signature, key.Certificate.Key, key.Certificate.Signature,
                key.Certificate.ExpiresAt);
            lock (_lock)
            {
                if (_verified.TryGetValue(cacheKey, out var known))
                {
                    return known;
                }
            }

            var result = _crypto.IsAuthentic(uuid, key);
            lock (_lock)
            {
                _verified[cacheKey] = result;
            }
            return result;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                foreach (var keys in _own.Values)
                {
                    keys.Dispose();
                }
                _own.Clear();
            }
            _uploadLock.Dispose();
        }
    }
}
