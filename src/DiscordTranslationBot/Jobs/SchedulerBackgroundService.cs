using DiscordTranslationBot.Telemetry;
using System.Diagnostics;

namespace DiscordTranslationBot.Jobs;

internal sealed partial class SchedulerBackgroundService : BackgroundService
{
    private const int MaxJobsPerTick = 10;

    /// <summary>
    /// Interval for getting and executing the next task in order to reduce overloading resources and deadlocking.
    /// </summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(1250);

    private readonly IScheduler _scheduler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SchedulerBackgroundService> _logger;
    private readonly Log _log;
    private readonly ActivitySource _activitySource;

    /// <summary>
    /// Initializes a new instance of the <see cref="SchedulerBackgroundService" /> class.
    /// </summary>
    /// <param name="scheduler">Supplies jobs that are due to run.</param>
    /// <param name="timeProvider">Drives the scheduler's periodic timer.</param>
    /// <param name="logger">Logs scheduler activity and job outcomes.</param>
    /// <param name="instrumentation">Provides the activity source for job traces.</param>
    public SchedulerBackgroundService(
        IScheduler scheduler,
        TimeProvider timeProvider,
        ILogger<SchedulerBackgroundService> logger,
        Instrumentation instrumentation)
    {
        _scheduler = scheduler;
        _timeProvider = timeProvider;
        _logger = logger;
        _log = new Log(logger);
        _activitySource = instrumentation.ActivitySource;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.Started();

        using var timer = new PeriodicTimer(Interval, _timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    for (var i = 0; i < MaxJobsPerTick; i++)
                    {
                        var job = await _scheduler.GetNextJobDueAsync(stoppingToken);
                        if (job is null)
                        {
                            break;
                        }

                        // Start a trace scope for this job execution.
                        using var traceActivity = _activitySource.StartActivity(
                            $"{nameof(SchedulerBackgroundService)}.{nameof(ExecuteAsync)}: {{commandName}}");

                        traceActivity?.SetTag("commandName", job.CommandName);

                        using var traceLogScope = _logger.BeginScope(
                            new Dictionary<string, object>
                            {
                                [$"{TelemetryConstants.TraceStatePrefix}jobId"] = job.Id,
                            });

                        try
                        {
                            _log.TaskExecuting(job.Id, job.CommandName);
                            await job.Action(stoppingToken);
                            _log.TaskExecuted(job.Id, job.CommandName);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                        {
                            _log.TaskFailed(ex, job.Id);
                        }
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // An unhandled exception here would stop the host.
                    _log.TickFailed(ex);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _log.Stopped(_scheduler.Count);
        }
    }

    private sealed partial class Log(ILogger logger)
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Started scheduler background service.")]
        public partial void Started();

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Stopped scheduler background service with {remainingTasks} remaining task(s) in the queue.")]
        public partial void Stopped(int remainingTasks);

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Executing scheduled task with ID {jobId} for command '{commandName}'...")]
        public partial void TaskExecuting(Guid jobId, string commandName);

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Successfully executed scheduled task with ID {jobId} for command '{commandName}'.")]
        public partial void TaskExecuted(Guid jobId, string commandName);

        [LoggerMessage(Level = LogLevel.Error, Message = "Failed to execute scheduled task ID {jobId}.")]
        public partial void TaskFailed(Exception ex, Guid jobId);

        [LoggerMessage(Level = LogLevel.Error, Message = "Failed to process the scheduler tick.")]
        public partial void TickFailed(Exception ex);
    }
}
