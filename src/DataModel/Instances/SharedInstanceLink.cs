namespace AxoClient.DataModel.Instances
{
    /// <summary>Verbindung einer Instanz zu einer geteilten Instanz beim Dienst (als Host oder als Abonnent).</summary>
    public sealed class SharedInstanceLink
    {
        public string PackId { get; set; } = "";

        /// <summary>Konto, mit dem geteilt bzw. abonniert wurde.</summary>
        public string Account { get; set; } = "";
        public bool Owner { get; set; }

        /// <summary>Zuletzt veröffentlichte (Host) bzw. übernommene (Abonnent) Fassung.</summary>
        public int Revision { get; set; }

        /// <summary>Was diese Fassung mitgebracht hat (<c>typ:projekt</c>). Nur das wird bei einer neuen Fassung entfernt, Eigenes bleibt.</summary>
        public List<string> Items { get; set; } = [];

        /// <summary>Als Host: Prüfsumme des veröffentlichten Rezepts, um eigene Änderungen zu erkennen.</summary>
        public string? Fingerprint { get; set; }
    }
}
