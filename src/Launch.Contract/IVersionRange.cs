namespace AxoClient.Launch.Contract
{
    public interface IVersionRange
    {
        bool Satisfies(string version, string? range, bool unknown = true);

        Task<bool> SatisfiesLoosely(string version, string? range);

        int Compare(string firstVersion, string secondVersion);
    }
}
