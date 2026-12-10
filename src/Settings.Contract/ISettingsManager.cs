using AxoClient.DataModel.Settings;

namespace AxoClient.Settings.Contract
{
    public interface ISettingsManager
    {
        LauncherSettings Current { get; }

        UiState State { get; }

        event Action<LauncherSettings>? Changed;

        Task Load();

        Task Save(LauncherSettings settings);

        Task Update(Func<LauncherSettings, Task> change);

        Task UpdateState(Func<UiState, Task> change);
    }
}
