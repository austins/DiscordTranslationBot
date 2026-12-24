using Discord;
using DiscordTranslationBot.Mediator;
using DiscordTranslationBot.Notifications.Events;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace DiscordTranslationBot.Tests.Unit.Mediator;

internal sealed class NotificationPublisherTests
{
    private readonly MockLogger<NotificationPublisher> _logger;
    private readonly NotificationPublisher _sut;

    public NotificationPublisherTests()
    {
        _logger = Mock.Logger<NotificationPublisher>();
        _sut = new NotificationPublisher(_logger);
    }

    [Test]
    public async Task Publish_ValidNotification_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var handlers = new NotificationHandlers<NotificationFake>(
            [new NotificationHandlerFake<NotificationFake>()],
            false);

        var notification = new NotificationFake { Value = 1 };

        // Act + Assert
        await Assert.That(async () => await _sut.Publish(handlers, notification, cancellationToken)).ThrowsNothing();

        var notificationName = notification.GetType().Name;

        await Assert.That(_logger.Entries.Count).IsEqualTo(1);

        var handlersExecutedLog = _logger.Entries[0];
        await Assert.That(handlersExecutedLog.LogLevel).IsEqualTo(LogLevel.Debug);
        await Assert.That(handlersExecutedLog.Message)
            .StartsWith($"Executed notification handler(s) for '{notificationName}'. Elapsed time:");
    }

    [Test]
    public async Task Publish_LogNotification_DoesNotLogPublishInfo(CancellationToken cancellationToken)
    {
        // Arrange
        var handlers = new NotificationHandlers<LogNotification>(
            [new NotificationHandlerFake<LogNotification>()],
            false);

        var notification = new LogNotification
        {
            LogMessage = new LogMessage(LogSeverity.Info, "source1", "message1", new InvalidOperationException("test")),
        };

        // Act + Assert
        await Assert.That(async () => await _sut.Publish(handlers, notification, cancellationToken)).ThrowsNothing();

        await Assert.That(_logger.Entries).IsEmpty();
    }

    [Test]
    public async Task Publish_OnlyCancellationsDuringShutdown_PropagatesCancellation(CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cts.CancelAsync();
        var notification = new NotificationFake { Value = 1 };

        var handlers = new NotificationHandlers<NotificationFake>(
            [
                new NotificationHandlerFake<NotificationFake>(new TaskCanceledException()),
                new NotificationHandlerFake<NotificationFake>(new AggregateException(new OperationCanceledException())),
            ],
            false);

        // Act & Assert
        var exception = await Assert.That(async () => await _sut.Publish(handlers, notification, cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(exception!.CancellationToken).IsEqualTo(cts.Token);
        await Assert.That(exception.InnerException).IsTypeOf<AggregateException>();
        await Assert.That(_logger.Entries).IsEmpty();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Publish_MixedFailureOrUnrequestedCancellation_PreservesAggregate(
        bool stopping,
        CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (stopping)
        {
            await cts.CancelAsync();
        }

        var notification = new NotificationFake { Value = 1 };
        var first = new TaskCanceledException();
        Exception second = stopping ? new InvalidOperationException() : new OperationCanceledException();

        var handlers = new NotificationHandlers<NotificationFake>(
            [new NotificationHandlerFake<NotificationFake>(first), new NotificationHandlerFake<NotificationFake>(second)],
            false);

        // Act & Assert
        var exception = await Assert.That(async () => await _sut.Publish(handlers, notification, cts.Token))
            .Throws<AggregateException>();

        await Assert.That(exception!.Flatten().InnerExceptions).IsEquivalentTo(new[] { first, second });
    }

    [Test]
    public async Task Publish_InvalidNotification_Throws(CancellationToken cancellationToken)
    {
        // Arrange
        var handlers = new NotificationHandlers<NotificationFake>(
            [new NotificationHandlerFake<NotificationFake>()],
            false);

        var notification = new NotificationFake { Value = null };

        // Act + Assert
        await Assert.That(async () => await _sut.Publish(handlers, notification, cancellationToken))
            .Throws<MessageValidationException>();
    }

    private sealed class NotificationFake : INotification
    {
        [Required]
        public int? Value { get; init; }
    }

    private sealed class NotificationHandlerFake<T>(Exception? error = null) : INotificationHandler<T>
        where T : INotification
    {
        public ValueTask Handle(T notification, CancellationToken cancellationToken)
        {
            return error is null ? ValueTask.CompletedTask : ValueTask.FromException(error);
        }
    }
}
