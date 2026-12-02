namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Was ein Paket oder eine geteilte Instanz mitbringt, bevor man es annimmt: Version, Loader, Inhalte mit Namen, Server
    /// und ob Spieleinstellungen dabei sind. <c>Kind</c>: <c>instance</c>, <c>mod</c>, <c>server</c>, <c>screenshot</c> (mit <c>Image</c> als data-URL) oder <c>pack</c>.
    /// </summary>
    public sealed record RecipePreview(
        string Kind,
        string Title,
        InboxSender Sender,
        ChatSecurity Security,
        string? Minecraft,
        string? Loader,
        string? LoaderVersion,
        IReadOnlyList<RecipePreviewItem> Content,
        IReadOnlyList<RecipeServer> Servers,
        bool IncludesOptions,
        string? ModLock,
        string? Note,
        string? Image = null);
}
