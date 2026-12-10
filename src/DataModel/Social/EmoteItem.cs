namespace AxoClient.DataModel.Social
{
    public sealed class EmoteItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string File { get; set; } = "";

        public string? Animation { get; set; }

        public bool Loop { get; set; }

        public bool Moving { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
