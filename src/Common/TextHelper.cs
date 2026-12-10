using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AxoClient.Common
{
    public class TextHelper : ITextHelper
    {
        public Task<string> Clean(string? text, int maxLength)
        {
            if (string.IsNullOrEmpty(text))
            {
                return Task.FromResult("");
            }

            var builder = new StringBuilder(Math.Min(text.Length, maxLength));
            foreach (var character in text)
            {
                if (builder.Length >= maxLength)
                {
                    break;
                }

                if (character is '\n' or '\t')
                {
                    builder.Append(' ');
                }
                else if (!char.IsControl(character) && CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.Format)
                {
                    builder.Append(character);
                }
            }
            return Task.FromResult(builder.ToString().Trim());
        }

        public string CleanMultiline(string? text, int maxLength)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }

            var builder = new StringBuilder(Math.Min(text.Length, maxLength));
            foreach (var character in text)
            {
                if (builder.Length >= maxLength)
                {
                    break;
                }

                if (character == '\n' || (!char.IsControl(character) && CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.Format))
                {
                    builder.Append(character);
                }
            }
            return builder.ToString().Trim();
        }

        public async Task<string> NewId(string name)
        {
            var slug = await Slug(name);
            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant();
            return string.IsNullOrEmpty(slug) ? suffix : $"{slug}-{suffix}";
        }

        public Task<string> Slug(string name)
        {
            var lowered = name.Trim().ToLowerInvariant()
                .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
            var normalized = lowered.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder();
            var lastDash = true;
            foreach (var character in normalized)
            {
                if (character is >= 'a' and <= 'z' or >= '0' and <= '9')
                {
                    builder.Append(character);
                    lastDash = false;
                }
                else if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark && !lastDash)
                {
                    builder.Append('-');
                    lastDash = true;
                }
                if (builder.Length >= 40)
                {
                    break;
                }
            }
            return Task.FromResult(builder.ToString().Trim('-'));
        }

        public bool IsValidId(string? id) =>
            !string.IsNullOrEmpty(id) && id.Length <= 64 && id.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')
            && !id.StartsWith('-');

        public string RequireId(string? id) =>
            IsValidId(id) ? id! : throw new AxoException("errors.invalidId");

        public Task<string> Sha1Hex(Stream stream) => Task.FromResult(Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant());
        public Task<string> Sha512Hex(Stream stream) => Task.FromResult(Convert.ToHexString(SHA512.HashData(stream)).ToLowerInvariant());
        public Task<string> Sha256Hex(byte[] data) => Task.FromResult(Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
    }
}
