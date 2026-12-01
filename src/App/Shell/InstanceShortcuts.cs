using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using AxoClient.Common;
using AxoClient.Instances.Contract;

namespace AxoClient.App.Shell
{
    /// <summary>Verknüpfung auf dem Desktop, die eine Instanz direkt startet, mit dem Bild der Instanz als Symbol.</summary>
    public sealed class InstanceShortcuts
    {
        private readonly ShortcutFactory _shortcuts;
        private readonly IInstanceManager _instances;
        private readonly AppPaths _paths;
        private readonly IAppLog _appLog;

        public InstanceShortcuts(ShortcutFactory shortcuts, IInstanceManager instances, AppPaths paths, IAppLog appLog)
        {
            _shortcuts = shortcuts;
            _instances = instances;
            _paths = paths;
            _appLog = appLog;
        }

        public async Task CreateOnDesktop(string instanceId, CancellationToken cancellationToken)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            if (Environment.ProcessPath is not { } exePath)
            {
                throw new AxoException("errors.notFound");
            }

            var name = string.Concat(instance.Name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim().TrimEnd('.');
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), (name.Length == 0 ? "AxoClient" : name) + ".lnk");
            if (!_shortcuts.Create(path, exePath, $"--launch {instance.Id}", iconOf(instance.Id), $"{instance.Name} mit AxoClient starten"))
            {
                throw new AxoException("instance.shortcutFailed");
            }
        }

        /// <summary>Bild der Instanz als .ico, oder <c>null</c> (dann das Symbol des Launchers).</summary>
        private string? iconOf(string instanceId)
        {
            if (_instances.ImagePath(instanceId, banner: false) is not { } image)
            {
                return null;
            }

            var target = Path.Combine(_paths.Instance(instanceId), "shortcut.ico");
            try
            {
                using var source = new Bitmap(image);
                using var scaled = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(scaled))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, 0, 0, 256, 256);
                }

                using var png = new MemoryStream();
                scaled.Save(png, ImageFormat.Png);
                File.WriteAllBytes(target, wrapPng(png.ToArray()));
                return target;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
            {
                _appLog.Warn("Symbol für die Verknüpfung", exception);
                return null;
            }
        }

        /// <summary>.ico mit genau einem 256er-Bild (PNG ist darin erlaubt; 0 im Kopf steht für 256).</summary>
        private byte[] wrapPng(byte[] png)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(new byte[] { 0, 0, 0, 0 });
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(png.Length);
            writer.Write(22);
            writer.Write(png);
            writer.Flush();
            return stream.ToArray();
        }
    }
}
