using Discord;
using DiscordTranslationBot.Extensions;
using DiscordTranslationBot.Notifications.Events;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Events;

internal sealed class MessageCommandExecutedNotificationTests
{
    [Test]
    public async Task Valid_Validates_WithNoErrors()
    {
        // Arrange
        var notification = new MessageCommandExecutedNotification
        {
            Interaction = IMessageCommandInteraction.Mock(),
        };

        // Act
        var isValid = notification.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsTrue();
        await Assert.That(validationResults).IsEmpty();
    }

    [Test]
    public async Task Invalid_Interaction_Validates_WithErrors()
    {
        // Arrange
        var notification = new MessageCommandExecutedNotification { Interaction = null! };

        // Act
        var isValid = notification.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults).HasSingleItem();
        await Assert.That(validationResults[0].MemberNames).HasSingleItem().Item.IsEqualTo(nameof(notification.Interaction));
    }
}
