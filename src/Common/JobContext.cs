namespace AxoClient.Common
{
    public sealed class JobContext
    {
        private readonly Func<double?, TextRef?, Task> _update;
        private double? _progress;
        private TextRef? _status;

        public JobContext(Func<double?, TextRef?, Task> update, CancellationToken cancellationToken)
        {
            _update = update;
            Token = cancellationToken;
        }

        internal JobContext(Job job, CancellationToken cancellationToken) : this(job.Update, cancellationToken)
        {
        }

        public JobContext(CancellationToken cancellationToken = default)
            : this((_, _) => { return Task.CompletedTask; }, cancellationToken)
        {
        }

        public CancellationToken Token { get; }

        public async Task Report(double? progress, TextRef? status = null)
        {
            _progress = progress;
            _status = status ?? _status;
            await _update(progress, _status);
        }

        public async Task Status(string code, params (string, object?)[] arguments) => await Report(_progress, new TextRef(code, arguments));

        public Task<IProgress<double>> Range(double from, double to) =>
            Task.FromResult<IProgress<double>>(new SyncProgress(async partProgress => await Report(from + (to - from) * Math.Clamp(partProgress, 0, 1))));

        public JobContext Sub(double from, double to) =>
            new(async (partProgress, textRef) => await Report(partProgress is { } knownProgress ? from + (to - from) * Math.Clamp(knownProgress, 0, 1) : _progress, textRef), Token);

        private sealed class SyncProgress : IProgress<double>
        {
            private readonly Func<double, Task> _report;

            public SyncProgress(Func<double, Task> report)
            {
                _report = report;
            }

            public void Report(double value) => _ = _report(value);
        }
    }
}
