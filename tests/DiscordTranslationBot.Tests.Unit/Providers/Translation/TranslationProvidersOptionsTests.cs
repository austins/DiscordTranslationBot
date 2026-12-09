using DiscordTranslationBot.Extensions;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.AzureTranslator;
using DiscordTranslationBot.Providers.Translation.LibreTranslate;

namespace DiscordTranslationBot.Tests.Unit.Providers.Translation;

internal sealed class TranslationProvidersOptionsTests
{
    [Test]
    public async Task Valid_Options_ValidatesWithoutErrors()
    {
        // Arrange
        var options = new TranslationProvidersOptions
        {
            AzureTranslator = new AzureTranslatorOptions
            {
                Enabled = true,
                ApiUrl = new Uri("http://localhost", UriKind.Absolute),
                Region = "westus",
                SecretKey = "secret",
            },
            LibreTranslate = new LibreTranslateOptions { Enabled = false },
        };

        // Act
        var isValid = options.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsTrue();
        await Assert.That(validationResults).IsEmpty();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task Invalid_ProviderOptions_HasValidationErrors(string? stringValue)
    {
        // Arrange
        var options = new TranslationProvidersOptions
        {
            AzureTranslator = new AzureTranslatorOptions
            {
                Enabled = true,
                ApiUrl = null,
                Region = stringValue,
                SecretKey = stringValue,
            },
            LibreTranslate = new LibreTranslateOptions
            {
                Enabled = true,
                ApiUrl = null,
            },
        };

        // Act
        var isValid = options.TryValidate(out var validationResults);

        // Assert
        await Assert.That(isValid).IsFalse();

        await Assert.That(validationResults.Count).IsEqualTo(4);

        await Assert.That(validationResults)
            .HasSingleItem(x => x.ErrorMessage!.Contains(
                $"{nameof(AzureTranslatorOptions)}.{nameof(TranslationProviderOptionsBase.ApiUrl)}",
                StringComparison.Ordinal))
            .And.HasSingleItem(x =>
                x.ErrorMessage!.Contains(
                    $"{nameof(AzureTranslatorOptions)}.{nameof(AzureTranslatorOptions.Region)}",
                    StringComparison.Ordinal))
            .And.HasSingleItem(x =>
                x.ErrorMessage!.Contains(
                    $"{nameof(AzureTranslatorOptions)}.{nameof(AzureTranslatorOptions.SecretKey)}",
                    StringComparison.Ordinal))
            .And.HasSingleItem(x =>
                x.ErrorMessage!.Contains(
                    $"{nameof(LibreTranslateOptions)}.{nameof(TranslationProviderOptionsBase.ApiUrl)}",
                    StringComparison.Ordinal));
    }
}
