namespace AxoClient.App.Bridge.Requests
{
    public sealed record HiddenData(bool Hidden);

    public sealed record ChatLoadData(string? Friend, long? Before = null);

    public sealed record ChatSendData(string? Friend, string Text);

    public sealed record UuidListData(List<string> Uuids);

    public sealed record PartyMoveData(string Address, string? Minecraft);

    public sealed record PublishData(string InstanceId, string? Note);

    public sealed record PackInviteData(string Id, List<string> Recipients);

    public sealed record PackMemberData(string Id, string Uuid);

    public sealed record ReportData(string Uuid, string Kind, string? Text);

    public sealed record BanData(string Uuid, string? Reason, int? Days);

    public sealed record TotpCodeData(string Code);

    public sealed record ReleaseData(string Version, string? Channel = null);
}
