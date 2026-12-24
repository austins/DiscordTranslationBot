using Discord;
using DiscordTranslationBot.Commands.TempReplies;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Jobs;
using Mediator;

namespace DiscordTranslationBot.Tests.Unit.Commands.TempReplies;

internal sealed class SendTempReplyHandlerTests
{
    private readonly MockLogger<SendTempReplyHandler> _logger;
    private readonly Mock<IScheduler> _scheduler;
    private readonly SendTempReplyHandler _sut;

    public SendTempReplyHandlerTests()
    {
        _scheduler = IScheduler.Mock();
        _logger = Mock.Logger<SendTempReplyHandler>();

        _sut = new SendTempReplyHandler(_scheduler.Object, _logger);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Handle_SendTempReply_Success(bool hasReaction, CancellationToken cancellationToken)
    {
        // Arrange
        var source = IUserMessage.Mock();
        var channel = IMessageChannel.Mock();
        source.Channel.Returns(channel.Object);
        var command = new SendTempReply
        {
            Text = "test",
            ReactionInfo = hasReaction
                ? new ReactionInfo
                {
                    UserId = 1,
                    Emote = IEmote.Mock().Object,
                }
                : null,
            SourceMessage = source.Object,
        };

        const ulong sourceMessageId = 100UL;
        source.Id.Returns(sourceMessageId);

        var reply = IUserMessage.Mock();
        channel.SendMessageAsync(AnyArgs()).Returns(reply.Object);

        // Act
        await _sut.Handle(command, cancellationToken);

        // Assert
        channel.SendMessageAsync(
                command.Text,
                Any<bool>(),
                Any<Embed>(),
                Any<RequestOptions>(),
                AllowedMentions.None,
                Is<MessageReference>(x => x.MessageId.Value == sourceMessageId),
                Any<MessageComponent>(),
                Any<ISticker[]>(),
                Any<Embed[]>(),
                Any<MessageFlags>(),
                Any<PollProperties>())
            .WasCalled(Times.Once);

        _scheduler.ScheduleAsync(
                Is<ICommand>(x => x is DeleteTempReply deletion &&
                    ReferenceEquals(deletion.Reply, reply.Object)
                    && deletion.SourceMessageId == sourceMessageId
                    && ReferenceEquals(deletion.ReactionInfo, command.ReactionInfo)),
                command.DeletionDelay,
                cancellationToken)
            .WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_SendCancelled_PropagatesWithoutLoggingError(CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var source = IUserMessage.Mock();
        var channel = IMessageChannel.Mock();
        source.Channel.Returns(channel.Object);
        var command = new SendTempReply { Text = "test", SourceMessage = source.Object };
        channel.SendMessageAsync(AnyArgs()).Throws(new TaskCanceledException());
        await cts.CancelAsync();

        // Act & Assert
        await Assert.That(async () => await _sut.Handle(command, cts.Token)).Throws<TaskCanceledException>();
        await Assert.That(_logger.Entries).IsEmpty();
        await Assert.That(_scheduler.Invocations).IsEmpty();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Handle_SendTempReply_FailedToSendTempMessage(bool unexpectedCancellation, CancellationToken cancellationToken)
    {
        // Arrange
        var source = IUserMessage.Mock();
        var channel = IMessageChannel.Mock();
        source.Channel.Returns(channel.Object);
        var command = new SendTempReply
        {
            Text = "test",
            ReactionInfo = null,
            SourceMessage = source.Object,
        };

        const ulong sourceMessageId = 100UL;
        source.Id.Returns(sourceMessageId);

        var exception = unexpectedCancellation ? new TaskCanceledException() : new Exception();
        channel.SendMessageAsync(AnyArgs()).Throws(exception);

        // Act + Assert
        await Assert.That(async () => await _sut.Handle(command, cancellationToken))
            .Throws<Exception>();

        channel.SendMessageAsync(AnyArgs()).WasCalled(Times.Once);

        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Error);
        await Assert.That(_logger.Entries[0].Exception).IsEqualTo(exception);
        await Assert.That(_logger.Entries[0].Message).Contains($"message ID {sourceMessageId}");

        await Assert.That(_scheduler.Invocations).IsEmpty();
    }
}
