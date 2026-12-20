namespace AxoClient.Instances.Contract
{
    // Adressen aus Einladungen über AxoClient. Wer sie kennt, kann beitreten. Angezeigt werden sie deshalb nie, und öffentlich
    // gehören sie auch nicht hin.
    public static class InviteAddress
    {
        public const string Suffix = ".link.axoclient.app";

        // Namen für Server, siehe NAME_DOMAIN im Dienst. Die sind nicht geheim.
        private const string NameSuffix = ".play.axoclient.app";

        // "lukas" aus lukas.play.axoclient.app, auch mit Port dahinter
        public static string? NameOf(string? address)
        {
            var text = address?.Trim().ToLowerInvariant().Split(':')[0] ?? "";
            return text.EndsWith(NameSuffix, StringComparison.Ordinal) && text[..^NameSuffix.Length] is { Length: > 0 } name && !name.Contains('.') ? name : null;
        }

        public static bool Is(string? address) => address != null && address.Contains(Suffix, StringComparison.OrdinalIgnoreCase);

        public static string Label(string address) => Is(address) ? "Server über AxoClient" : address;
    }
}
