using Discord;
using Discord.Net;
using DiscordTranslationBot.Constants;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Notifications.Handlers;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;
using System.Collections.Frozen;
using System.Net;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Handlers;

internal sealed class TranslateToMessageCommandHandlerTests : IDisposable
{
    private const ulong BotUserId = 1UL;
    private const ulong ChannelId = 2UL;
    private const ulong ReferencedMessageId = 3UL;
    private const ulong UserId = 4UL;
    private const string SelectedLanguageCode = "en-US";

    private readonly IMessageChannelMock _channel;
    private readonly IDiscordClientMock _client;
    private readonly IMessageHelperMock _messageHelper;
    private readonly ITranslationRateLimiterMock _rateLimiter;
    private readonly IMessageMock _referencedMessage;
    private readonly TranslateToMessageCommandHandler _sut;
    private readonly ITranslationProviderMock _translationProvider;
    private readonly ITranslationProviderFactoryMock _translationProviderFactory;

    public TranslateToMessageCommandHandlerTests()
    {
        _referencedMessage = IMessage.Mock();
        _referencedMessage.Content.Returns("text");

        _channel = IMessageChannel.Mock();
        _channel
            .GetMessageAsync(ReferencedMessageId, Any(), Any())
            .Returns(_referencedMessage.Object);

        _client = IDiscordClient.Mock();
        var currentUser = ISelfUser.Mock();
        currentUser.Id.Returns(BotUserId);
        _client.CurrentUser.Returns(currentUser.Object);
        _client.GetChannelAsync(ChannelId, Any(), Any()).Returns(_channel.Object);

        _translationProvider = ITranslationProvider.Mock();
        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string> { { SelectedLanguageCode, "English" } }.ToFrozenDictionary());

        _translationProviderFactory = ITranslationProviderFactory.Mock();
        _translationProviderFactory.PrimaryProvider.Returns(_translationProvider.Object);

        _messageHelper = IMessageHelper.Mock();

        _rateLimiter = ITranslationRateLimiter.Mock();
        _rateLimiter.TryAcquire(Any()).Returns(true);

