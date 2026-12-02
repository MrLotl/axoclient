namespace AxoClient.DataModel.Social
{
    /// <summary>Schlüssel aller Mitglieder der eigenen Gruppe, je UUID.</summary>
    public sealed record PartyKeysResponse(string Party, Dictionary<string, List<DeviceKey>> Members);
}
