namespace AxoClient.Common
{
    public interface ILogRedactor
    {
        Task RegisterPlayerName(string name);

        string Redact(string? text);

        Task<string> RedactForSharing(string? text);
    }
}
