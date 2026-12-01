using System.Runtime.InteropServices;
using AxoClient.Common;
using AxoClient.Instances.Contract;

namespace AxoClient.App.Shell
{
    /// <summary>Sprungliste der Taskleiste (Rechtsklick auf das Symbol): die zuletzt gespielten Instanzen direkt starten.</summary>
    public sealed class JumpList : IDisposable
    {
        private const int MaxItems = 6;
        private readonly IInstanceManager _instances;
        private readonly IEventHub _events;
        private readonly AppPaths _paths;
        private readonly IAppLog _appLog;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private string _shown = "";

        public JumpList(IInstanceManager instances, IEventHub events, AppPaths paths, IAppLog appLog)
        {
            _instances = instances;
            _events = events;
            _paths = paths;
            _appLog = appLog;
        }

        public void Start()
        {
            _events.Published += onEvent;
            _ = refresh();
        }

        public void Dispose() => _events.Published -= onEvent;

        private void onEvent(string type, object? data)
        {
            if (type is "instances.changed" or "game.exited")
            {
                _ = refresh();
            }
        }

        private async Task refresh()
        {
            await _lock.WaitAsync();
            try
            {
                var items = (await _instances.List()).Where(instance => instance.LastPlayed != null).OrderByDescending(instance => instance.LastPlayed)
                    .Take(MaxItems).Select(instance => (instance.Id, instance.Name)).ToList();
                var state = string.Join('|', items);
                if (state == _shown || Environment.ProcessPath is not { } exePath)
                {
                    return;
                }

                var thread = new Thread(() => write(items, exePath)) { IsBackground = true, Name = "AxoClient Sprungliste" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                _shown = state;
            }
            catch (Exception exception) when (exception is IOException or AxoException or UnauthorizedAccessException)
            {
                _appLog.Warn("Sprungliste", exception);
            }
            finally
            {
                _lock.Release();
            }
        }

        private void write(IReadOnlyList<(string Id, string Name)> items, string exePath)
        {
            try
            {
                var list = (ICustomDestinationList)new DestinationList();
                var arrayId = typeof(IObjectArray).GUID;
                list.BeginList(out _, ref arrayId, out _);
                if (items.Count > 0)
                {
                    var collection = (IObjectCollection)new EnumerableObjectCollection();
                    foreach (var (id, name) in items)
                    {
                        collection.AddObject(linkTo(id, name, exePath));
                    }

                    list.AppendCategory("Instanzen", collection);
                }
                list.CommitList();
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException or UnauthorizedAccessException or ArgumentException)
            {
                // Z. B. wenn Windows zuletzt verwendete Elemente abgeschaltet hat
                _appLog.Info($"Sprungliste nicht aktualisiert: {exception.Message}");
            }
        }

        private IShellLink linkTo(string id, string name, string exePath)
        {
            var link = (IShellLink)new ShellLink();
            link.SetPath(exePath);
            link.SetArguments($"--launch {id}");
            link.SetDescription($"{name} starten");
            var icon = Path.Combine(_paths.Instance(id), "shortcut.ico");
            link.SetIconLocation(File.Exists(icon) ? icon : exePath, 0);
            var store = (IPropertyStore)link;
            var key = new PropertyKey { Format = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), Id = 2 }; // PKEY_Title
            var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(name) }; // VT_LPWSTR
            try
            {
                store.SetValue(ref key, ref value);
                store.Commit();
            }
            finally
            {
                Marshal.FreeCoTaskMem(value.Pointer);
            }
            return link;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PropertyKey
        {
            public Guid Format;
            public int Id;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropVariant
        {
            public ushort Type;
            public ushort Reserved1;
            public ushort Reserved2;
            public ushort Reserved3;
            public IntPtr Pointer;
            public IntPtr Padding;
        }

        [ComImport, Guid("77F10CF0-3DB5-4966-B520-B7C54FD35ED6")]
        private class DestinationList;

        [ComImport, Guid("2D3468C1-36A7-43B6-AC24-D3F02FD9607A")]
        private class EnumerableObjectCollection;

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink;

        [ComImport, Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICustomDestinationList
        {
            void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);

            void BeginList(out uint minSlots, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object removed);

            void AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string category, IObjectArray items);

            void AppendKnownCategory(int category);

            void AddUserTasks(IObjectArray items);

            void CommitList();
        }

        [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IObjectArray
        {
            void GetCount(out uint count);

            void GetAt(uint index, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object item);
        }

        [ComImport, Guid("5632B1A4-E38A-400A-928A-D4CD63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IObjectCollection : IObjectArray
        {
            new void GetCount(out uint count);

            new void GetAt(uint index, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object item);

            void AddObject([MarshalAs(UnmanagedType.Interface)] object item);

            void AddFromArray(IObjectArray source);

            void RemoveObjectAt(uint index);

            void Clear();
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath(IntPtr file, int maxPath, IntPtr findData, uint flags);

            void GetIDList(out IntPtr idList);

            void SetIDList(IntPtr idList);

            void GetDescription(IntPtr name, int maxName);

            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

            void GetWorkingDirectory(IntPtr directory, int maxPath);

            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

            void GetArguments(IntPtr arguments, int maxPath);

            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

            void GetHotkey(out short hotkey);

            void SetHotkey(short hotkey);

            void GetShowCmd(out int showCommand);

            void SetShowCmd(int showCommand);

            void GetIconLocation(IntPtr iconPath, int maxPath, out int index);

            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int index);

            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);

            void Resolve(IntPtr window, uint flags);

            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount(out uint count);

            void GetAt(uint index, out PropertyKey key);

            void GetValue(ref PropertyKey key, out PropVariant value);

            void SetValue(ref PropertyKey key, ref PropVariant value);

            void Commit();
        }
    }
}
