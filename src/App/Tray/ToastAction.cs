namespace AxoClient.App.Tray
{
    public sealed record ToastAction(string Text, Func<Task> Run, bool Primary = false);
}
