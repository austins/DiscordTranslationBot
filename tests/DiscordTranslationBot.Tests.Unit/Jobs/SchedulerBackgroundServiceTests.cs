using DiscordTranslationBot.Jobs;
using DiscordTranslationBot.Telemetry;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace DiscordTranslationBot.Tests.Unit.Jobs;

internal sealed class SchedulerBackgroundServiceTests : IDisposable
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(10);
    private readonly SchedulerTimeProvider _timeProvider = new();
    private readonly ISchedulerMock _scheduler = IScheduler.Mock();
    private readonly MockLogger<SchedulerBackgroundService> _logger = Mock.Logger<SchedulerBackgroundService>();
    private readonly Instrumentation _instrumentation;
    private readonly SchedulerBackgroundService _sut;

    public SchedulerBackgroundServiceTests()
    {
        var environment = IHostEnvironment.Mock();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment.Object);
        _sut = new SchedulerBackgroundService(_scheduler.Object, _timeProvider, _logger, _instrumentation);
    }

    public void Dispose()
    {
        _sut.Dispose();
        _instrumentation.Dispose();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExecuteAsync_JobFails_LogsErrorAndExecutesNextJob(
        bool unexpectedCancellation,
        CancellationToken cancellationToken)
    {
        // Arrange
        Exception error = unexpectedCancellation ? new TaskCanceledException() : new InvalidOperationException();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var failedJob = new ScheduledJob
        {
            CommandName = "Fail",
            ExecuteAt = DateTimeOffset.MinValue,
            Action = _ => ValueTask.FromException(error),
        };

        var successfulJob = CreateJob(completed);
        var jobs = new Queue<ScheduledJob>([failedJob, successfulJob]);

        _scheduler
            .GetNextJobDueAsync(Any<CancellationToken>())
            .Returns(() => jobs.TryDequeue(out var job) ? job : null);

        // Act
        await _sut.StartAsync(cancellationToken);
        await _timeProvider.AdvanceTickAsync(cancellationToken);
        await completed.Task.WaitAsync(WaitTimeout, cancellationToken);
        await _sut.StopAsync(cancellationToken);

        // Assert
        await Assert
            .That(_logger.Entries)
            .HasSingleItem(entry =>
                entry.LogLevel == LogLevel.Error
                && entry.Exception == error
                && entry.Message.Contains(failedJob.Id.ToString(), StringComparison.Ordinal));

        await Assert
            .That(_logger.Entries)
            .HasSingleItem(entry => entry.Message.StartsWith(
                $"Successfully executed scheduled task with ID {successfulJob.Id}",
                StringComparison.Ordinal));
    }

    [Test]
    public async Task ExecuteAsync_DequeueFails_LogsErrorAndRunsNextTick(CancellationToken cancellationToken)
    {
        // Arrange
        var error = new InvalidOperationException();
        var firstAttempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = CreateJob(completed);
        var attempts = 0;

        _scheduler
            .GetNextJobDueAsync(Any<CancellationToken>())
            .Returns(() =>
            {
                if (++attempts == 1)
                {
                    firstAttempt.SetResult();
                    throw error;
                }

                return attempts == 2 ? job : null;
            });

        // Act
        await _sut.StartAsync(cancellationToken);
        await _timeProvider.AdvanceTickAsync(cancellationToken);
        await firstAttempt.Task.WaitAsync(WaitTimeout, cancellationToken);
        await _timeProvider.AdvanceTickAsync(cancellationToken);
        await completed.Task.WaitAsync(WaitTimeout, cancellationToken);
        await _sut.StopAsync(cancellationToken);

        // Assert
        await Assert
            .That(_logger.Entries)
            .HasSingleItem(entry => entry.LogLevel == LogLevel.Error && entry.Exception == error);
    }

    [Test]
    public async Task StopAsync_JobInProgress_StopsWithoutLoggingFailure(CancellationToken cancellationToken)
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var job = new ScheduledJob
        {
            CommandName = "Test",
            ExecuteAt = DateTimeOffset.MinValue,
            Action = async token =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            },
        };

        _scheduler.GetNextJobDueAsync(Any<CancellationToken>()).Returns(job);
        await _sut.StartAsync(cancellationToken);
        await _timeProvider.AdvanceTickAsync(cancellationToken);
        await started.Task.WaitAsync(WaitTimeout, cancellationToken);

        // Act
        await _sut.StopAsync(cancellationToken);

        // Assert
        await Assert.That(_logger.Entries).All(entry => entry.LogLevel == LogLevel.Information);
        await Assert.That(_logger.Entries[^1].Message).StartsWith("Stopped scheduler background service");
    }

    private static ScheduledJob CreateJob(TaskCompletionSource completed)
    {
        return new ScheduledJob
        {
            CommandName = "Test",
            ExecuteAt = DateTimeOffset.MinValue,
            Action = _ =>
            {
                completed.SetResult();

                return ValueTask.CompletedTask;
            },
        };
    }

    private sealed class SchedulerTimeProvider : FakeTimeProvider
    {
        // BackgroundService.StartAsync can return before the periodic timer is registered.
        private readonly TaskCompletionSource<TimeSpan> _period = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _period.SetResult(period);

            return timer;
        }

        public async Task AdvanceTickAsync(CancellationToken cancellationToken)
        {
            var period = await _period.Task.WaitAsync(WaitTimeout, cancellationToken);
            Advance(period);
        }
    }
}
