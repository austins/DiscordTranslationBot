using Discord;
using DiscordTranslationBot.Constants;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Notifications.Handlers;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;
using System.Collections.Frozen;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Handlers;

internal sealed class TranslateAutoMessageCommandHandlerTests : IDisposable
{
    private const string ReplyText = "test";
    private const ulong BotUserId = 1UL;
    private readonly IDiscordClientMock _client;
    private readonly ITranslationProviderFactoryMock _translationProviderFactory;
    private readonly IMessageCommandInteractionMock _interaction;
    private readonly IMessageCommandInteractionDataMock _data;
    private readonly IMessageMock _message;
    private readonly IUserMock _author;
    private readonly MessageCommandExecutedNotification _notification;
    private readonly ITranslationRateLimiterMock _rateLimiter;
    private readonly TranslateAutoMessageCommandHandler _sut;

    public TranslateAutoMessageCommandHandlerTests()
    {
        _client = IDiscordClient.Mock();
        var currentUser = ISelfUser.Mock();
        currentUser.Id.Returns(BotUserId);
        _client.CurrentUser.Returns(currentUser.Object);

        _translationProviderFactory = ITranslationProviderFactory.Mock();

        _author = IUser.Mock();
        _author.Id.Returns(2UL);

        _message = IMessage.Mock();
        _message.Author.Returns(_author.Object);
        _message.Channel.Returns(IMessageChannel.Mock().Object);

        var messageHelper = IMessageHelper.Mock();
        messageHelper
            .BuildTranslationReplyWithReference(Is(_message.Object), Any(), Any())
            .Returns(ReplyText);

        _data = IMessageCommandInteractionData.Mock();
        _data.Name.Returns(MessageCommandConstants.TranslateAuto.CommandName);
        _data.Message.Returns(_message.Object);

        _interaction = IMessageCommandInteraction.Mock();
        _interaction.Data.Returns(_data.Object);

        _notification = new MessageCommandExecutedNotification { Interaction = _interaction.Object };

        _rateLimiter = ITranslationRateLimiter.Mock();
        _rateLimiter.TryAcquire(Any()).Returns(true);

        _sut = new TranslateAutoMessageCommandHandler(
            _client.Object,
            _translationProviderFactory.Object,
            messageHelper.Object,
            _rateLimiter.Object,
            Mock.Logger<TranslateAutoMessageCommandHandler>());
    }

