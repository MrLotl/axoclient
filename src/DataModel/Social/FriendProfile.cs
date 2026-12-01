namespace AxoClient.DataModel.Social
{
    /// <summary>Gemeinsame Spielzeit mit einem Freund, <c>Since</c> und <c>Last</c> in Unix-Millisekunden, Dauer in Sekunden.</summary>
    public sealed record FriendProfile(long Since, long Together, long? Last, List<SharedServerTime> Servers);
}
