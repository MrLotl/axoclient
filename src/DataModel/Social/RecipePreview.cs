namespace AxoClient.DataModel.Social
{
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
