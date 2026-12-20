namespace AxoClient.Instances.Contract
{
    // Minecraft kennt die Adressen aus Einladungen über AxoClient nicht. Es verbindet sich mit einem Port auf diesem PC,
    // und AxoClient bringt die Daten zum Server des Freundes.
    public interface ITunnelProxy
    {
        // Stellt die Verbindung her und liefert die Adresse für Minecraft. Andere Adressen bleiben, wie sie sind.
        Task<string> Open(string address, CancellationToken cancellationToken = default);

        // Der Rückweg: aus dem Port auf diesem PC wird wieder die Adresse, mit der auch andere beitreten können.
        string Original(string address);
    }
}
