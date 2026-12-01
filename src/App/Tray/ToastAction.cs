namespace AxoClient.App.Tray
{
    /// <summary>Knopf in einer Benachrichtigung.</summary>
    public sealed record ToastAction(string Text, Action Run, bool Primary = false);
}
