using AxoClient.Common;

namespace AxoClient.DataModel.Diagnostics
{
    public sealed record DiagnosticItem(string Area, DiagnosticStatus Status, TextRef Title, TextRef? Detail = null, TextRef? Solution = null);
}
