using Discord;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Extensions;
using DiscordTranslationBot.Notifications.Events;
using Emoji = NeoSmart.Unicode.Emoji;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Events;

internal sealed class ReactionAddedNotificationTests
{
    [Test]
    public async Task Valid_Validates_WithNoErrors()
    {
        // Arrange
        var notification = new ReactionAddedNotification
        {
            Message = IUserMessage.Mock(),
            Channel = IMessageChannel.Mock(),
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = new global::Discord.Emoji(Emoji.FlagUnitedStates.ToString()),
            },
        };

        // Act
        var isValid = notification.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsTrue();
        await Assert.That(validationResults).IsEmpty();
    }

    [Test]
    public async Task Invalid_Validates_WithErrors()
    {
        // Arrange
        var notification = new ReactionAddedNotification
        {
            Message = null!,
            Channel = null!,
            ReactionInfo = null!,
        };

        // Act
        var isValid = notification.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults)
            .HasSingleItem(x => x.MemberNames.All(y => y == nameof(notification.Message)))
            .And.HasSingleItem(x => x.MemberNames.All(y => y == nameof(notification.Channel)))
            .And.HasSingleItem(x => x.MemberNames.All(y => y == nameof(notification.ReactionInfo)))
            .And.Count().IsEqualTo(3);
    }
}
