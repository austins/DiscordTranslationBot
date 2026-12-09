using Discord;
using DiscordTranslationBot.Commands.TempReplies;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Extensions;
using System.Globalization;

namespace DiscordTranslationBot.Tests.Unit.Commands.TempReplies;

internal sealed class SendTempReplyTests
{
    [Test]
    [Arguments("00:00:01")]
    [Arguments("00:00:10")]
    [Arguments("00:00:30.678")]
    [Arguments("00:01:00")]
    [Arguments("00:01:30")]
    public async Task Valid_ValidatesWithoutErrors(string deletionDelay)
    {
        // Arrange
        var command = new SendTempReply
        {
            Text = "test",
            ReactionInfo = new ReactionInfo
            {
                UserId = 1,
                Emote = IEmote.Mock(),
            },
            SourceMessage = IUserMessage.Mock(),
            DeletionDelay = TimeSpan.Parse(deletionDelay, CultureInfo.InvariantCulture),
        };

        // Act
        var isValid = command.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsTrue();
        await Assert.That(validationResults).IsEmpty();
    }

    [Test]
    public async Task Invalid_SourceMessage_HasValidationError()
    {
        // Arrange
        var command = new SendTempReply
        {
            Text = "test",
            SourceMessage = null!,
        };

        // Act
        var isValid = command.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults).HasSingleItem();
        await Assert.That(validationResults[0].MemberNames).HasSingleItem().Item.IsEqualTo(nameof(command.SourceMessage));
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task Invalid_Text_HasValidationError(string? text)
    {
        // Arrange
        var command = new SendTempReply
        {
            Text = text!,
            ReactionInfo = null,
            SourceMessage = IUserMessage.Mock(),
        };

        // Act
        var isValid = command.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults).HasSingleItem();
        await Assert.That(validationResults[0].MemberNames).HasSingleItem().Item.IsEqualTo(nameof(command.Text));
    }

    [Test]
    [Arguments("00:00:00")] // 0 seconds
    [Arguments("00:00:00.5")] // 0.5 seconds
    [Arguments("00:01:30.1")] // 1 minute 30.1 seconds
    public async Task Invalid_DeletionDelay_HasValidationError(string deletionDelay)
    {
        // Arrange
        var command = new SendTempReply
        {
            Text = "test",
            ReactionInfo = new ReactionInfo
            {
                UserId = 1,
                Emote = IEmote.Mock(),
            },
            SourceMessage = IUserMessage.Mock(),
            DeletionDelay = TimeSpan.Parse(deletionDelay, CultureInfo.InvariantCulture),
        };

        // Act
        var isValid = command.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults).HasSingleItem();
        await Assert.That(validationResults[0].MemberNames).HasSingleItem().Item.IsEqualTo(nameof(command.DeletionDelay));
    }
}
