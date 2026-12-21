using System.Text.Json.Nodes;
using AxoClient.App;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Remote;
using AxoClient.Remote.Hosts;

namespace AxoClient.Tests
{
    public class ServerEndpointTests
    {
        private static RemoteHostView host(string? publicIp, string? custom = null) =>
            new("h1", "VPS", true, null, null, custom, new HostInfo("Debian", "/srv", 4096, publicIp, "10.0.0.2", true, "3.0.1"));

        private static string code(Action action) => Assert.Throws<AxoException>(action).Code;

        [Theory]
        [InlineData("8.8.4.4", null, "8.8.4.4:25566")]
        [InlineData("8.8.4.4", "9.9.9.9", "9.9.9.9:25566")]
        [InlineData("8.8.4.4", "9.9.9.9:30000", "9.9.9.9:30000")]
        [InlineData("8.8.4.4", "mc.example.org", "8.8.4.4:25566")]
        public void Remote_server_uses_the_public_or_custom_address(string publicIp, string? custom, string expected) =>
            Assert.Equal(expected, ServerEndpoint.Of(new JsonObject { ["port"] = 25566 }, host(publicIp, custom)).ToString());

        [Theory]
        [InlineData(null)]
        [InlineData("2001:db8::1")]
        public void Remote_server_needs_ipv4(string? publicIp) =>
            Assert.Equal("serverNames.noIpv4", code(() => ServerEndpoint.Of(new JsonObject { ["port"] = 25566 }, host(publicIp))));
    }
}
