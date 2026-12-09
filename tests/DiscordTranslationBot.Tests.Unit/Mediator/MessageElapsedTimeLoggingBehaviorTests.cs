using Discord;
using DiscordTranslationBot.Mediator;
using DiscordTranslationBot.Notifications.Events;
using IMessage = Mediator.IMessage;

namespace DiscordTranslationBot.Tests.Unit.Mediator;

internal sealed class MessageElapsedTimeLoggingBehaviorTests
{
    private readonly MockLogger<MessageElapsedTimeLoggingBehavior<IMessage, bool>> _logger;
    private readonly MessageElapsedTimeLoggingBehavior<IMessage, bool> _sut;

    public MessageElapsedTimeLoggingBehaviorTests()
    {
        _logger = Mock.Logger<MessageElapsedTimeLoggingBehavior<IMessage, bool>>();
        _sut = new MessageElapsedTimeLoggingBehavior<IMessage, bool>(_logger);
    }

    [Test]
    public async Task Handle_Success_Logs(CancellationToken cancellationToken)
    {
        // Arrange
        var message = IMessage.Mock().Object;

        // Act
        await _sut.Handle(message, (_, _) => ValueTask.FromResult(true), cancellationToken);

        // Assert
        await Assert.That(_logger.Entries.Count).IsEqualTo(1);

        var messageName = message.GetType().Name;

        var executedLog = _logger.Entries[0];
        await Assert.That(executedLog.LogLevel).IsEqualTo(LogLevel.Debug);
        await Assert.That(executedLog.Message).StartsWith($"Executed message '{messageName}'. Elapsed time:");
    }

    [Test]
    public async Task Handle_LogNotification_DoesNotLog(CancellationToken cancellationToken)
    {
        // Arrange
        var message = new LogNotification { LogMessage = new LogMessage(LogSeverity.Info, "source1", "message1") };

        // Act
        await _sut.Handle(message, (_, _) => ValueTask.FromResult(true), cancellationToken);

        // Assert
        await Assert.That(_logger.Entries).IsEmpty();
    }
}
