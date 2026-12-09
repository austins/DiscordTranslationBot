using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.AzureTranslator.Models;

namespace DiscordTranslationBot.Tests.Unit.Providers.Translation;

internal sealed class TranslationProviderExtensionsTests
{
    [Test]
    public async Task RefitSettings_ContentSerializer_DeserializesResponseModels(CancellationToken cancellationToken)
    {
        // Arrange
        using var content = new StringContent("""{"translation":{"en":{"name":"English"}}}""");

        // Act
        var languages = await TranslationProviderExtensions.RefitSettings.ContentSerializer.FromHttpContentAsync<Languages>(
            content,
            cancellationToken);

        // Assert
        await Assert.That(languages).IsNotNull();
        await Assert.That(languages!.LangCodes).ContainsKey("en");
        await Assert.That(languages.LangCodes!["en"].Name).IsEqualTo("English");
    }
}
