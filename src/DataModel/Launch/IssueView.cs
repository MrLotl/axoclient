using AxoClient.Common;

namespace AxoClient.DataModel.Launch
{
    public sealed record IssueView(string Id, Severity Severity, TextRef Message, TextRef? Detail, IReadOnlyList<ActionView> Actions, bool CanSilence,
        bool CanStartAnyway = true);
}
