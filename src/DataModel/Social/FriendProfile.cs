namespace AxoClient.DataModel.Social
{
    public sealed record FriendProfile(long Since, long Together, long? Last, List<SharedServerTime> Servers);
}
