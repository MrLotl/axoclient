namespace AxoClient.Common
{
    public interface IPathGuard
    {
        string? SafeCombine(string baseDirectory, string? relative);

        Task<string> Combine(string baseDirectory, string? relative);

        string? ResolveInside(string parent, string relative);

        Task<bool> IsInside(string parent, string path);

        bool IsSafeFileName(string? name);
    }
}
