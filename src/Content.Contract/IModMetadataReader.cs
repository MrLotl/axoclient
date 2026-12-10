using System.IO.Compression;
using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IModMetadataReader
    {
        Task<ModMetadataResult?> Read(string jarPath, string? preferLoader = null);

        Task<ModMetadataResult?> Read(ZipArchive zip, string? preferLoader = null);
    }
}
