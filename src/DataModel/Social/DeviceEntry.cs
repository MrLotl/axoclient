namespace AxoClient.DataModel.Social
{
    /// <summary>Ein angemeldetes Gerät, Zeiten in Unix-Millisekunden.</summary>
    public sealed record DeviceEntry(string Id, string? Name, long Created, long Used, bool Current);
}
