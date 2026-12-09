using DiscordTranslationBot.Countries.Models;
using DiscordTranslationBot.Providers.Translation.LibreTranslate;
using DiscordTranslationBot.Providers.Translation.LibreTranslate.Models;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Telemetry;
using Microsoft.Extensions.Hosting;
using NeoSmart.Unicode;
using Refit;
using System.Net;

namespace DiscordTranslationBot.Tests.Unit.Providers.Translation.LibreTranslate;

internal sealed class LibreTranslateProviderTests : IDisposable
{
    private readonly Mock<ILibreTranslateClient> _client;
    private readonly Country _country;
    private readonly Instrumentation _instrumentation;
    private readonly MockLogger<LibreTranslateProvider> _logger;
    private readonly LibreTranslateProvider _sut;

    public LibreTranslateProviderTests()
    {
        _country = new Country(Emoji.FlagFrance, ["fr"]);

        _client = ILibreTranslateClient.Mock();

        _logger = Mock.Logger<LibreTranslateProvider>();

        var environment = IHostEnvironment.Mock();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment.Object);

        _sut = new LibreTranslateProvider(_client.Object, _instrumentation, _logger);
    }

    [Before(Test)]
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        using var languagesResponse = IApiResponse<IList<Language>>.Mock();
        languagesResponse.IsSuccessStatusCode.Returns(true);
        languagesResponse.Content.Returns(
        [
            new Language
            {
                LangCode = "en",
                Name = "English",
            },
            new Language
            {
                LangCode = "fr",
                Name = "French",
            },
        ]);

        _client.GetLanguagesAsync(cancellationToken).Returns(languagesResponse.Object);
        await _sut.InitializeSupportedLanguagesAsync(cancellationToken);
    }

    public void Dispose()
    {
        _instrumentation.Dispose();
    }

    [Test]
    public async Task Translate_WithSourceLanguage_Returns_Expected(CancellationToken cancellationToken)
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        const string sourceLangCode = "en";

        const string text = "test";

        var expected = new TranslationResult
        {
            DetectedLanguageCode = null,
            DetectedLanguageName = null,
            TargetLanguageCode = targetLanguage.LangCode,
            TargetLanguageName = "French",
            TranslatedText = "translated",
        };

        using var response = IApiResponse<TranslateResult>.Mock();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns(new TranslateResult { TranslatedText = expected.TranslatedText });

        _client
            .TranslateAsync(
                Is<TranslateRequest>(x =>
                    x.SourceLangCode == sourceLangCode
                    && x.TargetLangCode == targetLanguage.LangCode
                    && x.Text == text),
                cancellationToken)
            .Returns(response.Object);

        // Act
        var result = await _sut.TranslateAsync(
            targetLanguage,
            text,
            cancellationToken,
            sourceLangCode);

        // Assert
        await Assert.That(result.Value).IsTypeOf<TranslationResult>().And.IsEquivalentTo(expected);
    }

    [Test]
    public async Task TranslateByCountryAsync_Returns_Expected(CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "test";
        const string targetLanguageCode = "fr";

        var expected = new TranslationResult
        {
            DetectedLanguageCode = "en",
            DetectedLanguageName = "English",
            TargetLanguageCode = targetLanguageCode,
            TargetLanguageName = "French",
            TranslatedText = "translated",
        };

        using var response = IApiResponse<TranslateResult>.Mock();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = expected.DetectedLanguageCode },
                TranslatedText = expected.TranslatedText,
            });

        _client
            .TranslateAsync(
                Is<TranslateRequest>(x =>
                    x.SourceLangCode == "auto" && x.TargetLangCode == targetLanguageCode && x.Text == text),
                cancellationToken)
            .Returns(response.Object);

        // Act
        var result = await _sut.TranslateByCountryAsync(_country, text, cancellationToken);

        // Assert
        await Assert.That(result.Value).IsTypeOf<TranslationResult>().And.IsEquivalentTo(expected);
    }

    [Test]
    public async Task InitializeSupportedLanguagesAsync_Throws_InvalidOperationException_WhenNoSupportedLanguageCodes(CancellationToken cancellationToken)
    {
        // Arrange
        _client.ClearCalls();

        using var response = IApiResponse<IList<Language>>.Mock();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns([]);

        _client.GetLanguagesAsync(cancellationToken).Returns(response.Object);

        var sut = new LibreTranslateProvider(_client.Object, _instrumentation, _logger);

        // Act & Assert
        await Assert.That(() => sut.InitializeSupportedLanguagesAsync(cancellationToken))
            .Throws<InvalidOperationException>()
            .WithMessage("Languages endpoint returned no language codes.", StringComparison.Ordinal);

        _client.GetLanguagesAsync(cancellationToken).WasCalled(Times.Once);
    }

    [Test]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.ServiceUnavailable)]
    public async Task TranslateByCountryAsync_UnsuccessfulStatusCode_ReturnsProviderFailure(
        HttpStatusCode statusCode,
        CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "test";

        using var response = IApiResponse<TranslateResult>.Mock();
        response.IsSuccessStatusCode.Returns(false);
        response.StatusCode.Returns(statusCode);

        _client
            .TranslateAsync(
                Is<TranslateRequest>(x =>
                    x.SourceLangCode == "auto" && x.TargetLangCode == _country.LangCodes.First() && x.Text == text),
                cancellationToken)
            .Returns(response.Object);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, cancellationToken);
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.StatusCode).IsEqualTo(statusCode);

        _client.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
    }

    [Test]
    public async Task TranslateByCountryAsync_NoTranslatedText_ReturnsProviderFailure(CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "test";

        using var response = IApiResponse<TranslateResult>.Mock();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = "de" },
                TranslatedText = string.Empty,
            });

        _client
            .TranslateAsync(
                Is<TranslateRequest>(x =>
                    x.SourceLangCode == "auto" && x.TargetLangCode == _country.LangCodes.First() && x.Text == text),
                cancellationToken)
            .Returns(response.Object);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, cancellationToken);
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.Reason).IsEqualTo("No translation returned.");

        _client.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
    }
}
