namespace AxoClient.DataModel.Social
{
    public sealed class InstanceRecipe
    {
        public string Name { get; set; } = "";
        public string Minecraft { get; set; } = "";
        public string Loader { get; set; } = "vanilla";
        public string? LoaderVersion { get; set; }
        public List<RecipeContent> Content { get; set; } = [];
        public List<RecipeServer> Servers { get; set; } = [];
        public string? Options { get; set; }

        public string? ModLock { get; set; }
    }
}
