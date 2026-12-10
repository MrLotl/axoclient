namespace AxoClient.App.Tray
{
    public sealed record ToastAction(string Text, Action Run, bool Primary = false);
}
