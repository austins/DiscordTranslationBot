using DiscordTranslationBot.Countries.Models;
using DiscordTranslationBot.Providers.Translation.Models;
using System.Collections.Frozen;

namespace DiscordTranslationBot.Providers.Translation;

internal interface ITranslationProvider
{
    /// <summary>
    /// Supported language codes for the provider by lang code and name.
    /// </summary>
    public FrozenDictionary<string, string> SupportedLanguages { get; }

    /// <summary>
    /// Lang codes that can be specified for the translate command choices.
    /// </summary>
    public FrozenSet<string> TranslateCommandLangCodes { get; }

    /// <summary>
    /// Initialize the <see cref="SupportedLanguages" /> for the provider.
    /// </summary>
    /// <remarks>
    /// This is called for each provider in <see cref="Worker.StartAsync" /> when the application starts up.
    /// </remarks>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public Task InitializeSupportedLanguagesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Translate text.
    /// </summary>
    /// <param name="targetLanguage">The supported language to translate to.</param>
    /// <param name="text">The text to translate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="sourceLangCode">The supported lang code to translate from.</param>
    /// <returns>The translation outcome.</returns>
    public Task<TranslationOutcome> TranslateAsync(
        SupportedLanguage targetLanguage,
        string text,
        CancellationToken cancellationToken,
        string? sourceLangCode = null);

    /// <summary>
    /// Translate text by country.
    /// </summary>
    /// <param name="country">The country containing language codes to translate to.</param>
    /// <param name="text">The text to translate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The translation outcome.</returns>
    public Task<TranslationOutcome> TranslateByCountryAsync(
        Country country,
        string text,
        CancellationToken cancellationToken);
}
