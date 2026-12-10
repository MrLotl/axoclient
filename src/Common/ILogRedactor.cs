namespace AxoClient.Common
{
    public interface ILogRedactor
    {
        void RegisterPlayerName(string name);

        string Redact(string? text);

        string RedactForSharing(string? text);
    }
}
