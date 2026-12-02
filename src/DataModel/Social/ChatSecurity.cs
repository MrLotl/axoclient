namespace AxoClient.DataModel.Social
{
    /// <summary>Wie sicher eine Nachricht ist; die Oberfläche zeigt danach einen Hinweis.</summary>
    public static class ChatSecurity
    {
        /// <summary>Ende-zu-Ende verschlüsselt, Absender per Unterschrift bestätigt.</summary>
        public const string Encrypted = "encrypted";

        /// <summary>Entschlüsselt, aber die Unterschrift des Absenders ließ sich nicht prüfen.</summary>
        public const string Unverified = "unverified";

        /// <summary>Nicht für dieses Gerät verschlüsselt (z. B. vor der Anmeldung hier geschrieben).</summary>
        public const string Unreadable = "unreadable";

        /// <summary>Ältere Nachricht von vor der Verschlüsselung, lag beim Dienst im Klartext.</summary>
        public const string Plain = "plain";
    }
}
