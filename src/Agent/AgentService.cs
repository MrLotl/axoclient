using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using AxoClient.Common;
using AxoClient.Remote;
using AxoClient.Remote.Tunnels;
using AxoClient.Servers.Contract;

namespace AxoClient.Agent
{
    // Der Teil im Hintergrund: hält die Verbindung zum AxoClient-Dienst und steuert die Minecraft-Server.
    // Die Konsole spricht nur kurz mit ihm, um einen Code anzuzeigen.
    public sealed class AgentService
    {
        private static readonly TimeSpan _idleCheck = TimeSpan.FromMinutes(1);
        private readonly AgentFolders _folders;
        private readonly AgentState _state;
        private readonly HostRoutes _routes;
        private readonly PairingSession _pairing;
        private readonly ILocalServerManager _servers;
        private readonly TunnelHosts _tunnels;
        private readonly IEventHub _events;
        private readonly IAppLog _appLog;
        private readonly MessageRouter _router;
        private readonly HostListener _listener;
        private readonly ConcurrentDictionary<HostPeer, bool> _peers = new();
        private readonly CancellationTokenSource _stop = new();
        private readonly TaskCompletionSource _paired = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _consoles;

        public AgentService(AgentFolders folders, string relayUrl, AgentState state, HostRoutes routes, PairingSession pairing, ILocalServerManager servers,
            TunnelHosts tunnels, IEventHub events, IJsonHelper jsonHelper, IExceptionHelper exceptionHelper, IAppLog appLog)
        {
            _folders = folders;
            _state = state;
            _routes = routes;
            _pairing = pairing;
            _servers = servers;
            _tunnels = tunnels;
            _events = events;
            _appLog = appLog;
            _router = new MessageRouter(broadcast, jsonHelper, appLog, exceptionHelper);
            _routes.Unpair = unpair;
            _routes.Register(_router);
            _listener = new HostListener(relayUrl, state.Room, state.SecretOf, appLog)
            {
                Ready = peer => _peers[peer] = true,
                Gone = peer => _peers.TryRemove(peer, out _),
                PublicAddress = ip => _routes.PublicIp = ip,
                Received = (peer, text) => _router.Handle(text, peer.Send)
            };
        }

        public async Task Run()
        {
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, onStop);
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, onStop);
            using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, context => context.Cancel = true);
            using var forwarder = new EventForwarder(_events, _router, intervalMs: 400, notify: true);
            if (_state.Paired)
            {
                _paired.TrySetResult();
            }

            TunnelLibrary.Folder = _folders.Data;
            await _tunnels.Start();
            var listening = listen();
            var consoles = serveConsoles();
            await stopWhenUnused();
            await Task.WhenAll(listening, consoles);
            _tunnels.Dispose();
            await TunnelLibrary.Shutdown();
            await _appLog.Info("Server werden gestoppt");
            await _servers.StopAll();
        }

        private void onStop(PosixSignalContext context)
        {
            context.Cancel = true;
            _stop.Cancel();
        }

        private Task broadcast(string message) => Task.WhenAll(_peers.Keys.Select(peer => peer.Send(message)));

        // Ohne gekoppeltes AxoClient gibt es niemanden, auf den man warten müsste.
        private async Task listen()
        {
            try
            {
                await _paired.Task.WaitAsync(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await _listener.Run(_stop.Token);
        }

        private async Task unpair(string clientId)
        {
            await _state.Unpair(clientId);
            _ = disconnect();

            // Erst antworten lassen, dann auflegen.
            async Task disconnect()
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
                await _listener.Disconnect(clientId);
            }
        }

        // Niemand gekoppelt, kein Server an und keine Konsole offen: dann soll auch nichts im Hintergrund liegen bleiben.
        private async Task stopWhenUnused()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(_idleCheck, _stop.Token);
                    if (!_state.Paired && _consoles == 0 && !(await _servers.List(_stop.Token)).Any(server => server.Running))
                    {
                        await _stop.CancelAsync();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task serveConsoles()
        {
            try
            {
                while (true)
                {
                    var pipe = new NamedPipeServerStream(_folders.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    try
                    {
                        await pipe.WaitForConnectionAsync(_stop.Token);
                    }
                    catch
                    {
                        await pipe.DisposeAsync();
                        throw;
                    }

                    _ = serve(pipe);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task serve(NamedPipeServerStream pipe)
        {
            Interlocked.Increment(ref _consoles);
            try
            {
                using var reader = new StreamReader(pipe, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                if (await reader.ReadLineAsync(_stop.Token) == "stop")
                {
                    await _stop.CancelAsync();
                    return;
                }

                using var closed = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                _ = watch();
                var name = await _pairing.Run(code => writer.WriteLineAsync("code " + code.Display), () => writer.WriteLineAsync("offline"), closed.Token);
                _paired.TrySetResult();
                await _appLog.Info($"Gekoppelt mit {name}");
                await writer.WriteLineAsync("paired " + name);

                // Schließt jemand die Konsole, verfällt auch der Code.
                async Task watch()
                {
                    try
                    {
                        await reader.ReadLineAsync(closed.Token);
                        await closed.CancelAsync();
                    }
                    catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
                    {
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
            {
            }
            catch (Exception exception)
            {
                _appLog.Error("Kopplung fehlgeschlagen", exception);
            }
            finally
            {
                await pipe.DisposeAsync();
                if (Interlocked.Decrement(ref _consoles) == 0 && !_state.Paired && !_servers.AnyRunning)
                {
                    await _stop.CancelAsync();
                }
            }
        }
    }
}
