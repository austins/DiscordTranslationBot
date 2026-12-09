using Discord;
using DiscordTranslationBot.Commands.TempReplies;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Extensions;

namespace DiscordTranslationBot.Tests.Unit.Commands.TempReplies;

internal sealed class DeleteTempReplyTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Valid_ValidatesWithoutErrors(bool hasReactionInfo)
    {
        // Arrange
        var command = new DeleteTempReply
        {
            Reply = IUserMessage.Mock(),
            SourceMessageId = 1UL,
            ReactionInfo = hasReactionInfo
                ? new ReactionInfo
                {
                    UserId = 1,
                    Emote = IEmote.Mock(),
                }
                : null,
        };

        // Act
        var isValid = command.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsTrue();
        await Assert.That(validationResults).IsEmpty();
    }

    [Test]
    public async Task Invalid_Reply_HasValidationError()
    {
        // Arrange
        var command = new DeleteTempReply
        {
            Reply = null!,
            SourceMessageId = 1UL,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1,
                Emote = IEmote.Mock(),
            },
        };

        // Act
        var isValid = command.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults).HasSingleItem();
        await Assert.That(validationResults[0].MemberNames).HasSingleItem().Item.IsEqualTo(nameof(command.Reply));
    }
}
