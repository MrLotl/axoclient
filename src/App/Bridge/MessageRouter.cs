using System.Text.Json;
using AxoClient.Common;

namespace AxoClient.App.Bridge
{
    public sealed record BridgeRequest(long Id, string Type, JsonElement Data);

    public sealed class MessageRouter
    {
        private readonly Func<string, Task> _send;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly IExceptionHelper _exceptionHelper;
        private readonly Dictionary<string, Func<JsonElement, CancellationToken, Task<object?>>> _handlers = new();

        public MessageRouter(Func<string, Task> send, IJsonHelper jsonHelper, IAppLog appLog, IExceptionHelper exceptionHelper)
        {
            _send = send;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
            _exceptionHelper = exceptionHelper;
        }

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

        public Task Handle(string message)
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

            _ = execute(request);
            return Task.CompletedTask;
        }

        private async Task execute(BridgeRequest request)
        {
            if (!_handlers.TryGetValue(request.Type, out var handler))
            {
                await reply(request.Id, false, null, new TextRef("errors.unknownMessage"));
                return;
            }
            try
            {
                var result = await Task.Run(() => handler(request.Data, CancellationToken.None));
                await reply(request.Id, true, result, null);
            }
            catch (OperationCanceledException)
            {
                await reply(request.Id, false, null, new TextRef("errors.cancelled"));
            }
            catch (Exception exception)
            {
                if (exception is not AxoException)
                {
                    _appLog.Error($"Bridge {request.Type} fehlgeschlagen", exception);
                }

                await reply(request.Id, false, null, await _exceptionHelper.Describe(exception));
            }
        }

        private async Task reply(long id, bool success, object? data, TextRef? error) =>
            await _send(JsonSerializer.Serialize(new { kind = "reply", id, ok = success, data, error }, _jsonHelper.Compact));

        public void Emit(string type, object? data) =>
            _ = _send(JsonSerializer.Serialize(new { kind = "event", type, data }, _jsonHelper.Compact));
    }
}
