using AxoClient.Common;
using AxoClient.DataModel.Diagnostics;
using AxoClient.Diagnostics.Contract;

namespace AxoClient.Diagnostics
{
    public sealed class DiagnosticsManager : IDiagnosticsManager
    {
        private readonly IEnumerable<IDiagnosticCheck> _checks;
        private readonly IExceptionHelper _exceptionHelper;

        public DiagnosticsManager(
            IEnumerable<IDiagnosticCheck> checks,
            IExceptionHelper exceptionHelper)
        {
            _checks = checks;
            _exceptionHelper = exceptionHelper;
        }

        public async Task<IReadOnlyList<DiagnosticItem>> Run(JobContext job)
        {
            var list = _checks.ToList();
            var results = new List<DiagnosticItem>();
            for (var index = 0; index < list.Count; index++)
            {
                await job.Report((double)index / list.Count, new TextRef("diagnostics.running", ("area", list[index].Area)));
                try
                {
                    results.AddRange(await list[index].Run(job.Token));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    results.Add(new DiagnosticItem(list[index].Area, DiagnosticStatus.Error, new TextRef("diagnostics.checkFailed"),
                        _exceptionHelper.Describe(exception)));
                }
            }
            await job.Report(1);
            return results;
        }
    }
}
