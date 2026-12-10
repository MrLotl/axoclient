using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IContentFolders
    {
        Task<string> Of(ContentType type);

        Task<string> ModrinthProjectType(ContentType type);
    }
}
