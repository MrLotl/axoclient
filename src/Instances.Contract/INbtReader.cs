using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface INbtReader
    {
        NbtCompound Read(Stream input);

        NbtCompound ReadFile(string path);

        void WriteFile(string path, NbtCompound root, bool gzip = false);
    }
}
