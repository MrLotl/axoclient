namespace AxoClient.DataModel.Social
{
    public sealed record DeviceKeysResponse(string Uuid, List<DeviceKey> Keys);
}
