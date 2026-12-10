using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface INbtReader
    {
        NbtCompound Read(Stream input);

        NbtCompound ReadFile(string path);

        Task WriteFile(string path, NbtCompound root, bool gzip = false);
    }
}
