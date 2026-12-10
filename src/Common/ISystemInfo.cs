namespace AxoClient.Common
{
    public interface ISystemInfo
    {
        (long TotalMb, long FreeMb) Memory();

        Task<long> FreeDiskBytes(string path);

        Task<int> RecommendedMemoryMb(int modCount, long totalMb);

        Task<int> MinimumMemoryMb(int modCount);

        string WindowsVersion { get; }

        Task<IReadOnlyList<(string Name, string Driver)>> GraphicsCards();
    }
}
