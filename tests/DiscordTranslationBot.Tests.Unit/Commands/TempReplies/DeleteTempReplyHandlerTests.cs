using Discord;
using Discord.Net;
using DiscordTranslationBot.Commands.TempReplies;
using DiscordTranslationBot.Discord.Models;
using System.Net;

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

        var deletedTempReplyLogEntry = _logger.Entries[0];
        await Assert.That(deletedTempReplyLogEntry.LogLevel).IsEqualTo(LogLevel.Information);
        await Assert.That(deletedTempReplyLogEntry.Message)
            .IsEqualTo($"Deleted temp reply ID {replyId} in channel ID {channelId} and guild ID {guildId}.");

        channel.GetMessageAsync(command.SourceMessageId, CacheMode.AllowDownload, Any<RequestOptions>())
            .WasCalled(Times.Exactly(hasReactionInfo ? 1 : 0));

        sourceMessage.RemoveReactionAsync(Any<IEmote>(), Any<ulong>(), Any<RequestOptions>())
            .WasCalled(Times.Exactly(hasReactionInfo ? 1 : 0));

        if (hasReactionInfo)
        {
            var removedTempReactionLogEntry = _logger.Entries[1];
            await Assert.That(removedTempReactionLogEntry.LogLevel).IsEqualTo(LogLevel.Information);
            await Assert.That(removedTempReactionLogEntry.Message)
                .IsEqualTo(
                    $"Removed temp reaction added by user ID {command.ReactionInfo!.UserId} from message ID {command.SourceMessageId} in channel ID {channelId} and guild ID {guildId}.");
        }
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
    public async Task Handle_DeleteTempReply_FailedToDeleteTempMessage(CancellationToken cancellationToken)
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

        var exception = new Exception();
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
