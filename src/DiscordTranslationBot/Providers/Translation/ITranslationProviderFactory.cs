using DiscordTranslationBot.Providers.Translation.Models;
using System.Collections.Immutable;

namespace DiscordTranslationBot.Providers.Translation;

internal interface ITranslationProviderFactory
{
    public ITranslationProvider PrimaryProvider { get; }

    public Task<bool> InitializeProvidersAsync(CancellationToken cancellationToken);

    public ImmutableArray<SupportedLanguage> GetSupportedLanguagesForOptions();

    /// <summary>
    /// Iterates through available translation providers until a translation result is returned.
    /// </summary>
    /// <param name="action">The action to take on the current translation provider.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first successful translation, or the final provider's outcome if none succeeds.</returns>
    public Task<TranslationOutcome> TranslateAsync(
        Func<ITranslationProvider, CancellationToken, Task<TranslationOutcome>> action,
        CancellationToken cancellationToken);
}
