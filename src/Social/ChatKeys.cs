using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed class ChatKeys : IChatKeys, IDisposable
    {
        private readonly TimeSpan _cacheTime = TimeSpan.FromMinutes(2);
        private readonly IOnlineClient _client;
        private readonly IAccountManager _accounts;
        private readonly ITokenStore _tokens;
        private readonly IUuidHelper _uuidHelper;
        private readonly IAppLog _appLog;
        private readonly IChatCrypto _crypto;
        private readonly SemaphoreSlim _uploadLock = new(1, 1);
        private readonly Lock _lock = new();
        private readonly SemaphoreSlim _ownLock = new(1, 1);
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

        public string Me => _uuidHelper.RequireUuid(_accounts.Active?.Uuid ?? throw new AxoException("service.notSignedIn"));

        public async Task<ChatDeviceKeys> Own()
        {
            var uuid = Me;
            await _ownLock.WaitAsync();
            try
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
                        keys = await _crypto.ImportKeys(agreement, signing);
                    }
                    catch (Exception exception) when (exception is CryptographicException or FormatException)
                    {
                        _appLog.Warn("Chat-Schlüssel nicht lesbar, es werden neue erzeugt", exception);
                    }
                }
                if (keys == null)
                {
                    keys = await _crypto.CreateKeys();
                    var (newAgreement, newSigning) = await _crypto.ExportKeys(keys);
                    _tokens.Set(storeKey, new JsonObject { ["agreement"] = newAgreement, ["signing"] = newSigning });
                }
                _own[uuid] = keys;
                return keys;
            }
            finally
            {
                _ownLock.Release();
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

                var own = await Own();
                var certificate = await _client.Certificate(cancellationToken);
                using var player = RSA.Create();
                player.ImportPkcs8PrivateKey(certificate.PrivateKey, out _);
                var agreement = Convert.ToBase64String(own.AgreementSpki);
                var signing = Convert.ToBase64String(own.SigningSpki);
                var signature = player.SignData(Encoding.UTF8.GetBytes(await _crypto.BindingMessage(certificate.Uuid, agreement, signing)),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                CryptographicOperations.ZeroMemory(certificate.PrivateKey);
                await _client.Send(HttpMethod.Put, "/keys", new
                {
                    agreement,
                    signing,
                    certificate = new { key = certificate.PublicKey, signature = certificate.PublicKeySignature, expiresAt = certificate.ExpiresAt },
                    signature = Convert.ToBase64String(signature)
                }, cancellationToken);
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
            return await remember(uuid, response?.Keys ?? []);
        }

        private async Task<IReadOnlyList<DeviceKey>> remember(string uuid, List<DeviceKey> keys)
        {
            var verified = await keys.ToAsyncEnumerable().Where(async (DeviceKey key, CancellationToken _) => await isAuthentic(uuid, key)).ToListAsync();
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

        private async Task<bool> isAuthentic(string uuid, DeviceKey key)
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

            var result = await _crypto.IsAuthentic(uuid, key);
            lock (_lock)
            {
                _verified[cacheKey] = result;
            }
            return result;
        }

        public void Dispose()
        {
            _ownLock.Wait();
            try
            {
                foreach (var keys in _own.Values)
                {
                    keys.Dispose();
                }
                _own.Clear();
            }
            finally
            {
                _ownLock.Release();
            }
            _ownLock.Dispose();
            _uploadLock.Dispose();
        }
    }
}
