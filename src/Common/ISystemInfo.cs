namespace AxoClient.Common
{
    public interface ISystemInfo
    {
        (long TotalMb, long FreeMb) Memory();

        long FreeDiskBytes(string path);

        int RecommendedMemoryMb(int modCount, long totalMb);

        int MinimumMemoryMb(int modCount);

        string WindowsVersion { get; }

        IReadOnlyList<(string Name, string Driver)> GraphicsCards();
    }
}
