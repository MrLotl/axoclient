using System.Collections.Concurrent;
using System.Drawing;
using AxoClient.Common;
using AxoClient.Skins.Contract;

namespace AxoClient.App.Tray
{
    public sealed class PlayerHeads
    {
        private readonly ISkinManager _skins;
        private readonly IAppLog _appLog;
        private readonly ConcurrentDictionary<string, Bitmap> _heads = new();

        public PlayerHeads(ISkinManager skins, IAppLog appLog)
        {
            _skins = skins;
            _appLog = appLog;
        }

        public async Task<Bitmap?> Cached(string uuid) => _heads.GetValueOrDefault(await compact(uuid));

        public async Task<Bitmap?> Load(string uuid, CancellationToken cancellationToken)
        {
            var key = await compact(uuid);
            if (_heads.TryGetValue(key, out var known))
            {
                return known;
            }

            try
            {
                if (await _skins.PlayerSkin(key, cancellationToken) is not { } png)
                {
                    return null;
                }

                using var stream = new MemoryStream(png);
                using var skin = new Bitmap(stream);
                if (skin.Width < 64 || skin.Height < 32)
                {
                    return null;
                }

                var head = await crop(skin);
                return _heads.GetOrAdd(key, head);
            }
            catch (Exception exception) when (exception is AxoException or HttpRequestException or IOException or ArgumentException or OperationCanceledException)
            {
                await _appLog.Info($"Kopf für das Menü nicht geladen: {exception.Message}");
                return null;
            }
        }

        private Task<Bitmap> crop(Bitmap skin)
        {
            var unit = skin.Width / 64;
            var head = new Bitmap(8 * unit, 8 * unit);
            using var graphics = Graphics.FromImage(head);
            graphics.DrawImage(skin, new Rectangle(0, 0, head.Width, head.Height), new Rectangle(8 * unit, 8 * unit, 8 * unit, 8 * unit), GraphicsUnit.Pixel);
            graphics.DrawImage(skin, new Rectangle(0, 0, head.Width, head.Height), new Rectangle(40 * unit, 8 * unit, 8 * unit, 8 * unit), GraphicsUnit.Pixel);
            return Task.FromResult(head);
        }

        private Task<string> compact(string uuid) => Task.FromResult(uuid.Replace("-", "").ToLowerInvariant());
    }
}
