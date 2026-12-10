using AxoClient.Common;
using AxoClient.DataModel.Diagnostics;
using AxoClient.Diagnostics.Contract;

namespace AxoClient.Diagnostics
{
    public sealed class SystemDiagnostic : IDiagnosticCheck
    {
        private readonly AppPaths _paths;
        private readonly ISystemInfo _systemInfo;
        private readonly ITextHelper _textHelper;

        public SystemDiagnostic(AppPaths paths, ISystemInfo systemInfo, ITextHelper textHelper)
        {
            _paths = paths;
            _systemInfo = systemInfo;
            _textHelper = textHelper;
        }

        public string Area => "system";

        public async Task<IReadOnlyList<DiagnosticItem>> Run(CancellationToken cancellationToken)
        {
            var (total, free) = _systemInfo.Memory();
            var disk = await _systemInfo.FreeDiskBytes(_paths.Root);
            var items = new List<DiagnosticItem>
            {
                new(Area, DiagnosticStatus.Ok, new TextRef("diagnostics.windows", ("version", Environment.OSVersion.Version.ToString()))),
                new(Area, total < 4096 ? DiagnosticStatus.Warning : DiagnosticStatus.Ok,
                    new TextRef("diagnostics.ram", ("totalMb", total), ("freeMb", free)),
                    Solution: total < 4096 ? new TextRef("diagnostics.ram.solution") : null),
                new(Area, disk < 5L * 1024 * 1024 * 1024 ? DiagnosticStatus.Warning : DiagnosticStatus.Ok,
                    new TextRef("diagnostics.disk", ("freeGb", disk / 1024 / 1024 / 1024)),
                    Solution: disk < 5L * 1024 * 1024 * 1024 ? new TextRef("diagnostics.disk.solution") : null)
            };
            foreach (var (name, version) in await _systemInfo.GraphicsCards())
            {
                items.Add(new DiagnosticItem(Area, DiagnosticStatus.Ok, new TextRef("diagnostics.gpu", ("name", await _textHelper.Clean(name, 80)), ("driver", await _textHelper.Clean(version, 40)))));
            }

            return items;
        }
    }
}