        _sut = new TranslateToMessageCommandHandler(
            _client.Object,
            _translationProviderFactory.Object,
            _messageHelper.Object,
            _rateLimiter.Object,
            Mock.Logger<TranslateToMessageCommandHandler>());
    }

    public void Dispose()
    {
        ((IDisposable)_client).Dispose();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_ReturnsIfIncorrectCommandName(
        CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateMessageCommandInteraction("incorrect_message_command_name");
        var notification = new MessageCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        interaction.RespondAsync(AnyArgs()).WasNeverCalled();
        interaction.RespondWithModalAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_Returns_WhenTranslatingBotMessage(
        CancellationToken cancellationToken)
    {
        // Arrange
        var author = IUser.Mock();
        author.Id.Returns(BotUserId);
        _referencedMessage.Author.Returns(author.Object);
        var interaction = CreateMessageCommandInteraction(MessageCommandConstants.TranslateTo.CommandName, _referencedMessage.Object);
        var notification = new MessageCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralResponse(
            interaction,
            $"{NeoSmart.Unicode.Emoji.NoEntry} Translating this bot's messages isn't allowed.");
        interaction.RespondWithModalAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_EmptySourceText(CancellationToken cancellationToken)
    {
        // Arrange
        _referencedMessage.Content.Returns(" ");
        var interaction = CreateMessageCommandInteraction(MessageCommandConstants.TranslateTo.CommandName, _referencedMessage.Object);
        var notification = new MessageCommandExecutedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralResponse(interaction, $"{NeoSmart.Unicode.Emoji.Warning} No text to translate.");
        interaction.RespondWithModalAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_MessageCommandExecutedNotification_RespondsWithModal(CancellationToken cancellationToken)
    {
        // Arrange
        _referencedMessage.Id.Returns(ReferencedMessageId);
        var interaction = CreateMessageCommandInteraction(MessageCommandConstants.TranslateTo.CommandName, _referencedMessage.Object);
        var notification = new MessageCommandExecutedNotification { Interaction = interaction.Object };

        _translationProviderFactory.GetSupportedLanguagesForOptions().Returns([new SupportedLanguage("en", "English")]);

        var modalArgument = Any<Modal>();
        interaction.RespondWithModalAsync(modalArgument, Any()).Returns(() => Task.CompletedTask);

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        interaction.RespondWithModalAsync(AnyArgs()).WasCalled(Times.Once);

        var modal = await Assert.That(modalArgument.Latest).IsNotNull();
        await Assert.That(modal.CustomId).IsEqualTo($"{MessageCommandConstants.TranslateTo.ModalIdPrefix}{ReferencedMessageId}");

        var labels = modal.Component.Components.Cast<LabelComponent>().ToList();
        await Assert.That(labels).Count().IsEqualTo(2);

        var languageSelectComponent = labels[0].Component;
        await Assert.That(languageSelectComponent.GetType()).IsEqualTo(typeof(SelectMenuComponent));
        var languageSelect = (SelectMenuComponent)languageSelectComponent;
        await Assert.That(languageSelect.CustomId).IsEqualTo(MessageCommandConstants.TranslateTo.LanguageSelectMenuId);
        await Assert.That(languageSelect.Options).HasSingleItem(o => o.Label == "English" && o.Value == "en");

        var shareCheckboxComponent = labels[1].Component;
        await Assert.That(shareCheckboxComponent.GetType()).IsEqualTo(typeof(CheckboxComponent));
        var shareCheckbox = (CheckboxComponent)shareCheckboxComponent;
        await Assert.That(shareCheckbox.CustomId).IsEqualTo(MessageCommandConstants.TranslateTo.ShareCheckboxId);
        await Assert.That(shareCheckbox.DefaultState).IsFalse();
    }

    [Test]
    [Arguments("incorrect_modal_id")]
    [Arguments($"{MessageCommandConstants.TranslateTo.ModalIdPrefix}not_a_message_id")]
    public async Task Handle_ModalSubmittedNotification_ReturnsIfIncorrectCustomId(
        string customId,
        CancellationToken cancellationToken)
    {
        // Arrange
        var data = IModalInteractionData.Mock();
        data.CustomId.Returns(customId);
        var interaction = IModalInteraction.Mock();
        interaction.Data.Returns(data.Object);
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _rateLimiter.TryAcquire(Any()).WasNeverCalled();
        interaction.DeferAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_ModalSubmittedNotification_Returns_WhenRateLimited(CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction();
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _rateLimiter.TryAcquire(UserId).Returns(false);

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

        interaction.DeferAsync(AnyArgs()).WasNeverCalled();

        _translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_ModalSubmittedNotification_ReferencedMessageDeleted(CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction();
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _channel
            .GetMessageAsync(ReferencedMessageId, Any(), Any())
            .Returns((IMessage)null!);

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        interaction.DeferAsync(true, Any()).WasCalled(Times.Once);
        VerifyEphemeralFollowup(interaction, $"{NeoSmart.Unicode.Emoji.Warning} The original message was deleted.");
        _translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_ModalSubmittedNotification_MissingPermissions(CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction();
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _channel
            .GetMessageAsync(ReferencedMessageId, Any(), Any())
            .Throws(new HttpException(HttpStatusCode.Forbidden, IRequest.Mock().Object));

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralFollowup(interaction, $"{NeoSmart.Unicode.Emoji.Warning} The bot is missing permissions in this channel.");
        _translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_ModalSubmittedNotification_EmptySourceText(CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction();
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _referencedMessage.Content.Returns(" ");

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralFollowup(interaction, $"{NeoSmart.Unicode.Emoji.Warning} No text to translate.");
        _translationProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    public async Task Handle_ModalSubmittedNotification_FailureToDetectSourceLanguageOrResultIsSame(
        CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction();
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _translationProvider
            .TranslateAsync(AnyArgs())
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    TargetLanguageCode = SelectedLanguageCode,
                    TranslatedText = "text",
                }));

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralFollowup(
            interaction,
            $"{NeoSmart.Unicode.Emoji.Warning} Couldn't detect the source language to translate from or the result is the same.");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Handle_ModalSubmittedNotification_TranslationFails_SendsGenericReply(
        bool throws,
        CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction();
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _translationProvider
            .TranslateAsync(AnyArgs())
            .ReturnsAsync(throws
                ? Task.FromException<TranslationOutcome>(new InvalidOperationException())
                : Task.FromResult<TranslationOutcome>(new ProviderFailure("Internal provider detail.")));

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        VerifyEphemeralFollowup(interaction, $"{NeoSmart.Unicode.Emoji.Warning} Failed to translate text. Please try again.");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Handle_ModalSubmittedNotification_Success(bool share, CancellationToken cancellationToken)
    {
        // Arrange
        var interaction = CreateModalInteraction(share);
        var notification = new ModalSubmittedNotification { Interaction = interaction.Object };

        _translationProvider
            .TranslateAsync(AnyArgs())
            .Returns(
                new TranslationOutcome(new TranslationResult
                {
                    TargetLanguageCode = SelectedLanguageCode,
                    TranslatedText = "translated text",
                }));

        const string translationReplyText = "result";
        _messageHelper
            .BuildTranslationReplyWithReference(Is(_referencedMessage.Object), Any(), Any())
            .Returns(translationReplyText);

        var sentText = Any<string>();
        var sentAllowedMentions = Any<AllowedMentions>();
        var sentMessageReference = Any<MessageReference>();
        var referencedMessageChannel = IMessageChannel.Mock();
        _referencedMessage.Channel.Returns(referencedMessageChannel.Object);
        referencedMessageChannel
            .SendMessageAsync(
                sentText,
                isTTS: Any(),
                embed: Any(),
                options: Any(),
                allowedMentions: sentAllowedMentions,
                messageReference: sentMessageReference,
                components: Any(),
                stickers: Any(),
                embeds: Any(),
                flags: Any(),
                poll: Any())
            .Returns(IUserMessage.Mock().Object);

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _translationProvider
            .TranslateAsync(
                Is<SupportedLanguage>(x => x.LangCode == SelectedLanguageCode),
                "text",
                cancellationToken: cancellationToken,
                sourceLangCode: IsNull<string?>())
            .WasCalled(Times.Once);

        _messageHelper
            .BuildTranslationReplyWithReference(
                Is(_referencedMessage.Object),
                Any(),
                share ? UserId : (ulong?)null)
            .WasCalled(Times.Once);

        if (share)
        {
            interaction.DeleteOriginalResponseAsync(Any()).WasCalled(Times.Once);
            referencedMessageChannel.SendMessageAsync(AnyArgs()).WasCalled(Times.Once);
            await Assert.That(sentText.Latest).IsEqualTo(translationReplyText);
            await Assert.That(sentAllowedMentions.Latest).IsSameReferenceAs(AllowedMentions.None);
            await Assert.That(sentMessageReference.Latest?.MessageId.Value).IsEqualTo(ReferencedMessageId);
        }
        else
        {
            VerifyEphemeralFollowup(interaction, translationReplyText);
            referencedMessageChannel.SendMessageAsync(AnyArgs()).WasNeverCalled();
        }
    }

    private static IMessageCommandInteractionMock CreateMessageCommandInteraction(string commandName, IMessage? message = null)
    {
        var data = IMessageCommandInteractionData.Mock();
        data.Name.Returns(commandName);
        if (message is not null)
        {
            data.Message.Returns(message);
        }

        var interaction = IMessageCommandInteraction.Mock();
        interaction.Data.Returns(data.Object);
        return interaction;
    }

    private static IModalInteractionMock CreateModalInteraction(bool share = false)
    {
        var data = IModalInteractionData.Mock();
        data.CustomId.Returns($"{MessageCommandConstants.TranslateTo.ModalIdPrefix}{ReferencedMessageId}");

        var languageSelect = IComponentInteractionData.Mock();
        languageSelect.CustomId.Returns(MessageCommandConstants.TranslateTo.LanguageSelectMenuId);
        languageSelect.Values.Returns([SelectedLanguageCode]);

        var shareCheckbox = IComponentInteractionData.Mock();
        shareCheckbox.CustomId.Returns(MessageCommandConstants.TranslateTo.ShareCheckboxId);
        shareCheckbox.BoolValue.Returns(share);

        data.Components.Returns([languageSelect.Object, shareCheckbox.Object]);

        var user = IUser.Mock();
        user.Id.Returns(UserId);

        var interaction = IModalInteraction.Mock();
        interaction.Data.Returns(data.Object);
        interaction.ChannelId.Returns(ChannelId);
        interaction.User.Returns(user.Object);

        return interaction;
    }

    private static void VerifyEphemeralResponse(IMessageCommandInteractionMock interaction, string text)
    {
        interaction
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

    private static void VerifyEphemeralFollowup(IModalInteractionMock interaction, string text)
    {
        interaction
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
