using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using AxoClient.Common;

namespace AxoClient.App.Bridge
{
    public sealed class BrowserSessions
    {
        private const int MaxMessageBytes = 64 * 1024 * 1024;
        private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        private readonly TaskCompletionSource<MessageRouter> _router = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly AppPaths _paths;
        private readonly IAppLog _appLog;

        public BrowserSessions(AppPaths paths, IAppLog appLog)
        {
            _paths = paths;
            _appLog = appLog;
        }

        public Task<Uri> Link(Uri baseUri) => Task.FromResult(new Uri(baseUri, "?bridge=" + Uri.EscapeDataString(_token)));

        public async Task Publish(Uri baseUri)
        {
            if (Environment.GetEnvironmentVariable("AXOCLIENT_DEVTOOLS") != "1")
            {
                return;
            }

            try
            {
                await _paths.Fs.File.WriteAllTextAsync(_paths.BrowserLink, (await Link(baseUri)).AbsoluteUri);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn("Browser-Link konnte nicht gespeichert werden", exception);
            }
        }

        public Task Withdraw()
        {
            try
            {
                _paths.Fs.File.Delete(_paths.BrowserLink);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }

            return Task.CompletedTask;
        }

        public Task<string> Token() => Task.FromResult(_token);

        public Task Attach(MessageRouter router)
        {
            _router.TrySetResult(router);
            return Task.CompletedTask;
        }

        public Task<bool> Accepts(string? token) =>
            Task.FromResult(token != null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token), Encoding.ASCII.GetBytes(_token)));

        public async Task Run(WebSocket socket, CancellationToken cancellationToken)
        {
            var router = await _router.Task.WaitAsync(cancellationToken);
            var gate = new SemaphoreSlim(1, 1);
            Func<string, Task> listener = send;
            await router.Subscribe(listener);
            try
            {
                while (await receive(socket, cancellationToken) is { } message)
                {
                    await router.Handle(message, send);
                }
            }
            finally
            {
                await router.Unsubscribe(listener);
            }

            async Task send(string message)
            {
                if (socket.State != WebSocketState.Open)
                {
                    return;
                }

                await gate.WaitAsync(CancellationToken.None);
                try
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, cancellationToken);
                }
                catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or ObjectDisposedException)
                {
                }
                finally
                {
                    gate.Release();
                }
            }
        }

        private async Task<string?> receive(WebSocket socket, CancellationToken cancellationToken)
        {
            var buffer = new byte[16 * 1024];
            using var message = new MemoryStream();
            while (true)
            {
                WebSocketReceiveResult result;
                try
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                }
                catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or ObjectDisposedException)
                {
                    return null;
                }

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    try
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                    }
                    catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException)
                    {
                    }

                    return null;
                }

                await message.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken);
                if (message.Length > MaxMessageBytes)
                {
                    return null;
                }

                if (result.EndOfMessage)
                {
                    return result.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length) : "";
                }
            }
        }
    }
}
