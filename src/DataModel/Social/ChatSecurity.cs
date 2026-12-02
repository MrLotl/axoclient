namespace AxoClient.DataModel.Social
{
    /// <summary>Wie sicher eine Nachricht ist; die Oberfläche zeigt danach einen Hinweis.</summary>
    public enum ChatSecurity
    {
        /// <summary>Ende-zu-Ende verschlüsselt, Absender per Unterschrift bestätigt.</summary>
        Encrypted,

        /// <summary>Entschlüsselt, aber die Unterschrift des Absenders ließ sich nicht prüfen.</summary>
        Unverified,

        /// <summary>Nicht für dieses Gerät verschlüsselt (z. B. vor der Anmeldung hier geschrieben).</summary>
        Unreadable,

        /// <summary>Ältere Nachricht von vor der Verschlüsselung, lag beim Dienst im Klartext.</summary>
        Plain
    }
}
