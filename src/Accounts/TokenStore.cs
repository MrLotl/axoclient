using System.IO.Abstractions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AxoClient.Accounts.Contract;
using AxoClient.Common;

namespace AxoClient.Accounts
{
    public sealed class TokenStore : ITokenStore
    {
        private readonly IFileSystem _fs;
        private readonly string _path;
        private readonly IAppLog _appLog;
        private readonly byte[] _entropy = "AxoClient.TokenStore.v1"u8.ToArray();

        private readonly Lock _lock = new();
        private JsonObject? _data;

        public TokenStore(IFileSystem fileSystem, string path, IAppLog appLog)
        {
            _fs = fileSystem;
            _path = path;
            _appLog = appLog;
            Protect = data => ProtectedData.Protect(data, _entropy, DataProtectionScope.CurrentUser);
            Unprotect = data => ProtectedData.Unprotect(data, _entropy, DataProtectionScope.CurrentUser);
        }

        internal Func<byte[], byte[]> Protect { get; set; }

        internal Func<byte[], byte[]> Unprotect { get; set; }

        public JsonNode? Get(string key)
        {
            lock (_lock)
            {
                return load()[key]?.DeepClone();
            }
        }

        public Task<string?> GetString(string key) => Task.FromResult(Get(key)?.GetValue<string>());

        public void Set(string key, JsonNode? value)
        {
            lock (_lock)
            {
                var data = load();
                data[key] = value?.DeepClone();
                save(data);
            }
        }

        public Task Remove(string key)
        {
            lock (_lock)
            {
                var data = load();
                if (data.Remove(key))
                {
                    save(data);
                }
            }

            return Task.CompletedTask;
        }

        public Task RemoveWhere(Func<string, bool> predicate)
        {
            lock (_lock)
            {
                var data = load();
                foreach (var key in data.Select(pair => pair.Key).Where(predicate).ToList())
                {
                    data.Remove(key);
                }

                save(data);
            }

            return Task.CompletedTask;
        }

        private JsonObject load()
        {
            if (_data != null)
            {
                return _data;
            }

            try
            {
                if (_fs.File.Exists(_path))
                {
                    var plain = Unprotect(_fs.File.ReadAllBytes(_path));
                    _data = JsonNode.Parse(Encoding.UTF8.GetString(plain)) as JsonObject;
                }
            }
            catch (Exception exception) when (exception is CryptographicException or System.Text.Json.JsonException or IOException)
            {
                _appLog.Warn("Gespeicherte Anmeldungen konnten nicht gelesen werden", exception);
            }
            return _data ??= new JsonObject();
        }

        private void save(JsonObject data)
        {
            var directory = _fs.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                _fs.Directory.CreateDirectory(directory);
            }

            var temporary = _path + ".tmp";
            _fs.File.WriteAllBytes(temporary, Protect(Encoding.UTF8.GetBytes(data.ToJsonString())));
            _fs.File.Move(temporary, _path, overwrite: true);
        }
    }
}
