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

public sealed class TranslateByCountryFlagEmojiReactionHandlerTests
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

    private readonly ITranslationProviderFactory _translationProviderFactory;
    private readonly IMessageChannel _channel;
    private readonly IUserMessage _message;
    private readonly ReactionAddedNotification _notification;
    private readonly ISender _sender;
    private readonly ITranslationRateLimiter _rateLimiter;

    private readonly TranslateByCountryFlagEmojiReactionHandler _sut;

    public TranslateByCountryFlagEmojiReactionHandlerTests()
    {
        _translationProviderFactory = Substitute.For<ITranslationProviderFactory>();

        var client = Substitute.For<IDiscordClient>();
        client.CurrentUser.Id.Returns(BotUserId);

        _message = Substitute.For<IUserMessage>();
        _message.Id.Returns(1UL);
        _message.Author.Id.Returns(MessageUserId);
        _message.Content.Returns(Content);

        _message
            .RemoveReactionAsync(Arg.Any<IEmote>(), Arg.Any<ulong>(), Arg.Any<RequestOptions>())
            .Returns(Task.CompletedTask);

        _channel = Substitute.For<IMessageChannel, IGuildChannel>();
        _channel.EnterTypingState().ReturnsForAnyArgs(Substitute.For<IDisposable>());
        _message.Channel.Returns(_channel);
        ((IGuildChannel)_channel).Guild.Id.Returns(1UL);

        _sender = Substitute.For<ISender>();

        var messageHelper = Substitute.For<IMessageHelper>();
        messageHelper
            .BuildTranslationReplyWithReference(_message, Arg.Any<TranslationResult>(), Arg.Any<ulong?>())
            .Returns(ReplyText);

        _notification = new ReactionAddedNotification
        {
            Message = _message,
            Channel = _channel,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = new global::Discord.Emoji(Emoji.FlagUnitedStates.ToString()),
            },
        };

        _rateLimiter = Substitute.For<ITranslationRateLimiter>();
        _rateLimiter.TryAcquire(Arg.Any<ulong>()).Returns(true);

        _sut = new TranslateByCountryFlagEmojiReactionHandler(
            client,
            _translationProviderFactory,
            _sender,
            messageHelper,
            _rateLimiter,
            new LoggerFake<TranslateByCountryFlagEmojiReactionHandler>());
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_WhenReactionIsFromBot()
    {
        // Arrange
        var notification = new ReactionAddedNotification
        {
            Message = _message,
            Channel = _channel,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = _notification.ReactionInfo.Emote,
                IsBot = true,
            },
        };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        _rateLimiter.DidNotReceiveWithAnyArgs().TryAcquire(default);

        await _translationProviderFactory
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_WhenRateLimited()
    {
        // Arrange
        _rateLimiter.TryAcquire(_notification.ReactionInfo.UserId).Returns(false);

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProviderFactory
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, TestContext.Current.CancellationToken);

        await _sender.DidNotReceiveWithAnyArgs().Send(Arg.Any<SendTempReply>(), TestContext.Current.CancellationToken);

        await _message
            .DidNotReceive()
            .RemoveReactionAsync(Arg.Any<IEmote>(), Arg.Any<ulong>(), Arg.Any<RequestOptions>());
    }

    [Fact]
    public async Task Handle_ReactionAddedNotification_Returns_GetCountryByEmoji_NotASupportedCountryFlagEmoji()
    {
        // Arrange
        var notification = new ReactionAddedNotification
        {
            Message = _message,
            Channel = _channel,
            ReactionInfo = new ReactionInfo
            {
                UserId = 1UL,
                Emote = new global::Discord.Emoji(Emoji.Airplane.Name),
            },
        };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        await _message
            .DidNotReceive()
            .RemoveReactionAsync(Arg.Any<IEmote>(), Arg.Any<ulong>(), Arg.Any<RequestOptions>());

        await _translationProviderFactory
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_WhenTranslatingBotMessage()
    {
        // Arrange
        _message.Author.Id.Returns(BotUserId);

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _message.Received(1).RemoveReactionAsync(Arg.Any<IEmote>(), Arg.Any<ulong>(), Arg.Any<RequestOptions>());

        await _translationProviderFactory
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Success()
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(default!, TestContext.Current.CancellationToken)
            .ReturnsForAnyArgs(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = "en",
                    TargetLanguageCode = "fr",
                    TranslatedText = "translated_text",
                }));

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProviderFactory
            .ReceivedWithAnyArgs(1)
            .TranslateAsync(default!, TestContext.Current.CancellationToken);
        await _sender
            .Received(1)
            .Send(Arg.Is<SendTempReply>(x => x.Text == ReplyText), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_Returns_SanitizesMessageEmpty()
    {
        // Arrange
        _message.Content.Returns(string.Empty);

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProviderFactory
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, TestContext.Current.CancellationToken);
        await _message.Received(1).RemoveReactionAsync(Arg.Any<IEmote>(), Arg.Any<ulong>(), Arg.Any<RequestOptions>());
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_ProviderFailure_SendsGenericReply()
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(default!, TestContext.Current.CancellationToken)
            .ReturnsForAnyArgs(new TranslationOutcome(new ProviderFailure("Internal provider detail.")));

        var expectedReplyText = $"{Emoji.Warning} Failed to translate text. Please try again.";

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _sender
            .Received(1)
            .Send(Arg.Is<SendTempReply>(x => x.Text == expectedReplyText), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_UnsupportedTargetLanguage_SendsUnsupportedReply()
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(default!, TestContext.Current.CancellationToken)
            .ReturnsForAnyArgs(new TranslationOutcome(new UnsupportedTargetLanguage("provider")));

        var country = CountryConstants.SupportedCountries[_notification.ReactionInfo.Emote.Name];
        var expectedReplyText = $"{Emoji.NoEntry} Target language isn't supported by provider for {country.Name}.";

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _sender
            .Received(1)
            .Send(Arg.Is<SendTempReply>(x => x.Text == expectedReplyText), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_TempReplySent_WhenExceptionThrown()
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(default!, TestContext.Current.CancellationToken)
            .ThrowsAsyncForAnyArgs<InvalidOperationException>();

        var expectedReplyText = $"{Emoji.Warning} Failed to translate text. Please try again.";

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProviderFactory
            .ReceivedWithAnyArgs(1)
            .TranslateAsync(default!, TestContext.Current.CancellationToken);

        await _sender
            .Received(1)
            .Send(Arg.Is<SendTempReply>(x => x.Text == expectedReplyText), TestContext.Current.CancellationToken);

        await _message
            .DidNotReceive()
            .RemoveReactionAsync(Arg.Any<IEmote>(), Arg.Any<ulong>(), Arg.Any<RequestOptions>());
    }

    [Fact]
    public async Task Handle_TranslateByCountryFlagEmojiReaction_TempReplySent_OnFailureToDetectSourceLanguage()
    {
        // Arrange
        _translationProviderFactory
            .TranslateAsync(default!, TestContext.Current.CancellationToken)
            .ReturnsForAnyArgs(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = "en",
                    TargetLanguageCode = "fr",
                    TranslatedText = ExpectedSanitizedMessage,
                }));

        // Act
        await _sut.Handle(_notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProviderFactory
            .ReceivedWithAnyArgs(1)
            .TranslateAsync(default!, TestContext.Current.CancellationToken);

        await _sender
            .Received(1)
            .Send(
                Arg.Is<SendTempReply>(x =>
                    x.Text
                    == $"{Emoji.Warning} Couldn't detect the source language to translate from or the result is the same."),
                TestContext.Current.CancellationToken);
    }
}
