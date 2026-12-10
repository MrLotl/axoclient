using AxoClient.Common;

namespace AxoClient.DataModel.Launch
{
    public sealed record CheckResult(
        string CheckId,
        Severity Severity,
        TextRef Message,
        IReadOnlyList<CheckAction> Actions,
        string? Key = null,
        bool CanSilence = true,
        TextRef? Detail = null)
    {
        public CheckAction? AutoFix => Severity == Severity.AutoFix ? Actions.FirstOrDefault() : null;
    }
}
