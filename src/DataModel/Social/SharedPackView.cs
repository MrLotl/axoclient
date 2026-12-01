namespace AxoClient.DataModel.Social
{
    /// <summary>Geteilte Instanz samt der eigenen Instanz dazu. <c>Installed</c> ist die Fassung auf diesem PC (0 = keine).</summary>
    public sealed record SharedPackView(SharedPack Pack, string? InstanceId, int Installed);
}
