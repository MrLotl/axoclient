using System.Reflection;
using System.Runtime.InteropServices;
using AxoClient.Common;

namespace AxoClient.App.Shell
{
    public sealed class ShortcutFactory
    {
        private readonly IAppLog _appLog;

        public ShortcutFactory(IAppLog appLog)
        {
            _appLog = appLog;
        }

        public async Task<bool> Create(string path, string target, string arguments = "", string? icon = null, string description = "AxoClient")
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null)
            {
                return false;
            }

            object? shell = null;
            object? link = null;
            try
            {
                shell = Activator.CreateInstance(type);
                link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [path]);
                if (link == null)
                {
                    return false;
                }

                var linkType = link.GetType();
                Task Set(string name, object value) { linkType.InvokeMember(name, BindingFlags.SetProperty, null, link, [value]); return Task.CompletedTask; }

                await Set("TargetPath", target);
                await Set("Arguments", arguments);
                await Set("WorkingDirectory", Path.GetDirectoryName(target)!);
                await Set("IconLocation", (icon ?? target) + ",0");
                await Set("Description", description);
                linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                return true;
            }
            catch (Exception exception) when (exception is COMException or TargetInvocationException or IOException or UnauthorizedAccessException)
            {
                _appLog.Warn($"Verknüpfung {path}", exception);
                return false;
            }
            finally
            {
                await release(link);
                await release(shell);
            }
        }

        private Task release(object? comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject))
            {
                Marshal.FinalReleaseComObject(comObject);
            }

            return Task.CompletedTask;
        }
    }
}
