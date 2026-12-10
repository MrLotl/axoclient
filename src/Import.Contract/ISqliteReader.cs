namespace AxoClient.Import.Contract
{
    public interface ISqliteReader
    {
        List<List<string?[]>> ReadCopy(string file, params string[][] queryGroups);
    }
}
