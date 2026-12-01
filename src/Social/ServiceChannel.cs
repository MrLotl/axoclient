using System.Net;
using System.Net.WebSockets;
using System.Text;
using AxoClient.Common;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Gemeinsame Grundlage der WebSocket-Verbindungen zum Online-Service: verbinden, Nachrichten lesen und senden,
    /// Verbindung offen halten und nach einem Abbruch mit wachsender Pause neu verbinden.
    /// </summary>
    public abstract class ServiceChannel
    {
        /// <summary>Platz für eine Emote-Animation samt JSON-Escaping (Anführungszeichen werden zu \").</summary>
        private const int MaxMessageBytes = 1024 * 1024;
        private readonly IAppInfo _appInfo;
        private readonly SemaphoreSlim _sendLock = new(1, 1);

        protected ServiceChannel(IOnlineClient client, IAppLog appLog, IAppInfo appInfo)
        {
            Client = client;
            AppLog = appLog;
            _appInfo = appInfo;
        }

        protected IOnlineClient Client { get; }
        protected IAppLog AppLog { get; }

        /// <summary>Name im Protokoll.</summary>
        protected abstract string ChannelName { get; }

        /// <summary>Gerade verbunden; hier lassen sich erste Nachrichten senden.</summary>
        protected abstract Task OnConnected(ClientWebSocket socket, CancellationToken cancellationToken);

        protected abstract void OnDisconnected(ClientWebSocket socket);

        protected abstract void OnMessage(string text);

        /// <summary>Verbindet immer wieder, bis abgebrochen wird.</summary>
        protected async Task Run(string path, CancellationToken cancellationToken)
        {
            var delay = TimeSpan.FromSeconds(2);
            while (!cancellationToken.IsCancellationRequested)
            {
                var connectedAt = DateTimeOffset.UtcNow;
                try
                {
                    await connectAndReceive(path, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception) when (exception is WebSocketException or HttpRequestException or IOException or AxoException
                                               or OperationCanceledException)
                {
                    AppLog.Info($"{ChannelName} getrennt: {exception.Message}");
                }
                // Lief die Verbindung eine Weile, gleich wieder kurz warten; sonst immer länger (bis 1 Minute)
                delay = DateTimeOffset.UtcNow - connectedAt > TimeSpan.FromMinutes(1)
                    ? TimeSpan.FromSeconds(2)
                    : TimeSpan.FromSeconds(Math.Min(60, delay.TotalSeconds * 2));
                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        protected async Task<ClientWebSocket> Connect(string path, CancellationToken cancellationToken)
        {
            var token = await Client.Token(cancellationToken);
            var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
            socket.Options.SetRequestHeader("X-AxoClient-Version", _appInfo.Version);
            socket.Options.CollectHttpResponseDetails = true;
            socket.Options.KeepAliveInterval = TimeSpan.Zero;
            var baseUrl = Client.BaseUrl.Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
                .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase);
            try
            {
                await socket.ConnectAsync(new Uri(baseUrl + path), cancellationToken);
                return socket;
            }
            catch (WebSocketException) when (socket.HttpStatusCode == HttpStatusCode.Unauthorized)
            {
                // Token abgelaufen: beim nächsten Versuch neu anmelden
                Client.ForgetToken();
                socket.Dispose();
                throw;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private async Task connectAndReceive(string path, CancellationToken cancellationToken)
        {
            using var socket = await Connect(path, cancellationToken);
            using var pingCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                await OnConnected(socket, cancellationToken);
                _ = ping(socket, pingCancellation.Token);
                while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
                {
                    var text = await ReceiveText(socket, cancellationToken);
                    if (text == null)
                    {
                        break;
                    }

                    if (text != "pong")
                    {
                        OnMessage(text);
                    }
                }
            }
            finally
            {
                OnDisconnected(socket);
                await pingCancellation.CancelAsync();
                if (socket.State == WebSocketState.Open)
                {
                    try
                    {
                        using var closing = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", closing.Token);
                    }
                    catch (Exception exception) when (exception is WebSocketException or IOException or OperationCanceledException)
                    {
                    }
                }
            }
        }

        /// <summary>Eine ganze Textnachricht (auch über mehrere Rahmen, höchstens <see cref="MaxMessageBytes"/>); <c>null</c> = Verbindung zu.</summary>
        protected async Task<string?> ReceiveText(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            var buffer = new byte[8192];
            using var message = new MemoryStream();
            while (true)
            {
                var result = await socket.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return null;
                }

                if (message.Length + result.Count <= MaxMessageBytes)
                {
                    await message.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken);
                }

                if (!result.EndOfMessage)
                {
                    continue;
                }

                if (result.MessageType != WebSocketMessageType.Text || message.Length >= MaxMessageBytes)
                {
                    message.SetLength(0);
                    continue;
                }
                return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }
        }

        protected async Task SendText(ClientWebSocket socket, string text, CancellationToken cancellationToken)
        {
            await _sendLock.WaitAsync(cancellationToken);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancellationToken);
                }
            }
            catch (Exception exception) when (exception is WebSocketException or IOException or ObjectDisposedException)
            {
            }
            finally
            {
                _sendLock.Release();
            }
        }

        /// <summary>"ping" hält die Verbindung offen; der Dienst antwortet mit "pong", ohne das Objekt aufzuwecken.</summary>
        private async Task ping(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                    await SendText(socket, "ping", cancellationToken);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or WebSocketException or IOException)
            {
            }
        }
    }
}
