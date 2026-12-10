namespace AxoClient.DataModel.Launch
{
    public sealed class LaunchAbortedException : Exception
    {
        public LaunchAbortedException(string reason)
            : base(reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }
}
