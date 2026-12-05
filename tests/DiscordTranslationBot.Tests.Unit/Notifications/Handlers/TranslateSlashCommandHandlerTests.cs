using Discord;
using DiscordTranslationBot.Constants;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Notifications.Handlers;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;
using System.Collections.Frozen;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Handlers;

public sealed class TranslateSlashCommandHandlerTests
{
    private readonly ITranslationRateLimiter _rateLimiter;
    private readonly TranslateSlashCommandHandler _sut;
    private readonly ITranslationProvider _translationProvider;

    public TranslateSlashCommandHandlerTests()
    {
        _translationProvider = Substitute.For<ITranslationProvider>();

        var translationProviderFactory = Substitute.For<ITranslationProviderFactory>();
        translationProviderFactory.PrimaryProvider.Returns(_translationProvider);

        _rateLimiter = Substitute.For<ITranslationRateLimiter>();
        _rateLimiter.TryAcquire(Arg.Any<ulong>()).Returns(true);

        _sut = new TranslateSlashCommandHandler(
            translationProviderFactory,
            _rateLimiter,
            new LoggerFake<TranslateSlashCommandHandler>());
    }

    [Fact]
    public async Task Handle_SlashCommandExecutedNotification_Returns_WhenRateLimited()
    {
        // Arrange
        var data = Substitute.For<IApplicationCommandInteractionData>();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var textOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns("text");

        data.Options.Returns([textOption]);

        var interaction = Substitute.For<ISlashCommandInteraction>();
        interaction.Data.Returns(data);
        interaction.User.Id.Returns(1UL);

        _rateLimiter.TryAcquire(1UL).Returns(false);

        var notification = new SlashCommandExecutedNotification { Interaction = interaction };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        await interaction
            .Received(1)
            .RespondAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} {ITranslationRateLimiter.RateLimitedMessage}",
                ephemeral: true,
                options: Arg.Any<RequestOptions>());

        await interaction.DidNotReceive().DeferAsync(Arg.Any<bool>(), Arg.Any<RequestOptions>());

        await _translationProvider
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_SlashCommandExecutedNotification_Success()
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        var sourceLanguage = new SupportedLanguage("en", "English");

        const string text = "text";

        var data = Substitute.For<IApplicationCommandInteractionData>();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var toOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        toOption.Name.Returns(SlashCommandConstants.Translate.CommandToOptionName);
        toOption.Value.Returns(targetLanguage.LangCode);

        var textOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(text);

        var fromOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        fromOption.Name.Returns(SlashCommandConstants.Translate.CommandFromOptionName);
        fromOption.Value.Returns(sourceLanguage.LangCode);

        data.Options.Returns([toOption, textOption, fromOption]);

        var interaction = Substitute.For<ISlashCommandInteraction>();
        interaction.Data.Returns(data);

        var user = Substitute.For<IUser>();
        user.Id.Returns(1UL);
        interaction.User.Returns(user);

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string>
            {
                { targetLanguage.LangCode, targetLanguage.Name },
                { sourceLanguage.LangCode, sourceLanguage.Name },
            }.ToFrozenDictionary());

        _translationProvider
            .TranslateAsync(targetLanguage, text, TestContext.Current.CancellationToken, sourceLanguage.LangCode)
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = null,
                    DetectedLanguageName = null,
                    TargetLanguageCode = targetLanguage.LangCode,
                    TargetLanguageName = targetLanguage.Name,
                    TranslatedText = "translated text",
                }));

        var notification = new SlashCommandExecutedNotification { Interaction = interaction };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProvider
            .Received(1)
            .TranslateAsync(targetLanguage, text, TestContext.Current.CancellationToken, sourceLanguage.LangCode);

        await interaction.Received(1).DeferAsync(false, Arg.Any<RequestOptions>());

        await interaction
            .Received(1)
            .FollowupAsync(
                Arg.Is<string>(textSent => textSent.Contains("translated text from")),
                allowedMentions: Arg.Is(AllowedMentions.None),
                options: Arg.Any<RequestOptions>());
    }

    [Fact]
    public async Task Handle_SlashCommandExecutedEvent_NotTranslateCommand_Returns()
    {
        // Arrange
        var data = Substitute.For<IApplicationCommandInteractionData>();
        data.Name.Returns("not_the_translate_command");

        var interaction = Substitute.For<ISlashCommandInteraction>();
        interaction.Data.Returns(data);

        var notification = new SlashCommandExecutedNotification { Interaction = interaction };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        _ = notification.Interaction.Data.Received(1).Name;
        _ = notification.Interaction.Data.DidNotReceive().Options;
    }

    [Fact]
    public async Task Handle_SlashCommandExecutedEvent_Returns_SourceTextIsEmpty()
    {
        // Arrange
        var data = Substitute.For<IApplicationCommandInteractionData>();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var textOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(string.Empty);

        data.Options.Returns([textOption]);

        var interaction = Substitute.For<ISlashCommandInteraction>();
        interaction.Data.Returns(data);

        var notification = new SlashCommandExecutedNotification { Interaction = interaction };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        await interaction.DidNotReceive().DeferAsync(Arg.Any<bool>(), Arg.Any<RequestOptions>());

        await interaction
            .Received(1)
            .RespondAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} No text to translate.",
                ephemeral: true,
                options: Arg.Any<RequestOptions>());

        await _translationProvider
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_SlashCommandExecutedEvent_Returns_OnFailureToDetectSourceLanguageOrResultIsSame()
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        var sourceLanguage = new SupportedLanguage("en", "English");

        const string text = "text";

        var data = Substitute.For<IApplicationCommandInteractionData>();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var toOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        toOption.Name.Returns(SlashCommandConstants.Translate.CommandToOptionName);
        toOption.Value.Returns(targetLanguage.LangCode);

        var textOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(text);

        var fromOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        fromOption.Name.Returns(SlashCommandConstants.Translate.CommandFromOptionName);
        fromOption.Value.Returns(sourceLanguage.LangCode);

        data.Options.Returns([toOption, textOption, fromOption]);

        var interaction = Substitute.For<ISlashCommandInteraction>();
        interaction.Data.Returns(data);

        var user = Substitute.For<IUser>();
        user.Id.Returns(1UL);
        interaction.User.Returns(user);

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string>
            {
                { targetLanguage.LangCode, targetLanguage.Name },
                { sourceLanguage.LangCode, sourceLanguage.Name },
            }.ToFrozenDictionary());

        _translationProvider
            .TranslateAsync(targetLanguage, text, TestContext.Current.CancellationToken, sourceLanguage.LangCode)
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = null,
                    DetectedLanguageName = null,
                    TargetLanguageCode = targetLanguage.LangCode,
                    TargetLanguageName = targetLanguage.Name,
                    TranslatedText = text,
                }));

        var notification = new SlashCommandExecutedNotification { Interaction = interaction };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProvider
            .Received(1)
            .TranslateAsync(targetLanguage, text, TestContext.Current.CancellationToken, sourceLanguage.LangCode);

        await interaction
            .Received(1)
            .FollowupAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} Couldn't detect the source language to translate from or the result is the same.",
                options: Arg.Any<RequestOptions>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_SlashCommandExecutedEvent_TranslationFails_SendsGenericReply(bool throws)
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        var sourceLanguage = new SupportedLanguage("en", "English");

        const string text = "text";

        var data = Substitute.For<IApplicationCommandInteractionData>();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var toOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        toOption.Name.Returns(SlashCommandConstants.Translate.CommandToOptionName);
        toOption.Value.Returns(targetLanguage.LangCode);

        var textOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(text);

        var fromOption = Substitute.For<IApplicationCommandInteractionDataOption>();
        fromOption.Name.Returns(SlashCommandConstants.Translate.CommandFromOptionName);
        fromOption.Value.Returns(sourceLanguage.LangCode);

        data.Options.Returns([toOption, textOption, fromOption]);

        var interaction = Substitute.For<ISlashCommandInteraction>();
        interaction.Data.Returns(data);

        var user = Substitute.For<IUser>();
        user.Id.Returns(1UL);
        interaction.User.Returns(user);

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string>
            {
                { targetLanguage.LangCode, targetLanguage.Name },
                { sourceLanguage.LangCode, sourceLanguage.Name },
            }.ToFrozenDictionary());

        _translationProvider
            .TranslateAsync(targetLanguage, text, TestContext.Current.CancellationToken, sourceLanguage.LangCode)
            .Returns(_ => throws
                ? Task.FromException<TranslationOutcome>(new InvalidOperationException())
                : Task.FromResult<TranslationOutcome>(new ProviderFailure("Internal provider detail.")));

        var notification = new SlashCommandExecutedNotification { Interaction = interaction };

        // Act
        await _sut.Handle(notification, TestContext.Current.CancellationToken);

        // Assert
        await _translationProvider
            .Received(1)
            .TranslateAsync(targetLanguage, text, TestContext.Current.CancellationToken, sourceLanguage.LangCode);

        await interaction
            .Received(1)
            .FollowupAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} Failed to translate text. Please try again.",
                options: Arg.Any<RequestOptions>());
    }
}
