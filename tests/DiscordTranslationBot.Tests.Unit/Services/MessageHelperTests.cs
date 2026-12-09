using Discord;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;

namespace DiscordTranslationBot.Tests.Unit.Services;

internal sealed class MessageHelperTests
{
    private const string MessageJumpUrl = "https://discord.com/channels/4/3/1";

    private readonly MessageHelper _sut = new();

    [Test]
    [Arguments(null, null)]
    [Arguments(1UL, null)]
    [Arguments(1UL, "en-US")]
    public async Task BuildTranslationReplyWithReference_ReturnsExpected(
        ulong? interactionUserId,
        string? detectedLanguageCode)
    {
        // Arrange
        var message = IMessage.Mock();
        message.Id.Returns(1UL);
        const ulong authorId = 2UL;
        var author = IUser.Mock();
        author.Id.Returns(authorId);
        message.Author.Returns(author.Object);

        var channel = ITextChannel.Mock();
        channel.Id.Returns(3UL);
        channel.GuildId.Returns(4UL);
        message.Channel.Returns(channel.Object);

        var translationResult = new TranslationResult
        {
            DetectedLanguageCode = detectedLanguageCode,
            DetectedLanguageName = detectedLanguageCode is null ? null : "English",
            TargetLanguageCode = "de",
            TargetLanguageName = "German",
            TranslatedText = "TRANSLATED_TEXT",
        };

        var expected =
            $"{(interactionUserId is null ? "You" : $"<@{interactionUserId}>")} translated {MessageJumpUrl} by <@{authorId}>";

        if (detectedLanguageCode is not null)
        {
            expected += $" from *{translationResult.DetectedLanguageName}*";
        }

        expected += $" to *{translationResult.TargetLanguageName}*:\n>>> {translationResult.TranslatedText}";

        // Act
        var result = _sut.BuildTranslationReplyWithReference(message.Object, translationResult, interactionUserId);

        // Assert
        await Assert.That(result).IsEqualTo(expected);
    }

    [Test]
    public async Task BuildTranslationReplyWithReference_SameUser_ReturnsExpected()
    {
        // Arrange
        var message = IMessage.Mock();
        message.Id.Returns(1UL);

        const ulong interactionUserId = 2UL;
        var author = IUser.Mock();
        author.Id.Returns(interactionUserId);
        message.Author.Returns(author.Object);

        var channel = ITextChannel.Mock();
        channel.Id.Returns(3UL);
        channel.GuildId.Returns(4UL);
        message.Channel.Returns(channel.Object);

        var translationResult = new TranslationResult
        {
            DetectedLanguageCode = "en-US",
            DetectedLanguageName = "English",
            TargetLanguageCode = "de",
            TargetLanguageName = "German",
            TranslatedText = "TRANSLATED_TEXT",
        };

        var expected =
            $"<@{interactionUserId}> translated {MessageJumpUrl} from *{translationResult.DetectedLanguageName}* to *{translationResult.TargetLanguageName}*:\n>>> {translationResult.TranslatedText}";

        // Act
        var result = _sut.BuildTranslationReplyWithReference(message.Object, translationResult, interactionUserId);

        // Assert
        await Assert.That(result).IsEqualTo(expected);
    }
}
