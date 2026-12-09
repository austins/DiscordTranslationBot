using DiscordTranslationBot.Discord;
using DiscordTranslationBot.Extensions;

namespace DiscordTranslationBot.Tests.Unit.Discord;

internal sealed class DiscordOptionsTests
{
    [Test]
    public async Task Valid_Options_ValidatesWithoutErrors()
    {
        // Arrange
        var options = new DiscordOptions { BotToken = "token" };

        // Act
        var isValid = options.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsTrue();
        await Assert.That(validationResults).IsEmpty();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task Invalid_BotToken_HasValidationError(string? botToken)
    {
        // Arrange
        var options = new DiscordOptions { BotToken = botToken! };

        // Act
        var isValid = options.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults).HasSingleItem();
        await Assert.That(validationResults[0].MemberNames).HasSingleItem().Item.IsEqualTo(nameof(options.BotToken));
    }
}
