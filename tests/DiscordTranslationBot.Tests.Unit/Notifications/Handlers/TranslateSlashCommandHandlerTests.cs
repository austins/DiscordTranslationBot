using Discord;
using DiscordTranslationBot.Constants;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Notifications.Handlers;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;
using System.Collections.Frozen;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Handlers;

internal sealed class TranslateSlashCommandHandlerTests
{
    private readonly ITranslationRateLimiterMock _rateLimiter;
    private readonly TranslateSlashCommandHandler _sut;
    private readonly ITranslationProviderMock _translationProvider;

    public TranslateSlashCommandHandlerTests()
    {
        _translationProvider = ITranslationProvider.Mock();

        var translationProviderFactory = ITranslationProviderFactory.Mock();
        translationProviderFactory.PrimaryProvider.Returns(_translationProvider.Object);

        _rateLimiter = ITranslationRateLimiter.Mock();
        _rateLimiter.TryAcquire(Any()).Returns(true);

        _sut = new TranslateSlashCommandHandler(
            translationProviderFactory.Object,
            _rateLimiter.Object,
            Mock.Logger<TranslateSlashCommandHandler>());
    }

    [Test]
    public async Task Handle_SlashCommandExecutedNotification_Returns_WhenRateLimited(CancellationToken cancellationToken)
    {
        // Arrange
        var data = IApplicationCommandInteractionData.Mock();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var textOption = IApplicationCommandInteractionDataOption.Mock();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns("text");

        data.Options.Returns([textOption.Object]);

        var interaction = ISlashCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);
        var user = IUser.Mock();
        user.Id.Returns(1UL);
        interaction.User.Returns(user.Object);

        _rateLimiter.TryAcquire(1UL).Returns(false);

