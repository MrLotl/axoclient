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

        public Task<IReadOnlyList<DiagnosticItem>> Run(CancellationToken cancellationToken)
        {
            var (total, free) = _systemInfo.Memory();
            var disk = _systemInfo.FreeDiskBytes(_paths.Root);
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
            foreach (var (name, version) in _systemInfo.GraphicsCards())
            {
                items.Add(new DiagnosticItem(Area, DiagnosticStatus.Ok, new TextRef("diagnostics.gpu", ("name", _textHelper.Clean(name, 80)), ("driver", _textHelper.Clean(version, 40)))));
            }

            return Task.FromResult<IReadOnlyList<DiagnosticItem>>(items);
        }
    }
}
