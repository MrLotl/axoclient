using System.IO.Abstractions;
using AxoClient.App;
using AxoClient.Common;
using Microsoft.Extensions.DependencyInjection;

namespace AxoClient.Tests
{
    public sealed class TestServices
    {
        private readonly HttpMessageHandler? _http;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private ServiceProvider? _provider;

        public TestServices(string? root = null, IFileSystem? fileSystem = null, HttpMessageHandler? http = null)
        {
            Paths = new AppPaths(root ?? Path.Combine(Path.GetTempPath(), "axo-test-" + Guid.NewGuid().ToString("N")), fileSystem);
            _http = http;
        }

        public AppPaths Paths { get; }

        public async Task<T> Get<T>() where T : notnull
        {
            return (await provider()).GetRequiredService<T>();
        }

        public async Task<T> Create<T>(params object[] arguments)
        {
            return ActivatorUtilities.CreateInstance<T>(await provider(), arguments);
        }

        private async Task<ServiceProvider> provider()
        {
            await _gate.WaitAsync();
            try
            {
                if (_provider == null)
                {
                    var services = new ServiceCollection();
                    await new Startup(Paths).ConfigureServices(services);
                    if (_http != null)
                    {
                        services.AddSingleton<IHttpHandlerFactory>(new FixedHttpHandlerFactory(_http));
                    }
                    _provider = services.BuildServiceProvider();
                }

                return _provider;
            }
            finally
            {
                _gate.Release();
            }
        }

        private sealed class FixedHttpHandlerFactory : IHttpHandlerFactory
        {
            private readonly HttpMessageHandler _handler;

            public FixedHttpHandlerFactory(HttpMessageHandler handler)
            {
                _handler = handler;
            }

            public HttpMessageHandler Create()
            {
                return _handler;
            }
        }
    }
}
