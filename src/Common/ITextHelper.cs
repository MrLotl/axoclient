namespace AxoClient.Common
{
    public interface ITextHelper
    {
        Task<string> Clean(string? text, int maxLength);

        string CleanMultiline(string? text, int maxLength);

        Task<string> NewId(string name);

        Task<string> Slug(string name);

        bool IsValidId(string? id);

        string RequireId(string? id);

        Task<string> Sha1Hex(Stream stream);

        Task<string> Sha512Hex(Stream stream);

        Task<string> Sha256Hex(byte[] data);
    }
}
