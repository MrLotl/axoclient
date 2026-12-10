using AxoClient.Common;
using AxoClient.DataModel.Settings;
using AxoClient.Settings.Contract;

namespace AxoClient.Settings
{
    public sealed class SettingsManager : ISettingsManager
    {
        private readonly IEventHub _events;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppearance _appearance;
        private readonly IJsonStoreFactory _jsonStoreFactory;
        private readonly JsonStore<LauncherSettings> _launcher;
        private readonly JsonStore<UiState> _state;

        public LauncherSettings Current { get; private set; } = new();
        public UiState State { get; private set; } = new();

        public event Action<LauncherSettings>? Changed;

        public SettingsManager(
            AppPaths paths,
            IEventHub events,
            IJsonHelper jsonHelper,
            IAppearance appearance,
            IJsonStoreFactory jsonStoreFactory)
        {
            _events = events;
            _jsonHelper = jsonHelper;
            _appearance = appearance;
            _jsonStoreFactory = jsonStoreFactory;
            _launcher = _jsonStoreFactory.Create<LauncherSettings>(paths.Fs, paths.LauncherJson);
            _state = _jsonStoreFactory.Create<UiState>(paths.Fs, paths.StateJson);
        }

        public async Task Load()
        {
            Current = await _launcher.Load();
            await validate(Current);
            State = await _state.Load();
        }

        public async Task Save(LauncherSettings settings)
        {
            await validate(settings);
            await _launcher.Save(settings);
            Current = settings;
            Changed?.Invoke(settings);
            _events.Publish("settings.changed", settings);
        }

        public async Task Update(Func<LauncherSettings, Task> change)
        {
            var copy = (await _jsonHelper.Deserialize<LauncherSettings>(await _jsonHelper.Serialize(Current)))!;
            await change(copy);
            await Save(copy);
        }

        public async Task UpdateState(Func<UiState, Task> change)
        {
            State = await _state.Update(change);
        }

        private async Task validate(LauncherSettings settings)
        {
            settings.Defaults.MemoryMb = Math.Clamp(settings.Defaults.MemoryMb, 512, 65536);
            settings.Game.WindowSize = new Size2(Math.Clamp(settings.Game.WindowSize.W, 320, 7680), Math.Clamp(settings.Game.WindowSize.H, 240, 4320));
            if (settings.Defaults.Java != "auto" && !(settings.Defaults.Java.EndsWith("javaw.exe", StringComparison.OrdinalIgnoreCase)
                                              || settings.Defaults.Java.EndsWith("java.exe", StringComparison.OrdinalIgnoreCase)))
            {
                settings.Defaults.Java = "auto";
            }

            await _appearance.Validate(settings.Appearance);
        }
    }
}
