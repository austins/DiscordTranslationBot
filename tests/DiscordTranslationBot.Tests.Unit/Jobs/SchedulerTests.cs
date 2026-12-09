using DiscordTranslationBot.Jobs;
using Mediator;
using Microsoft.Extensions.Time.Testing;

namespace DiscordTranslationBot.Tests.Unit.Jobs;

internal sealed class SchedulerTests
{
    private readonly Scheduler _sut;
    private readonly FakeTimeProvider _timeProvider = new();

    public SchedulerTests()
    {
        _sut = new Scheduler(ISender.Mock().Object, _timeProvider, Mock.Logger<Scheduler>());
    }

    [Test]
    public async Task ScheduleAsync_CommandWithExecuteAt_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var command = ICommand.Mock().Object;
        var executeAt = _timeProvider.GetUtcNow().AddDays(2);

        // Act
        await _sut.ScheduleAsync(command, executeAt, cancellationToken);

        // Assert
        await Assert.That(_sut.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task ScheduleAsync_CommandWithExecuteAt_ThrowsIfInvalidTime(int seconds, CancellationToken cancellationToken)
    {
        // Arrange
        var command = ICommand.Mock().Object;
        var executeAt = _timeProvider.GetUtcNow().AddSeconds(seconds);

        // Act + Assert
        await Assert.That(async () => await _sut.ScheduleAsync(command, executeAt, cancellationToken))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ScheduleAsync_CommandWithExecutionDelay_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var command = ICommand.Mock().Object;
        var executionDelay = TimeSpan.FromHours(2);

        // Act
        await _sut.ScheduleAsync(command, executionDelay, cancellationToken);

        // Assert
        await Assert.That(_sut.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task ScheduleAsync_CommandWithExecutionDelay_ThrowsIfInvalidTime(int seconds, CancellationToken cancellationToken)
    {
        // Arrange
        var command = ICommand.Mock().Object;
        var executeAt = TimeSpan.FromSeconds(seconds);

        // Act + Assert
        await Assert.That(async () => await _sut.ScheduleAsync(command, executeAt, cancellationToken))
            .Throws<InvalidOperationException>();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetNextJobDueAsync_Success(bool hasTaskScheduled, CancellationToken cancellationToken)
    {
        // Arrange
        var executeAt1 = _timeProvider.GetUtcNow().AddDays(2);
        var executeAt2 = _timeProvider.GetUtcNow().AddDays(3);

        if (hasTaskScheduled)
        {
            var command1 = ICommand.Mock().Object;
            await _sut.ScheduleAsync(command1, executeAt1, cancellationToken);

            var command2 = ICommand.Mock().Object;
            await _sut.ScheduleAsync(command2, executeAt2, cancellationToken);
        }

        _timeProvider.Advance(TimeSpan.FromDays(3));
        var countBeforeGet = _sut.Count;

        // Act
        var job1 = await _sut.GetNextJobDueAsync(cancellationToken);
        var job2 = await _sut.GetNextJobDueAsync(cancellationToken);

        // Assert
        if (hasTaskScheduled)
        {
            await Assert.That(job1).IsNotNull();
            await Assert.That(job1!.ExecuteAt).IsEqualTo(executeAt1);

            await Assert.That(job2).IsNotNull();
            await Assert.That(job2!.ExecuteAt).IsEqualTo(executeAt2);

            await Assert.That(countBeforeGet).IsEqualTo(2);
        }
        else
        {
            await Assert.That(job1).IsNull();
            await Assert.That(job2).IsNull();

            await Assert.That(countBeforeGet).IsEqualTo(0);
        }

        await Assert.That(_sut.Count).IsEqualTo(0);
    }
}
