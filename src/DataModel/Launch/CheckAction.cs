using AxoClient.Common;

namespace AxoClient.DataModel.Launch
{
    public sealed record CheckAction(string Id, TextRef Label, Func<LaunchContext, JobContext, Task> Run, bool Primary = false);
}
