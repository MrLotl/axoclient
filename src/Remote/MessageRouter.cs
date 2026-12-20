using System.Collections.Immutable;
using System.Text.Json;
using AxoClient.Common;

namespace AxoClient.Remote
{
    public sealed record BridgeRequest(long Id, string Type, JsonElement Data);

    public sealed class MessageRouter
    {
        private readonly Func<string, Task> _send;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly IExceptionHelper _exceptionHelper;
        private readonly Dictionary<string, Func<JsonElement, CancellationToken, Task<object?>>> _handlers = new();
        private ImmutableArray<Func<string, Task>> _listeners = [];

        public MessageRouter(Func<string, Task> send, IJsonHelper jsonHelper, IAppLog appLog, IExceptionHelper exceptionHelper)
        {
            _send = send;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
            _exceptionHelper = exceptionHelper;
        }

        // Nachrichten für entfernte Server gehen hier ab. Liefert es null, ist die Nachricht für diesen PC.
        public Func<string, JsonElement, CancellationToken, Task<object?>?>? Forward { get; set; }

        public IReadOnlyCollection<string> Types => _handlers.Keys;

        public void On<TData>(string type, Func<TData, CancellationToken, Task<object?>> handler)
        {
            _handlers.Add(type, async (json, cancellationToken) =>
            {
                TData data;
                try
                {
                    data = json.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                        ? JsonSerializer.Deserialize<TData>("{}", _jsonHelper.Options)!
                        : json.Deserialize<TData>(_jsonHelper.Options)!;
                }
                catch (JsonException)
                {
                    throw new AxoException("errors.invalidInput");
                }
                if (data == null)
                {
                    throw new AxoException("errors.invalidInput");
                }

                return await handler(data, cancellationToken);
            });
        }

        public void On(string type, Func<CancellationToken, Task<object?>> handler) =>
            _handlers.Add(type, (_, cancellationToken) => handler(cancellationToken));

        public void On(string type, Func<Task<object?>> handler) =>
            _handlers.Add(type, async (_, _) => await handler());

        public Task Subscribe(Func<string, Task> listener)
        {
            ImmutableInterlocked.Update(ref _listeners, list => list.Add(listener));
            return Task.CompletedTask;
        }

        public Task Unsubscribe(Func<string, Task> listener)
        {
            ImmutableInterlocked.Update(ref _listeners, list => list.Remove(listener));
            return Task.CompletedTask;
        }

        public Task Handle(string message) => Handle(message, _send);

        public Task Handle(string message, Func<string, Task> target)
        {
            BridgeRequest? request;
            try
            {
                if (message.Length > 64 * 1024 * 1024)
                {
                    return Task.CompletedTask;
                }

                request = JsonSerializer.Deserialize<BridgeRequest>(message, _jsonHelper.Options);
            }
            catch (JsonException)
            {
                return Task.CompletedTask;
            }
            if (request == null)
            {
                return Task.CompletedTask;
            }

            _ = execute(request, target);
            return Task.CompletedTask;
        }

        private async Task execute(BridgeRequest request, Func<string, Task> target)
        {
            var handler = _handlers.GetValueOrDefault(request.Type);
            if (handler == null)
            {
                await reply(target, request.Id, false, null, new TextRef("errors.unknownMessage"));
                return;
            }
            try
            {
                var result = await Task.Run(() => Forward?.Invoke(request.Type, request.Data, CancellationToken.None) ?? handler(request.Data, CancellationToken.None));
                await reply(target, request.Id, true, result, null);
            }
            catch (OperationCanceledException)
            {
                await reply(target, request.Id, false, null, new TextRef("errors.cancelled"));
            }
            catch (Exception exception)
            {
                if (exception is not AxoException)
                {
                    _appLog.Error($"Bridge {request.Type} fehlgeschlagen", exception);
                }

                await reply(target, request.Id, false, null, await _exceptionHelper.Describe(exception));
            }
        }

        private async Task reply(Func<string, Task> target, long id, bool success, object? data, TextRef? error) =>
            await target(JsonSerializer.Serialize(new { kind = "reply", id, ok = success, data, error }, _jsonHelper.Compact));

        public void Emit(string type, object? data)
        {
            var message = JsonSerializer.Serialize(new { kind = "event", type, data }, _jsonHelper.Compact);
            _ = _send(message);
            foreach (var listener in _listeners)
            {
                _ = listener(message);
            }
        }
    }
}
