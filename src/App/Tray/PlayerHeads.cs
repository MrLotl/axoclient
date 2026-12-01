using System.Collections.Concurrent;
using System.Drawing;
using AxoClient.Common;
using AxoClient.Skins.Contract;

namespace AxoClient.App.Tray
{
    /// <summary>Köpfe von Spielern aus ihren Skins (8 × 8 Bildpunkte), im Speicher zwischengespeichert.</summary>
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

        public Bitmap? Cached(string uuid) => _heads.GetValueOrDefault(compact(uuid));

        public async Task<Bitmap?> Load(string uuid, CancellationToken cancellationToken)
        {
            var key = compact(uuid);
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

                var head = crop(skin);
                return _heads.GetOrAdd(key, head);
            }
            catch (Exception exception) when (exception is AxoException or HttpRequestException or IOException or ArgumentException or OperationCanceledException)
            {
                _appLog.Info($"Kopf für das Menü nicht geladen: {exception.Message}");
                return null;
            }
        }

        /// <summary>Gesicht und darüber die Hut-Ebene, auch bei hochauflösenden Skins.</summary>
        private Bitmap crop(Bitmap skin)
        {
            var unit = skin.Width / 64;
            var head = new Bitmap(8 * unit, 8 * unit);
            using var graphics = Graphics.FromImage(head);
            graphics.DrawImage(skin, new Rectangle(0, 0, head.Width, head.Height), new Rectangle(8 * unit, 8 * unit, 8 * unit, 8 * unit), GraphicsUnit.Pixel);
            graphics.DrawImage(skin, new Rectangle(0, 0, head.Width, head.Height), new Rectangle(40 * unit, 8 * unit, 8 * unit, 8 * unit), GraphicsUnit.Pixel);
            return head;
        }

        private string compact(string uuid) => uuid.Replace("-", "").ToLowerInvariant();
    }
}
