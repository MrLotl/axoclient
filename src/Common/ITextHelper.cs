namespace AxoClient.Common
{
    public interface ITextHelper
    {
        string Clean(string? text, int maxLength);

        string CleanMultiline(string? text, int maxLength);

        string NewId(string name);

        string Slug(string name);

        bool IsValidId(string? id);

        string RequireId(string? id);

        string Sha1Hex(Stream stream);

        string Sha512Hex(Stream stream);

        string Sha256Hex(byte[] data);
    }
}
