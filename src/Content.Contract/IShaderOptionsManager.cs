using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IShaderOptionsManager
    {
        Task<IReadOnlyList<ShaderPackInfo>> List(string instanceId);

        Task<ShaderOptionsDocument> Read(string instanceId, string file);

        Task<ShaderOptionsDocument> Save(string instanceId, string file, IReadOnlyDictionary<string, string> values, string version);
    }
}
