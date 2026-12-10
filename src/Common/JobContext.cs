namespace AxoClient.Common
{
    public sealed class JobContext
    {
        private readonly Action<double?, TextRef?> _update;
        private double? _progress;
        private TextRef? _status;

        public JobContext(Action<double?, TextRef?> update, CancellationToken cancellationToken)
        {
            _update = update;
            Token = cancellationToken;
        }

        internal JobContext(Job job, CancellationToken cancellationToken) : this(job.Update, cancellationToken)
        {
        }

        public JobContext(CancellationToken cancellationToken = default)
            : this((_, _) => { }, cancellationToken)
        {
        }

        public CancellationToken Token { get; }

        public void Report(double? progress, TextRef? status = null)
        {
            _progress = progress;
            _status = status ?? _status;
            _update(progress, _status);
        }

        public void Status(string code, params (string, object?)[] arguments) => Report(_progress, new TextRef(code, arguments));

        public IProgress<double> Range(double from, double to) =>
            new SyncProgress(partProgress => Report(from + (to - from) * Math.Clamp(partProgress, 0, 1)));

        public JobContext Sub(double from, double to) =>
            new((partProgress, textRef) => Report(partProgress is { } knownProgress ? from + (to - from) * Math.Clamp(knownProgress, 0, 1) : _progress, textRef), Token);

        private sealed class SyncProgress : IProgress<double>
        {
            private readonly Action<double> _report;

            public SyncProgress(Action<double> report)
            {
                _report = report;
            }

            public void Report(double value) => _report(value);
        }
    }
}
