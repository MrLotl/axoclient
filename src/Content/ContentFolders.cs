using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public class ContentFolders : IContentFolders
    {
        public Task<string> Of(ContentType type) => Task.FromResult(type switch
        {
            ContentType.Mod => "mods",
            ContentType.ResourcePack => "resourcepacks",
            _ => "shaderpacks"
        });

        public Task<string> ModrinthProjectType(ContentType type) => Task.FromResult(type switch
        {
            ContentType.Mod => "mod",
            ContentType.ResourcePack => "resourcepack",
            _ => "shader"
        });
    }
}
