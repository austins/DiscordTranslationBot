using Discord;
using DiscordTranslationBot.Discord;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Telemetry;
using Mediator;
using Microsoft.Extensions.Hosting;
using System.Diagnostics;

namespace DiscordTranslationBot.Tests.Unit.Discord;

internal sealed class DiscordNotificationDispatcherTests : IDisposable
{
    private readonly IPublisherMock _publisher = IPublisher.Mock();
    private readonly MockLogger<DiscordNotificationDispatcher> _logger = Mock.Logger<DiscordNotificationDispatcher>();
    private readonly Instrumentation _instrumentation;
    private readonly ActivityListener _listener;
    private readonly DiscordNotificationDispatcher _sut;
    private readonly TaskCompletionSource<Activity> _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public DiscordNotificationDispatcherTests()
    {
        var environment = IHostEnvironment.Mock();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment.Object);
        _sut = new DiscordNotificationDispatcher(_publisher.Object, _logger, _instrumentation);

        _listener = new ActivityListener
        {
            ShouldListenTo = source => ReferenceEquals(source, _instrumentation.ActivitySource),
            Sample = (ref _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => _stopped.TrySetResult(activity),
        };

        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _instrumentation.Dispose();
    }

    [Test]
    public async Task DispatchAsync_Ready_PublishesNotification(CancellationToken cancellationToken)
    {
        // Arrange
        var notification = new ReadyNotification();

        // Act
        await _sut.DispatchAsync(notification, cancellationToken);
        var activity = await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        // Assert
        _publisher.Publish<INotification>(IsSameAs(notification), cancellationToken).WasCalled(Times.Once);
        await Assert.That(_logger.Entries).IsEmpty();
        await Assert.That(activity.OperationName).IsEqualTo("DiscordEventListener.PublishInBackgroundAsync: {notificationName}");
        await Assert.That(activity.GetTagItem("notificationName")).IsEqualTo(nameof(ReadyNotification));
    }

    [Test]
    public async Task DispatchAsync_PendingFactory_ReturnsBeforePublishing(CancellationToken cancellationToken)
    {
        // Arrange
        var pending = new TaskCompletionSource<INotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        var notification = new ReadyNotification();

        // Act
        var dispatch = _sut.DispatchAsync(() => new ValueTask<INotification>(pending.Task), cancellationToken);
        var returnedImmediately = dispatch.IsCompletedSuccessfully;
        pending.SetResult(notification);
        await dispatch;
        await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        // Assert
        await Assert.That(returnedImmediately).IsTrue();
        _publisher.Publish<INotification>(IsSameAs(notification), cancellationToken).WasCalled(Times.Once);
    }

    [Test]
    public async Task PublishInBackgroundAsync_AlreadyCancelled_SkipsFactory(CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cts.CancelAsync();
        var called = false;

        // Act & Assert
        await Assert.That(() => _sut.PublishInBackgroundAsync(
                () =>
                {
                    called = true;

                    return ValueTask.FromResult<INotification>(new ReadyNotification());
                },
                cts.Token))
            .Throws<TaskCanceledException>();

        await Assert.That(called).IsFalse();
        await Assert.That(_logger.Entries).IsEmpty();
    }

    [Test]
    public async Task PublishInBackgroundAsync_FactoryFails_LogsErrorWithoutPublishing(CancellationToken cancellationToken)
    {
        // Arrange
        var error = new InvalidOperationException();

        // Act
        await _sut.PublishInBackgroundAsync(() => throw error, cancellationToken);

        // Assert
        await Assert.That(_publisher.Invocations).IsEmpty();
        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Error);
        await Assert.That(_logger.Entries[0].Exception).IsSameReferenceAs(error);
    }

    [Test]
    public async Task PublishInBackgroundAsync_LogNotification_SkipsTraceAndScope(CancellationToken cancellationToken)
    {
        // Arrange
        var notification = new LogNotification { LogMessage = new LogMessage(LogSeverity.Info, "Gateway", "Ready") };

        // Act
        await _sut.PublishInBackgroundAsync(() => ValueTask.FromResult<INotification>(notification), cancellationToken);

        // Assert
        _publisher.Publish<INotification>(IsSameAs(notification), cancellationToken).WasCalled(Times.Once);
        await Assert.That(_stopped.Task.IsCompleted).IsFalse();
        await Assert.That(_logger.Scopes).IsEmpty();
    }

    [Test]
    public async Task PublishInBackgroundAsync_Reaction_ScopesGuildChannelAndUserIds(CancellationToken cancellationToken)
    {
        // Arrange
        var channel = ITextChannel.Mock();
        channel.GuildId.Returns(1UL);
        channel.Id.Returns(2UL);

        var notification = new ReactionAddedNotification
        {
            Channel = channel.Object,
            Message = IUserMessage.Mock().Object,
            ReactionInfo = new ReactionInfo { UserId = 3UL, Emote = IEmote.Mock().Object },
        };

        // Act
        await _sut.PublishInBackgroundAsync(() => ValueTask.FromResult<INotification>(notification), cancellationToken);

        // Assert
        await Assert.That(_logger.Scopes).HasSingleItem();
        var scope = await Assert.That(_logger.Scopes[0]).IsTypeOf<Dictionary<string, object>>();

        await Assert.That(scope).IsEquivalentTo(new Dictionary<string, object>
        {
            ["trace.guildId"] = 1UL,
            ["trace.channelId"] = 2UL,
            ["trace.userId"] = 3UL,
        });
    }

    [Test]
    public async Task PublishInBackgroundAsync_CancelledDuringShutdown_LogsInformationWithoutTraceError(
        CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _publisher.Publish<INotification>(Any(), cts.Token).Throws(new TaskCanceledException());

        // Act
        await _sut.PublishInBackgroundAsync(
            async () =>
            {
                await cts.CancelAsync();

                return new ReadyNotification();
            },
            cts.Token);

        // Assert
        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Information);
        var activity = await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(activity.Status).IsEqualTo(ActivityStatusCode.Unset);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PublishInBackgroundAsync_FailureOrUnexpectedCancellation_LogsAndTracesError(
        bool stopping,
        CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Exception error = stopping ? new InvalidOperationException() : new TaskCanceledException();
        _publisher.Publish<INotification>(Any(), cts.Token).Throws(error);

        // Act
        await _sut.PublishInBackgroundAsync(
            async () =>
            {
                if (stopping)
                {
                    await cts.CancelAsync();
                }

                return new ReadyNotification();
            },
            cts.Token);

        // Assert
        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Error);
        await Assert.That(_logger.Entries[0].Exception).IsSameReferenceAs(error);
        var activity = await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(activity.Status).IsEqualTo(ActivityStatusCode.Error);
        await Assert.That(activity.Events).HasSingleItem(e => e.Name == "exception");
    }
}
