namespace AxoClient.Common
{
    public interface IAppInfo
    {
        string ServiceUrl { get; }

        string Version { get; }

        string ShortVersion { get; }
    }
}