        var notification = new SlashCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        interaction
            .RespondAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} {ITranslationRateLimiter.RateLimitedMessage}",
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

        interaction.DeferAsync(Any(), Any()).WasNeverCalled();

        _translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_SlashCommandExecutedNotification_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        var sourceLanguage = new SupportedLanguage("en", "English");

        const string text = "text";

        var data = IApplicationCommandInteractionData.Mock();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var toOption = IApplicationCommandInteractionDataOption.Mock();
        toOption.Name.Returns(SlashCommandConstants.Translate.CommandToOptionName);
        toOption.Value.Returns(targetLanguage.LangCode);

        var textOption = IApplicationCommandInteractionDataOption.Mock();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(text);

        var fromOption = IApplicationCommandInteractionDataOption.Mock();
        fromOption.Name.Returns(SlashCommandConstants.Translate.CommandFromOptionName);
        fromOption.Value.Returns(sourceLanguage.LangCode);

        data.Options.Returns([toOption.Object, textOption.Object, fromOption.Object]);

        var interaction = ISlashCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);

        var user = IUser.Mock();
        user.Id.Returns(1UL);
        interaction.User.Returns(user.Object);

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string>
            {
                { targetLanguage.LangCode, targetLanguage.Name },
                { sourceLanguage.LangCode, sourceLanguage.Name },
            }.ToFrozenDictionary());

        _translationProvider
            .TranslateAsync(targetLanguage, text, cancellationToken: cancellationToken, sourceLangCode: sourceLanguage.LangCode)
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = null,
                    DetectedLanguageName = null,
                    TargetLanguageCode = targetLanguage.LangCode,
                    TargetLanguageName = targetLanguage.Name,
                    TranslatedText = "translated text",
                }));

        var notification = new SlashCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _translationProvider
            .TranslateAsync(targetLanguage, text, cancellationToken: cancellationToken, sourceLangCode: sourceLanguage.LangCode)
            .WasCalled(Times.Once);

        interaction.DeferAsync(false, Any()).WasCalled(Times.Once);

        interaction
            .FollowupAsync(
                Is<string>(textSent => textSent?.Contains("translated text from", StringComparison.Ordinal) == true),
                embeds: IsNull<Embed[]>(),
                isTTS: false,
                ephemeral: false,
                allowedMentions: AllowedMentions.None,
                components: IsNull<MessageComponent>(),
                embed: IsNull<Embed>(),
                options: Any(),
                poll: IsNull<PollProperties>(),
                flags: MessageFlags.None)
            .WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_SlashCommandExecutedEvent_NotTranslateCommand_Returns(CancellationToken cancellationToken)
    {
        // Arrange
        var data = IApplicationCommandInteractionData.Mock();
        data.Name.Returns("not_the_translate_command");

        var interaction = ISlashCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);

        var notification = new SlashCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        data.Name.WasCalled(Times.Once);
        data.Options.WasNeverCalled();
    }

    [Test]
    public async Task Handle_SlashCommandExecutedEvent_Returns_SourceTextIsEmpty(CancellationToken cancellationToken)
    {
        // Arrange
        var data = IApplicationCommandInteractionData.Mock();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var textOption = IApplicationCommandInteractionDataOption.Mock();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(string.Empty);

        data.Options.Returns([textOption.Object]);

        var interaction = ISlashCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);

        var notification = new SlashCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        interaction.DeferAsync(Any(), Any()).WasNeverCalled();

        interaction
            .RespondAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} No text to translate.",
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

        _translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_SlashCommandExecutedEvent_Returns_OnFailureToDetectSourceLanguageOrResultIsSame(
        CancellationToken cancellationToken)
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        var sourceLanguage = new SupportedLanguage("en", "English");

        const string text = "text";

        var data = IApplicationCommandInteractionData.Mock();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var toOption = IApplicationCommandInteractionDataOption.Mock();
        toOption.Name.Returns(SlashCommandConstants.Translate.CommandToOptionName);
        toOption.Value.Returns(targetLanguage.LangCode);

        var textOption = IApplicationCommandInteractionDataOption.Mock();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(text);

        var fromOption = IApplicationCommandInteractionDataOption.Mock();
        fromOption.Name.Returns(SlashCommandConstants.Translate.CommandFromOptionName);
        fromOption.Value.Returns(sourceLanguage.LangCode);

        data.Options.Returns([toOption.Object, textOption.Object, fromOption.Object]);

        var interaction = ISlashCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);

        var user = IUser.Mock();
        user.Id.Returns(1UL);
        interaction.User.Returns(user.Object);

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string>
            {
                { targetLanguage.LangCode, targetLanguage.Name },
                { sourceLanguage.LangCode, sourceLanguage.Name },
            }.ToFrozenDictionary());

        _translationProvider
            .TranslateAsync(targetLanguage, text, cancellationToken: cancellationToken, sourceLangCode: sourceLanguage.LangCode)
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    DetectedLanguageCode = null,
                    DetectedLanguageName = null,
                    TargetLanguageCode = targetLanguage.LangCode,
                    TargetLanguageName = targetLanguage.Name,
                    TranslatedText = text,
                }));

        var notification = new SlashCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _translationProvider
            .TranslateAsync(targetLanguage, text, cancellationToken: cancellationToken, sourceLangCode: sourceLanguage.LangCode)
            .WasCalled(Times.Once);

        interaction
            .FollowupAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} Couldn't detect the source language to translate from or the result is the same.",
                embeds: IsNull<Embed[]>(),
                isTTS: false,
                ephemeral: false,
                allowedMentions: IsNull<AllowedMentions>(),
                components: IsNull<MessageComponent>(),
                embed: IsNull<Embed>(),
                options: Any(),
                poll: IsNull<PollProperties>(),
                flags: MessageFlags.None)
            .WasCalled(Times.Once);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Handle_SlashCommandExecutedEvent_TranslationFails_SendsGenericReply(
        bool throws,
        CancellationToken cancellationToken)
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        var sourceLanguage = new SupportedLanguage("en", "English");

        const string text = "text";

        var data = IApplicationCommandInteractionData.Mock();
        data.Name.Returns(SlashCommandConstants.Translate.CommandName);

        var toOption = IApplicationCommandInteractionDataOption.Mock();
        toOption.Name.Returns(SlashCommandConstants.Translate.CommandToOptionName);
        toOption.Value.Returns(targetLanguage.LangCode);

        var textOption = IApplicationCommandInteractionDataOption.Mock();
        textOption.Name.Returns(SlashCommandConstants.Translate.CommandTextOptionName);
        textOption.Value.Returns(text);

        var fromOption = IApplicationCommandInteractionDataOption.Mock();
        fromOption.Name.Returns(SlashCommandConstants.Translate.CommandFromOptionName);
        fromOption.Value.Returns(sourceLanguage.LangCode);

        data.Options.Returns([toOption.Object, textOption.Object, fromOption.Object]);

        var interaction = ISlashCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);

        var user = IUser.Mock();
        user.Id.Returns(1UL);
        interaction.User.Returns(user.Object);

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string>
            {
                { targetLanguage.LangCode, targetLanguage.Name },
                { sourceLanguage.LangCode, sourceLanguage.Name },
            }.ToFrozenDictionary());

        _translationProvider
            .TranslateAsync(targetLanguage, text, cancellationToken: cancellationToken, sourceLangCode: sourceLanguage.LangCode)
            .ReturnsAsync(throws
                ? Task.FromException<TranslationOutcome>(new InvalidOperationException())
                : Task.FromResult<TranslationOutcome>(new ProviderFailure("Internal provider detail.")));

        var notification = new SlashCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _translationProvider
            .TranslateAsync(targetLanguage, text, cancellationToken: cancellationToken, sourceLangCode: sourceLanguage.LangCode)
            .WasCalled(Times.Once);

        interaction
            .FollowupAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} Failed to translate text. Please try again.",
                embeds: IsNull<Embed[]>(),
                isTTS: false,
                ephemeral: false,
                allowedMentions: IsNull<AllowedMentions>(),
                components: IsNull<MessageComponent>(),
                embed: IsNull<Embed>(),
                options: Any(),
                poll: IsNull<PollProperties>(),
                flags: MessageFlags.None)
            .WasCalled(Times.Once);
    }
}
