using Discord;
using Discord.Net;
using DiscordTranslationBot.Commands.TempReplies;
using DiscordTranslationBot.Discord.Models;
using System.Net;
using TUnit.Assertions.Enums;

namespace DiscordTranslationBot.Tests.Unit.Commands.TempReplies;

internal sealed class DeleteTempReplyHandlerTests
{
    private readonly MockLogger<DeleteTempReplyHandler> _logger;
    private readonly DeleteTempReplyHandler _sut;

    public DeleteTempReplyHandlerTests()
    {
        _logger = Mock.Logger<DeleteTempReplyHandler>();

        _sut = new DeleteTempReplyHandler(_logger);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Handle_DeleteTempReply_Success(bool hasReactionInfo, CancellationToken cancellationToken)
    {
        // Arrange
        var reply = IUserMessage.Mock();
        var channel = ITextChannel.Mock();
        var command = new DeleteTempReply
        {
            Reply = reply.Object,
            SourceMessageId = 1UL,
            ReactionInfo = hasReactionInfo
                ? new ReactionInfo
                {
                    UserId = 1,
                    Emote = IEmote.Mock().Object,
                }
                : null,
        };

        const ulong replyId = 5UL;
        const ulong channelId = 6UL;
        const ulong guildId = 7UL;

        reply.Id.Returns(replyId);
        reply.Channel.Returns(channel.Object);
        channel.Id.Returns(channelId);
        channel.GuildId.Returns(guildId);

        var sourceMessage = IUserMessage.Mock();
        if (hasReactionInfo)
        {
            sourceMessage.Id.Returns(command.SourceMessageId);
            sourceMessage.Channel.Returns(channel.Object);

            channel.GetMessageAsync(command.SourceMessageId, CacheMode.AllowDownload, Any<RequestOptions>())
                .Returns(sourceMessage.Object);
        }

        // Act
        await _sut.Handle(command, cancellationToken);

        // Assert
        reply.DeleteAsync(Any<RequestOptions>()).WasCalled(Times.Once);

        channel.GetMessageAsync(command.SourceMessageId, CacheMode.AllowDownload, Any<RequestOptions>())
            .WasCalled(Times.Exactly(hasReactionInfo ? 1 : 0));

        sourceMessage.RemoveReactionAsync(Any<IEmote>(), Any<ulong>(), Any<RequestOptions>())
            .WasCalled(Times.Exactly(hasReactionInfo ? 1 : 0));

        var expectedMessages = new List<string>
        {
            $"Deleted temp reply ID {replyId} in channel ID {channelId} and guild ID {guildId}.",
        };
        if (command.ReactionInfo is { } reactionInfo)
        {
            expectedMessages.Add(
                $"Removed temp reaction added by user ID {reactionInfo.UserId} from message ID {command.SourceMessageId} in channel ID {channelId} and guild ID {guildId}.");
        }

        var entries = _logger.Entries.Take(expectedMessages.Count);
        await Assert.That(entries.Select(entry => entry.Message))
            .IsEquivalentTo(expectedMessages, CollectionOrdering.Matching);
        await Assert.That(entries).All(entry => entry.LogLevel == LogLevel.Information);
    }

    [Test]
    public async Task Handle_DeleteTempReply_NoSourceMessageFound_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var reply = IUserMessage.Mock();
        var channel = ITextChannel.Mock();
        var command = new DeleteTempReply
        {
            Reply = reply.Object,
            SourceMessageId = 1UL,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1,
                Emote = IEmote.Mock().Object,
            },
        };

        const ulong replyId = 5UL;
        const ulong channelId = 6UL;
        const ulong guildId = 7UL;

        reply.Id.Returns(replyId);
        reply.Channel.Returns(channel.Object);
        channel.Id.Returns(channelId);
        channel.GuildId.Returns(guildId);

        channel.GetMessageAsync(command.SourceMessageId, CacheMode.AllowDownload, Any<RequestOptions>())
            .Returns((IMessage)null!);

        // Act
        await _sut.Handle(command, cancellationToken);

