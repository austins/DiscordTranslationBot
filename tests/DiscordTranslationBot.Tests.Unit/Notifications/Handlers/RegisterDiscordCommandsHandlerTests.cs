using Discord;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Notifications.Handlers;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using System.Collections.Frozen;

namespace DiscordTranslationBot.Tests.Unit.Notifications.Handlers;

internal sealed class RegisterDiscordCommandsHandlerTests : IDisposable
{
    private const int ExpectedMessageCommandCount = 2;
    private const int ExpectedSlashCommandCount = 1;
    private readonly IDiscordClientMock _client;
    private readonly RegisterDiscordCommandsHandler _sut;
    private readonly ITranslationProviderMock _translationProvider;

    public RegisterDiscordCommandsHandlerTests()
    {
        _client = IDiscordClient.Mock();

        _translationProvider = ITranslationProvider.Mock();
        _translationProvider.TranslateCommandLangCodes.Returns([]);

        var supportedLanguage = new SupportedLanguage("en", "English");

        _translationProvider.SupportedLanguages.Returns(
            new Dictionary<string, string> { { supportedLanguage.LangCode, supportedLanguage.Name } }
                .ToFrozenDictionary());

        var translationProviderFactory = ITranslationProviderFactory.Mock();
        translationProviderFactory.GetSupportedLanguagesForOptions().Returns([supportedLanguage]);

        _sut = new RegisterDiscordCommandsHandler(
            _client.Object,
            translationProviderFactory.Object,
            Mock.Logger<RegisterDiscordCommandsHandler>());
    }

    public void Dispose()
    {
        ((IDisposable)_client).Dispose();
    }

    [Test]
    public async Task Handle_JoinedGuildNotification_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var guild = IGuild.Mock();
        var notification = new JoinedGuildNotification { Guild = guild.Object };

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _client.GetGuildsAsync(CacheMode.AllowDownload, options: Any()).WasNeverCalled();

        guild
            .BulkOverwriteApplicationCommandsAsync(
                Is<ApplicationCommandProperties[]>(x =>
                    x.Count(y => y is MessageCommandProperties) == ExpectedMessageCommandCount
                    && x.Count(y => y is SlashCommandProperties) == ExpectedSlashCommandCount),
                Any())
            .WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_ReadyNotification_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var guild = IGuild.Mock();
        _client.GetGuildsAsync(CacheMode.AllowDownload, options: Any()).Returns([guild.Object]);

        var notification = new ReadyNotification();

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _client.GetGuildsAsync(CacheMode.AllowDownload, options: Any()).WasCalled(Times.Once);

        guild
            .BulkOverwriteApplicationCommandsAsync(
                Is<ApplicationCommandProperties[]>(x =>
                    x.Count(y => y is MessageCommandProperties) == ExpectedMessageCommandCount
                    && x.Count(y => y is SlashCommandProperties) == ExpectedSlashCommandCount),
                Any())
            .WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_ReadyNotification_OnlyRegistersOnce(CancellationToken cancellationToken)
    {
        // Arrange
        var guild = IGuild.Mock();
        _client.GetGuildsAsync(CacheMode.AllowDownload, options: Any()).Returns([guild.Object]);

        // Act
        await _sut.Handle(new ReadyNotification(), cancellationToken: cancellationToken);
        await _sut.Handle(new ReadyNotification(), cancellationToken: cancellationToken);

        // Assert
        _client.GetGuildsAsync(CacheMode.AllowDownload, options: Any()).WasCalled(Times.Once);

        guild.BulkOverwriteApplicationCommandsAsync(Any(), Any()).WasCalled(Times.Once);
    }

    [Test]
    public async Task Handle_ReadyNotification_NoGuilds_Returns(CancellationToken cancellationToken)
    {
        // Arrange
        _client.GetGuildsAsync(CacheMode.AllowDownload, options: Any()).Returns([]);

        var notification = new ReadyNotification();

        // Act
        await _sut.Handle(notification, cancellationToken: cancellationToken);

        // Assert
        _translationProvider.TranslateCommandLangCodes.WasNeverCalled();
        _translationProvider.SupportedLanguages.WasNeverCalled();
    }
}
