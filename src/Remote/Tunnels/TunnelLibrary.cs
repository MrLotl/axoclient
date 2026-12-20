using System.Reflection;
using System.Runtime.InteropServices;
using DataChannelDotnet;
using DataChannelDotnet.Bindings;

namespace AxoClient.Remote.Tunnels
{
    // Die Verbindungen macht libdatachannel (WebRTC). Wo es die Bibliothek nicht gibt, etwa auf ARM oder älteren Linux-Systemen,
    // fehlt nur das Beitreten über AxoClient.
    public static class TunnelLibrary
    {
        private const string Resource = "datachannel.so";
        private static readonly Lazy<bool> _available = new(load);

        // Das Server-Programm legt die mitgelieferte Bibliothek hier ab, bevor es sie lädt.
        public static string? Folder { get; set; }

        public static bool Available => _available.Value;

        // Vor dem Beenden des Programms: danach dürfen die Threads der Bibliothek nicht mehr laufen, sonst stürzt es dabei ab.
        public static async Task Shutdown()
        {
            if (!_available.IsValueCreated || !Available)
            {
                return;
            }

            try
            {
                await Task.Run(async () =>
                {
                    await TunnelPeer.CloseAll();
                    Rtc.rtcCleanup();
                }).WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (TimeoutException)
            {
            }
        }

        private static bool load()
        {
            try
            {
                if (Folder != null && Assembly.GetEntryAssembly()?.GetManifestResourceStream(Resource) is { } embedded)
                {
                    var path = Path.Combine(Folder, Resource);
                    using (embedded)
                    using (var file = File.Create(path))
                    {
                        embedded.CopyTo(file);
                    }

                    NativeLibrary.SetDllImportResolver(typeof(RtcTools).Assembly, (_, _, _) => NativeLibrary.Load(path));
                }

                RtcTools.Preload();
                return true;
            }
            catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException
                                                  or TypeInitializationException or IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