    public void Dispose()
    {
        ((IDisposable)_client).Dispose();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_Returns_WhenRateLimited(CancellationToken cancellationToken)
    {
        // Arrange
        _message.Content.Returns("text");
        _rateLimiter.TryAcquire(Any()).Returns(false);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralResponse($"{NeoSmart.Unicode.Emoji.Warning} {ITranslationRateLimiter.RateLimitedMessage}");
        _interaction.DeferAsync(AnyArgs()).WasNeverCalled();
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Handle_MessageCommandExecutedNotification_Success(
        bool exactSupportedLanguage,
        CancellationToken cancellationToken)
    {
        // Arrange
        _message.Content.Returns("text");
        _interaction.UserLocale.Returns("en-US");

        var supportedLanguage = new SupportedLanguage(exactSupportedLanguage ? "en-US" : "en", "English");

        var action = Any<Func<ITranslationProvider, CancellationToken, Task<TranslationOutcome>>>();

        var expectedTranslationResult = new TranslationResult
        {
            DetectedLanguageCode = "fr",
            DetectedLanguageName = "French",
            TargetLanguageCode = supportedLanguage.LangCode,
            TargetLanguageName = supportedLanguage.Name,
            TranslatedText = "translated text",
        };

        _translationProviderFactory
            .TranslateAsync(action, Any())
            .Returns(new TranslationOutcome(expectedTranslationResult));

        var translationProvider = ITranslationProvider.Mock();
        translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string> { { supportedLanguage.LangCode, supportedLanguage.Name } }
                .ToFrozenDictionary());

        translationProvider
            .TranslateAsync(supportedLanguage, Any(), cancellationToken: cancellationToken, sourceLangCode: IsNull<string?>())
            .Returns(new TranslationOutcome(expectedTranslationResult));

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);
        var translationResult = await action.Latest!(translationProvider.Object, cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        _interaction.DeferAsync(true, Any()).WasCalled(Times.Once);
        VerifyEphemeralFollowup(ReplyText);

        translationProvider.SupportedLanguages.WasCalled(Times.Exactly(exactSupportedLanguage ? 1 : 2));
        await Assert.That(translationResult.Value).IsSameReferenceAs(expectedTranslationResult);
        translationProvider
            .TranslateAsync(supportedLanguage, Any(), cancellationToken: cancellationToken, sourceLangCode: IsNull<string?>())
            .WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_NotTranslateAutoCommand_Returns(
        CancellationToken cancellationToken)
    {
        // Arrange
        _data.Name.Returns("not_the_translate_auto_command");

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _data.Name.WasCalled(Times.Once);
        _interaction.RespondAsync(AnyArgs()).WasNeverCalled();
        _interaction.DeferAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_Returns_WhenSanitizedMessageIsEmpty(
        CancellationToken cancellationToken)
    {
        // Arrange
        _message.Content.Returns(string.Empty);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _interaction.DeferAsync(AnyArgs()).WasNeverCalled();
        VerifyEphemeralResponse($"{NeoSmart.Unicode.Emoji.Warning} No text to translate.");
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_Returns_WhenTranslatingBotMessage(
        CancellationToken cancellationToken)
    {
        // Arrange
        _author.Id.Returns(BotUserId);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _interaction.DeferAsync(AnyArgs()).WasNeverCalled();
        VerifyEphemeralResponse($"{NeoSmart.Unicode.Emoji.NoEntry} Translating this bot's messages isn't allowed.");
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_Returns_IfNoProviderSupportsLocale(
        CancellationToken cancellationToken)
    {
        // Arrange
        _message.Content.Returns("text");

        const string userLocale = "en-US";
        _interaction.UserLocale.Returns(userLocale);

        var action = Any<Func<ITranslationProvider, CancellationToken, Task<TranslationOutcome>>>();

        _translationProviderFactory
            .TranslateAsync(action, Any())
            .Returns(new TranslationOutcome(new UnsupportedTargetLanguage("provider")));

        var translationProvider = ITranslationProvider.Mock();
        translationProvider.SupportedLanguages.Returns([]);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);
        var translationResult = await action.Latest!(translationProvider.Object, cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        VerifyEphemeralFollowup(
            $"{NeoSmart.Unicode.Emoji.NoEntry} Your locale {userLocale} isn't supported for translation via this action.");

        translationProvider.SupportedLanguages.WasCalled(Times.Exactly(2));
        await Assert.That(translationResult.Value?.GetType()).IsEqualTo(typeof(UnsupportedTargetLanguage));
        translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_Returns_WhenTranslatedTextIsSame(
        CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "text";

        _message.Content.Returns(text);
        _interaction.UserLocale.Returns("en-US");

        var supportedLanguage = new SupportedLanguage("en", "English");

        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = "fr",
                    DetectedLanguageName = "French",
                    TargetLanguageCode = supportedLanguage.LangCode,
                    TargetLanguageName = supportedLanguage.Name,
                    TranslatedText = text,
                }));

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        VerifyEphemeralFollowup(
            $"{NeoSmart.Unicode.Emoji.Warning} The message couldn't be translated. It might already be in your language or the translator failed to detect its source language.");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Handle_MessageCommandExecutedNotification_TranslationFails_SendsGenericReply(
        bool throws,
        CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "text";

        _message.Content.Returns(text);
        _interaction.UserLocale.Returns("en-US");

        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .ReturnsAsync(throws
                ? Task.FromException<TranslationOutcome>(new InvalidOperationException())
                : Task.FromResult<TranslationOutcome>(new ProviderFailure("Internal provider detail.")));

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        VerifyEphemeralFollowup($"{NeoSmart.Unicode.Emoji.Warning} Failed to translate text. Please try again.");
    }

    private void VerifyEphemeralResponse(string text)
    {
        _interaction
            .RespondAsync(
                text,
                embeds: IsNull<Embed[]>(),
                isTTS: false,
                ephemeral: true,
                allowedMentions: IsNull<AllowedMentions>(),
                components: IsNull<MessageComponent>(),
                embed: IsNull<Embed>(),
                options: Any(),
                poll: IsNull<PollProperties>(),
                flags: MessageFlags.None)
            .WasCalled(Times.Once);
    }

    private void VerifyEphemeralFollowup(string text)
    {
        _interaction
            .FollowupAsync(
                text,
                embeds: IsNull<Embed[]>(),
                isTTS: false,
                ephemeral: true,
                allowedMentions: IsNull<AllowedMentions>(),
                components: IsNull<MessageComponent>(),
                embed: IsNull<Embed>(),
                options: Any(),
                poll: IsNull<PollProperties>(),
                flags: MessageFlags.None)
            .WasCalled(Times.Once);
    }
}
