namespace AxoClient.App.Bridge.Requests
{
    public sealed record ShaderPackData(string Id, string File);

    public sealed record ShaderOptionsSaveData(string Id, string File, Dictionary<string, string> Values, string Version);
}
