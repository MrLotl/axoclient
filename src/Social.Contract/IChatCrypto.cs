using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>
    /// Ende-zu-Ende-Verschlüsselung für Chat, Postfach und geteilte Instanzen: verschlüsseln, entschlüsseln, unterschreiben
    /// und prüfen, dass Schlüssel wirklich zu einem Spieler gehören (Kette Mojang → Spieler → Gerät).
    /// </summary>
    public interface IChatCrypto
    {
        /// <summary>Höchstlänge einer Chatnachricht in Zeichen.</summary>
        int MaxTextLength { get; }

        /// <summary>Kennung eines Geräteschlüssels: die ersten 16 Byte von SHA-256 über den öffentlichen ECDH-Schlüssel.</summary>
        string KeyId(byte[] agreementSpki);

        /// <summary>Was der Absender unterschreibt; gleicher Aufbau wie im Dienst.</summary>
        string SignedText(string channel, string sender, long timestamp, string text);

        /// <summary>Was der Spieler mit seinem Mojang-Schlüssel unterschreibt, um die Geräteschlüssel als seine auszuweisen.</summary>
        string BindingMessage(string uuid, string agreement, string signing);

        string DirectChannel(string a, string b);

        string PartyChannel(string partyId);

        /// <summary>Zeilenumbrüche bleiben, andere Steuerzeichen fallen weg; höchstens eine Leerzeile am Stück.</summary>
        string Clean(string text);

        ChatDeviceKeys CreateKeys();

        /// <summary>Aus den gespeicherten privaten Schlüsseln (PKCS#8, Base64).</summary>
        ChatDeviceKeys ImportKeys(string agreementPkcs8, string signingPkcs8);

        (string Agreement, string Signing) ExportKeys(ChatDeviceKeys keys);

        /// <summary>Verschlüsselt <paramref name="text"/> für alle <paramref name="recipients"/> (öffentliche ECDH-Schlüssel je Kennung).</summary>
        ChatEnvelope Seal(string channel, string sender, string text, long timestamp, ChatDeviceKeys me, IReadOnlyDictionary<string, byte[]> recipients);

        /// <summary>Entschlüsselt für dieses Gerät, oder null, wenn der Inhalt nicht für es bestimmt oder beschädigt ist.</summary>
        ChatPayload? Open(ChatEnvelope envelope, string channel, ChatDeviceKeys me);

        /// <summary>Stimmt die Unterschrift des Absenders (mit seinem öffentlichen Signaturschlüssel)?</summary>
        bool Verify(ChatPayload payload, string channel, string sender, byte[] signingSpki);

        /// <summary>Gehört dieser Geräteschlüssel zu <paramref name="uuid"/> (Mojang → Spieler-Schlüssel → Geräteschlüssel)?</summary>
        bool IsAuthentic(string uuid, DeviceKey key);
    }
}
