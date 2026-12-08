using Discord;
using DiscordTranslationBot.Constants;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Services;
using DiscordTranslationBot.Utilities;

namespace DiscordTranslationBot.Notifications.Handlers;

internal sealed partial class TranslateSlashCommandHandler : INotificationHandler<SlashCommandExecutedNotification>
{
    private readonly Log _log;
    private readonly ITranslationRateLimiter _rateLimiter;
    private readonly ITranslationProviderFactory _translationProviderFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="TranslateSlashCommandHandler" /> class.
    /// </summary>
    /// <param name="translationProviderFactory">Translation provider factory.</param>
    /// <param name="rateLimiter">Translation rate limiter to use.</param>
    /// <param name="logger">Logger to use.</param>
    public TranslateSlashCommandHandler(
        ITranslationProviderFactory translationProviderFactory,
        ITranslationRateLimiter rateLimiter,
        ILogger<TranslateSlashCommandHandler> logger)
    {
        _translationProviderFactory = translationProviderFactory;
        _rateLimiter = rateLimiter;
        _log = new Log(logger);
    }

    /// <summary>
    /// Processes the translate slash command interaction.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A <see cref="ValueTask" /> representing the asynchronous operation.</returns>
    public async ValueTask Handle(SlashCommandExecutedNotification notification, CancellationToken cancellationToken)
    {
        if (notification.Interaction.Data.Name != SlashCommandConstants.Translate.CommandName)
        {
            return;
        }

        // Get the input values.
        var options = notification.Interaction.Data.Options;

        var text = (string)options.First(o => o.Name == SlashCommandConstants.Translate.CommandTextOptionName).Value;

        // Parse the input text.
        var sanitizedText = FormatUtility.SanitizeText(text);
        if (string.IsNullOrWhiteSpace(sanitizedText))
        {
            _log.EmptySourceText();

            await notification.Interaction.RespondAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} No text to translate.",
                ephemeral: true,
                options: new RequestOptions { CancelToken = cancellationToken });

            return;
        }

        if (!_rateLimiter.TryAcquire(notification.Interaction.User.Id))
        {
            await notification.Interaction.RespondAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} {ITranslationRateLimiter.RateLimitedMessage}",
                ephemeral: true,
                options: new RequestOptions { CancelToken = cancellationToken });

            return;
        }

        // All follow-ups must be non-ephemeral as the translation will be shared publicly. As a result, any error responses have to be non-ephemeral.
        await notification.Interaction.DeferAsync(options: new RequestOptions { CancelToken = cancellationToken });

        var to = (string)options.First(o => o.Name == SlashCommandConstants.Translate.CommandToOptionName).Value;

        var from = (string?)options.FirstOrDefault(o => o.Name == SlashCommandConstants.Translate.CommandFromOptionName)
            ?.Value;

        // Only the first translation provider is supported as the slash command options were registered with one provider's supported languages.
        var translationProvider = _translationProviderFactory.PrimaryProvider;

        try
        {
            SupportedLanguage? sourceLanguage =
                from is not null && translationProvider.SupportedLanguages.TryGetValue(from, out var name)
                    ? new SupportedLanguage(from, name)
                    : null;

            var targetLanguage = new SupportedLanguage(to, translationProvider.SupportedLanguages[to]);

            var outcome = await translationProvider.TranslateAsync(
                targetLanguage,
                sanitizedText,
                cancellationToken,
                sourceLanguage?.LangCode);

#pragma warning disable CA1508 // The analyzer does not track union case patterns.
            var translationResult = outcome switch
            {
                TranslationResult result => result,
                UnsupportedTargetLanguage or ProviderFailure => null,
                null => throw new InvalidOperationException("The translation provider returned an empty outcome."),
            };

            if (translationResult is null)
            {
                await SendFailureAsync();
                return;
            }
#pragma warning restore CA1508

            if (translationResult.TranslatedText == sanitizedText)
            {
                _log.FailureToDetectSourceLanguage();

                await notification.Interaction.FollowupAsync(
                    $"{NeoSmart.Unicode.Emoji.Warning} Couldn't detect the source language to translate from or the result is the same.",
                    options: new RequestOptions { CancelToken = cancellationToken });

                return;
            }

            await notification.Interaction.FollowupAsync(
                $"""
                 {MentionUtils.MentionUser(notification.Interaction.User.Id)} translated text from {Format.Italics(sourceLanguage?.Name ?? translationResult.DetectedLanguageName)}:
                 {Format.Quote(sanitizedText)}
                 To {Format.Italics(translationResult.TargetLanguageName)}:
                 {Format.Quote(translationResult.TranslatedText)}
                 """,
                allowedMentions: AllowedMentions.None,
                options: new RequestOptions { CancelToken = cancellationToken });

            _log.TranslationSuccess(translationProvider.GetType().Name);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _log.TranslationFailure(ex, translationProvider.GetType().Name);

            await SendFailureAsync();
        }

        return;

        Task SendFailureAsync()
        {
            return notification.Interaction.FollowupAsync(
                $"{NeoSmart.Unicode.Emoji.Warning} Failed to translate text. Please try again.",
                options: new RequestOptions { CancelToken = cancellationToken });
        }
    }

    private sealed partial class Log(ILogger logger)
    {
        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Nothing to translate. The sanitized source message is empty.")]
        public partial void EmptySourceText();

        [LoggerMessage(Level = LogLevel.Information, Message = "Successfully translated text with {providerName}.")]
        public partial void TranslationSuccess(string providerName);

        [LoggerMessage(Level = LogLevel.Error, Message = "Failed to translate text with {providerName}.")]
        public partial void TranslationFailure(Exception ex, string providerName);

        [LoggerMessage(
            Level = LogLevel.Warning,
            Message =
                "Couldn't detect the source language to translate from. This could happen when the provider's detected language confidence is 0 or the source language is the same as the target language.")]
        public partial void FailureToDetectSourceLanguage();
    }
}