        // Assert
        reply.DeleteAsync(Any<RequestOptions>()).WasCalled(Times.Once);

        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Information);
        await Assert.That(_logger.Entries[0].Message)
            .IsEqualTo($"Deleted temp reply ID {replyId} in channel ID {channelId} and guild ID {guildId}.");

        channel.GetMessageAsync(command.SourceMessageId, CacheMode.AllowDownload, Any<RequestOptions>())
            .WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_DeleteTempReply_TempMessageNotFound(CancellationToken cancellationToken)
    {
        // Arrange
        var reply = IUserMessage.Mock();
        var channel = ITextChannel.Mock();
        var command = new DeleteTempReply
        {
            Reply = reply.Object,
            SourceMessageId = 1UL,
            ReactionInfo = null,
        };

        const ulong replyId = 5UL;
        const ulong channelId = 6UL;
        const ulong guildId = 7UL;

        reply.Id.Returns(replyId);
        reply.Channel.Returns(channel.Object);
        channel.Id.Returns(channelId);
        channel.GuildId.Returns(guildId);

        reply.DeleteAsync(Any<RequestOptions>())
            .Throws(
                new HttpException(
                    HttpStatusCode.NotFound,
                    IRequest.Mock().Object,
                    DiscordErrorCode.UnknownMessage));

        // Act
        await _sut.Handle(command, cancellationToken);

        // Assert
        reply.DeleteAsync(Any<RequestOptions>()).WasCalled(Times.Once);

        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Information);
        await Assert.That(_logger.Entries[0].Message)
            .IsEqualTo(
                $"Temp reply ID {replyId} in channel ID {channelId} and guild ID {guildId} was not found and likely manually deleted.");
    }

    [Test]
    public async Task Handle_DeleteCancelled_PropagatesWithoutLoggingError(CancellationToken cancellationToken)
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var reply = IUserMessage.Mock();
        reply.Channel.Returns(ITextChannel.Mock().Object);
        var command = new DeleteTempReply { Reply = reply.Object, SourceMessageId = 1UL };
        reply.DeleteAsync(Any<RequestOptions>()).Throws(new TaskCanceledException());
        await cts.CancelAsync();

        // Act & Assert
        await Assert.That(async () => await _sut.Handle(command, cts.Token)).Throws<TaskCanceledException>();
        await Assert.That(_logger.Entries).IsEmpty();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Handle_DeleteTempReply_FailedToDeleteTempMessage(bool unexpectedCancellation, CancellationToken cancellationToken)
    {
        // Arrange
        var reply = IUserMessage.Mock();
        var channel = ITextChannel.Mock();
        var command = new DeleteTempReply
        {
            Reply = reply.Object,
            SourceMessageId = 1UL,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1,
                Emote = IEmote.Mock().Object,
            },
        };

        const ulong replyId = 5UL;
        const ulong channelId = 6UL;
        const ulong guildId = 7UL;

        reply.Id.Returns(replyId);
        reply.Channel.Returns(channel.Object);
        channel.Id.Returns(channelId);
        channel.GuildId.Returns(guildId);

        var exception = unexpectedCancellation ? new TaskCanceledException() : new Exception();
        reply.DeleteAsync(Any<RequestOptions>()).Throws(exception);

        var sourceMessage = IUserMessage.Mock();
        channel.GetMessageAsync(command.SourceMessageId, CacheMode.AllowDownload, Any<RequestOptions>())
            .Returns(sourceMessage.Object);

        // Act + Assert
        await Assert.That(async () => await _sut.Handle(command, cancellationToken))
            .Throws<Exception>();

        reply.DeleteAsync(Any<RequestOptions>()).WasCalled(Times.Once);

        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Error);
        await Assert.That(_logger.Entries[0].Exception).IsEqualTo(exception);
        await Assert.That(_logger.Entries[0].Message)
            .IsEqualTo($"Failed to delete temp reply ID {replyId} in channel ID {channelId} and guild ID {guildId}.");

        channel.GetMessageAsync(Any<ulong>(), CacheMode.AllowDownload, Any<RequestOptions>()).WasNeverCalled();
    }
}
