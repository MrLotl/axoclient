namespace AxoClient.DataModel.Launch
{
    // Sent ist false, wenn das laufende Spiel den Server nicht selbst wechseln kann (ohne oder mit älterer AxoMod).
    public sealed record RunningJoin(string InstanceId, string Name, int Pid, bool Sent, string Address);
}
