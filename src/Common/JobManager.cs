using System.Collections.Concurrent;

namespace AxoClient.Common
{
    public sealed class JobManager : IJobManager
    {
        private readonly IEventHub _events;
        private readonly IAppLog _appLog;
        private readonly IExceptionHelper _exceptionHelper;
        private readonly ConcurrentDictionary<string, Job> _jobs = new();

        public JobManager(IEventHub events, IAppLog appLog, IExceptionHelper exceptionHelper)
        {
            _events = events;
            _appLog = appLog;
            _exceptionHelper = exceptionHelper;
        }

        public IReadOnlyList<JobInfo> Active => _jobs.Values.Where(value => value.State == JobState.Running).Select(value => value.ToInfo()).ToList();

        public Task<bool> IsRunning(string kind, string? subject = null) =>
            Task.FromResult(_jobs.Values.Any(value => value.State == JobState.Running && value.Kind == kind && (subject == null || value.Subject == subject)));

        public async Task<T> Run<T>(string kind, TextRef title, Func<JobContext, Task<T>> work, string? subject = null,
            CancellationToken outer = default)
        {
            var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
            var job = new Job(Guid.NewGuid().ToString("N")[..12], kind, title, subject, cts, publish);
            _jobs[job.Id] = job;
            await publish(job);
            return await execute(job, work);
        }

        public Task Run(string kind, TextRef title, Func<JobContext, Task> work, string? subject = null,
            CancellationToken outer = default) =>
            Run<bool>(kind, title, async context =>
            {
                await work(context);
                return true;
            }, subject, outer);

        public async Task<bool> Cancel(string jobId)
        {
            if (!_jobs.TryGetValue(jobId, out var job) || job.State != JobState.Running)
            {
                return false;
            }

            await job.Cts.CancelAsync();
            return true;
        }

        private async Task<T> execute<T>(Job job, Func<JobContext, Task<T>> work)
        {
            try
            {
                var result = await Task.Run(() => work(new JobContext(job, job.Cts.Token)), job.Cts.Token);
                job.State = JobState.Succeeded;
                return result;
            }
            catch (OperationCanceledException) when (job.Cts.IsCancellationRequested)
            {
                job.State = JobState.Cancelled;
                throw;
            }
            catch (Exception exception)
            {
                job.State = JobState.Failed;
                job.Error = await _exceptionHelper.Describe(exception);
                if (exception is not AxoException)
                {
                    _appLog.Error($"Job {job.Kind} fehlgeschlagen", exception);
                }

                throw;
            }
            finally
            {
                await publish(job);
                job.Cts.Dispose();
                _ = Task.Delay(TimeSpan.FromMinutes(2)).ContinueWith(_ => _jobs.TryRemove(job.Id, out var _),
                    TaskScheduler.Default);
            }
        }

        private Task publish(Job job)
        {
            _events.Publish("job.changed", job.ToInfo());
            return Task.CompletedTask;
        }
    }
}
