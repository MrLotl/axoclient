using System.Security.Cryptography;
using AxoClient.Common;
using AxoClient.Remote;
using AxoClient.Remote.Security;

namespace AxoClient.Agent
{
    public sealed class AgentDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public string HostId { get; set; } = "";
        public byte[] RoomKey { get; set; } = [];
        public List<PairedClient> Clients { get; set; } = [];
    }

    public sealed record PairedClient(string Id, string Name, byte[] Secret, DateTimeOffset Paired);

    // Welche AxoClients diesen Rechner steuern dürfen.
    public sealed class AgentState
    {
        private readonly JsonStore<AgentDocument> _store;
        private readonly string _file;
        private AgentDocument _document = new();

        public AgentState(AppPaths paths, IJsonStoreFactory stores)
        {
            _file = Path.Combine(paths.Root, "agent.json");
            _store = stores.Create<AgentDocument>(paths.Fs, _file);
        }

        public RoomKey Room => new(_document.RoomKey);

        public bool Paired => _document.Clients.Count > 0;

        public byte[]? SecretOf(string clientId) => _document.Clients.Find(client => client.Id == clientId)?.Secret;

        public async Task Load()
        {
            _document = await _store.Load();
            if (_document.RoomKey.Length == 0)
            {
                await change(document =>
                {
                    document.HostId = newId();
                    document.RoomKey = RoomKey.Create().Key;
                });
            }
        }

        public async Task<PairResult> Pair(string clientName)
        {
            var client = new PairedClient(newId(), clientName, RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow);
            await change(document => document.Clients = [.. document.Clients, client]);
            return new PairResult(_document.HostId, Environment.MachineName, Room.Room, client.Id, client.Secret);
        }

        public Task Unpair(string clientId) => change(document => document.Clients = document.Clients.Where(client => client.Id != clientId).ToList());

        private async Task change(Action<AgentDocument> change)
        {
            _document = await _store.Update(document =>
            {
                change(document);
                return Task.CompletedTask;
            });
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }

        private static string newId() => "h" + RandomNumberGenerator.GetHexString(12, lowercase: true);
    }
}
