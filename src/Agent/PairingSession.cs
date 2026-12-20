using System.Text.Json;
using AxoClient.Common;
using AxoClient.Remote;
using AxoClient.Remote.Requests;
using AxoClient.Remote.Security;

namespace AxoClient.Agent
{
    // Zeigt einen Code und wartet, bis ihn jemand in AxoClient eingibt. Ein Code gilt einmal und nur eine Weile.
    public sealed class PairingSession
    {
        private static readonly TimeSpan _lifetime = TimeSpan.FromMinutes(15);
        private readonly string _relayUrl;
        private readonly AgentState _state;
        private readonly IJsonHelper _jsonHelper;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;

        public PairingSession(string relayUrl, AgentState state, IJsonHelper jsonHelper, ITextHelper textHelper, IAppLog appLog)
        {
            _relayUrl = relayUrl;
            _state = state;
            _jsonHelper = jsonHelper;
            _textHelper = textHelper;
            _appLog = appLog;
        }

        // Liefert den Namen des gekoppelten PCs.
        public async Task<string> Run(Func<PairingCode, Task> show, Func<Task> offline, CancellationToken cancellationToken)
        {
            while (true)
            {
                using var expired = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                expired.CancelAfter(_lifetime);
                if (await once(show, offline, expired.Token) is { } name)
                {
                    return name;
                }

                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        private async Task<string?> once(Func<PairingCode, Task> show, Func<Task> offline, CancellationToken cancellationToken)
        {
            var code = PairingCode.Create();
            var paired = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var used = 0;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var listener = new HostListener(_relayUrl, code.Room, keyId => keyId == PairingCode.KeyId ? code.Secret : null, _appLog)
            {
                Connected = () => connected.TrySetResult(),
                Received = async (peer, text) =>
                {
                    var request = JsonSerializer.Deserialize<BridgeRequest>(text, _jsonHelper.Options);
                    if (request?.Type != "remote.pair" || Interlocked.Exchange(ref used, 1) != 0)
                    {
                        await peer.Close();
                        return;
                    }

                    var name = await _textHelper.Clean(request.Data.Deserialize<PairData>(_jsonHelper.Options)?.Name, 60);
                    var result = await _state.Pair(name);
                    await peer.Send(JsonSerializer.Serialize(new { kind = "reply", id = request.Id, ok = true, data = result }, _jsonHelper.Compact));
                    paired.TrySetResult(name);
                },
                // AxoClient hat die Antwort und legt auf. Bis dahin muss die Verbindung stehen bleiben.
                Gone = _ =>
                {
                    if (used != 0)
                    {
                        stop.CancelAfter(TimeSpan.Zero);
                    }
                }
            };

            var run = listener.Run(stop.Token);
            try
            {
                if (await Task.WhenAny(connected.Task, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken)) != connected.Task && !cancellationToken.IsCancellationRequested)
                {
                    await offline();
                }

                await connected.Task.WaitAsync(cancellationToken);
                await show(code);
                var name = await paired.Task.WaitAsync(cancellationToken);
                await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None));
                return name;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            finally
            {
                await stop.CancelAsync();
                await run;
            }
        }
    }
}
