using Discord;
using DiscordTranslationBot.Commands.TempReplies;
using DiscordTranslationBot.Countries;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Notifications.Handlers;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;
using Mediator;
using Emoji = NeoSmart.Unicode.Emoji;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Handlers;

internal sealed class TranslateByCountryFlagEmojiReactionHandlerTests : IDisposable
{
    private const string ReplyText = "test";
    private const ulong BotUserId = 1UL;
    private const ulong MessageUserId = 2UL;

    private const string ExpectedSanitizedMessage = """
                                                    test testtest
                                                    test
                                                    test
                                                    """;

    private static readonly string Content = $"""
                                              {Emoji.ThumbsUp} test<:disdainsam:630009232128868353> _test_*test*
                                              > test
                                              __test__
                                              """;

    private readonly IDiscordClientMock _client;
    private readonly ITranslationProviderFactoryMock _translationProviderFactory;
    private readonly IUserMessageMock _message;
    private readonly IUserMock _author;
    private readonly ReactionAddedNotification _notification;
    private readonly ISenderMock _sender;
    private readonly ITranslationRateLimiterMock _rateLimiter;

    private readonly TranslateByCountryFlagEmojiReactionHandler _sut;

    public TranslateByCountryFlagEmojiReactionHandlerTests()
    {
        _translationProviderFactory = ITranslationProviderFactory.Mock();

        _client = IDiscordClient.Mock();
        var currentUser = ISelfUser.Mock();
        currentUser.Id.Returns(BotUserId);
        _client.CurrentUser.Returns(currentUser.Object);

        _author = IUser.Mock();
        _author.Id.Returns(MessageUserId);
        _message = IUserMessage.Mock();
        _message.Id.Returns(1UL);
        _message.Author.Returns(_author.Object);
        _message.Content.Returns(Content);

        var channel = IMessageChannel.Mock();
        _message.Channel.Returns(channel.Object);

        _sender = ISender.Mock();

        var messageHelper = IMessageHelper.Mock();
        messageHelper
            .BuildTranslationReplyWithReference(Is<global::Discord.IMessage>(_message.Object), Any(), Any())
            .Returns(ReplyText);

        _notification = new ReactionAddedNotification
        {
            Message = _message.Object,
            Channel = channel.Object,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = new global::Discord.Emoji(Emoji.FlagUnitedStates.ToString()),
            },
        };

        _rateLimiter = ITranslationRateLimiter.Mock();
        _rateLimiter.TryAcquire(Any()).Returns(true);

        _sut = new TranslateByCountryFlagEmojiReactionHandler(
            _client.Object,
            _translationProviderFactory.Object,
            _sender.Object,
            messageHelper.Object,
            _rateLimiter.Object,
            Mock.Logger<TranslateByCountryFlagEmojiReactionHandler>());
    }

    public void Dispose()
    {
        ((IDisposable)_client).Dispose();
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_WhenReactionIsFromBot(
        CancellationToken cancellationToken)
    {
        // Arrange
        var notification = new ReactionAddedNotification
        {
            Message = _message.Object,
            Channel = _notification.Channel,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = _notification.ReactionInfo.Emote,
                IsBot = true,
            },
        };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _rateLimiter.TryAcquire(Any()).WasNeverCalled();
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_WhenRateLimited(CancellationToken cancellationToken)
    {
        // Arrange
        _rateLimiter.TryAcquire(_notification.ReactionInfo.UserId).Returns(false);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
        _sender.Send<global::Mediator.Unit>(command: Any(), cancellationToken: Any()).WasNeverCalled();
        _message.RemoveReactionAsync(Any(), userId: Any(), options: Any()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_ReactionAddedNotification_Returns_GetCountryByEmoji_NotASupportedCountryFlagEmoji(
        CancellationToken cancellationToken)
    {
        // Arrange
        var notification = new ReactionAddedNotification
        {
            Message = _message.Object,
            Channel = _notification.Channel,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = new global::Discord.Emoji(Emoji.Airplane.Name),
            },
        };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _message.RemoveReactionAsync(Any(), userId: Any(), options: Any()).WasNeverCalled();
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_WhenTranslatingBotMessage(
        CancellationToken cancellationToken)
    {
        // Arrange
        _author.Id.Returns(BotUserId);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _message.RemoveReactionAsync(Any(), userId: Any(), options: Any()).WasCalled(Times.Once);
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Success(CancellationToken cancellationToken)
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = "en",
                    TargetLanguageCode = "fr",
                    TranslatedText = "translated_text",
                }));

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        VerifyTempReply(ReplyText, cancellationToken: cancellationToken);
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_SanitizesMessageEmpty(
        CancellationToken cancellationToken)
    {
        // Arrange
        _message.Content.Returns(string.Empty);

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasNeverCalled();
        _message.RemoveReactionAsync(Any(), userId: Any(), options: Any()).WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_ProviderFailure_SendsGenericReply(
        CancellationToken cancellationToken)
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .Returns(new TranslationOutcome(new ProviderFailure("Internal provider detail.")));

        var expectedReplyText = $"{Emoji.Warning} Failed to translate text. Please try again.";

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        VerifyTempReply(expectedReplyText, cancellationToken: cancellationToken);
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_UnsupportedTargetLanguage_SendsUnsupportedReply(
        CancellationToken cancellationToken)
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .Returns(new TranslationOutcome(new UnsupportedTargetLanguage("provider")));

        var country = CountryConstants.SupportedCountries[_notification.ReactionInfo.Emote.Name];
        var expectedReplyText = $"{Emoji.NoEntry} Target language isn't supported by provider for {country.Name}.";

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        VerifyTempReply(expectedReplyText, cancellationToken: cancellationToken);
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_TempReplySent_WhenExceptionThrown(
        CancellationToken cancellationToken)
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .Throws<InvalidOperationException>();

        var expectedReplyText = $"{Emoji.Warning} Failed to translate text. Please try again.";

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        VerifyTempReply(expectedReplyText, cancellationToken: cancellationToken);
        _message.RemoveReactionAsync(Any(), userId: Any(), options: Any()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_TempReplySent_OnFailureToDetectSourceLanguage(
        CancellationToken cancellationToken)
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(AnyArgs())
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = "en",
                    TargetLanguageCode = "fr",
                    TranslatedText = ExpectedSanitizedMessage,
                }));

        // Act
        await _sut.Handle(_notification, cancellationToken: cancellationToken);

        // Assert
        _translationProviderFactory.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
        VerifyTempReply(
            $"{Emoji.Warning} Couldn't detect the source language to translate from or the result is the same.",
            cancellationToken: cancellationToken);
    }

    private void VerifyTempReply(string expectedReplyText, CancellationToken cancellationToken)
    {
        _sender
            .Send<global::Mediator.Unit>(
                command: command => command is SendTempReply reply && reply.Text == expectedReplyText,
                cancellationToken: cancellationToken)
            .WasCalled(Times.Once);
    }
}
