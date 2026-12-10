using System.Diagnostics;
using AxoClient.Common;

namespace AxoClient.App.Bridge
{
    public abstract class BridgeHandler
    {
        protected BridgeHandler(IAppLog appLog, ITextHelper textHelper)
        {
            AppLog = appLog;
            TextHelper = textHelper;
        }

        protected IAppLog AppLog { get; }
        protected ITextHelper TextHelper { get; }

        public abstract void Register(MessageRouter router, MainWindow window);

        protected Task<object> StartJob(Task task)
        {
            _ = task.ContinueWith(finishedTask =>
            {
                if (finishedTask.Exception?.InnerException is { } exception and not AxoException and not OperationCanceledException)
                {
                    AppLog.Error("Job fehlgeschlagen", exception);
                }
            }, TaskScheduler.Default);
            return Task.FromResult<object>(new { started = true });
        }

        protected Task OpenInExplorer(string path)
        {
            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });
            }
            else if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path }, UseShellExecute = false });
            }
            else
            {
                throw new AxoException("errors.notFound");
            }

            return Task.CompletedTask;
        }

        protected async Task OpenUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new AxoException("errors.insecureUrl", new() { ["host"] = await TextHelper.Clean(url, 60) });
            }
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
    }
}
