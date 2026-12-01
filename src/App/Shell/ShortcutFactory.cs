using System.Reflection;
using System.Runtime.InteropServices;
using AxoClient.Common;

namespace AxoClient.App.Shell
{
    /// <summary>.lnk-Dateien über das Windows-Skripting-Objekt (WScript.Shell), keine zusätzliche Bibliothek nötig.</summary>
    public sealed class ShortcutFactory
    {
        private readonly IAppLog _appLog;

        public ShortcutFactory(IAppLog appLog)
        {
            _appLog = appLog;
        }

        /// <summary><c>false</c>, wenn Windows die Verknüpfung nicht anlegen konnte (steht im Protokoll).</summary>
        public bool Create(string path, string target, string arguments = "", string? icon = null, string description = "AxoClient")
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
                void Set(string name, object value) => linkType.InvokeMember(name, BindingFlags.SetProperty, null, link, [value]);
                Set("TargetPath", target);
                Set("Arguments", arguments);
                Set("WorkingDirectory", Path.GetDirectoryName(target)!);
                Set("IconLocation", (icon ?? target) + ",0");
                Set("Description", description);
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
                release(link);
                release(shell);
            }
        }

        private void release(object? comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject))
            {
                Marshal.FinalReleaseComObject(comObject);
            }
        }
    }
}
