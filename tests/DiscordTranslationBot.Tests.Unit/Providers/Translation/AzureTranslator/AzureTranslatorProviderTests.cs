using DiscordTranslationBot.Countries.Models;
using DiscordTranslationBot.Providers.Translation.AzureTranslator;
using DiscordTranslationBot.Providers.Translation.AzureTranslator.Models;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Telemetry;
using Microsoft.Extensions.Hosting;
using NeoSmart.Unicode;
using Refit;
using System.Net;
using Languages = DiscordTranslationBot.Providers.Translation.AzureTranslator.Models.Languages;

namespace DiscordTranslationBot.Tests.Unit.Providers.Translation.AzureTranslator;

internal sealed class AzureTranslatorProviderTests : IDisposable
{
    private readonly Mock<IAzureTranslatorClient> _client;
    private readonly Country _country;
    private readonly Instrumentation _instrumentation;
    private readonly MockLogger<AzureTranslatorProvider> _logger;
    private readonly AzureTranslatorProvider _sut;

    public AzureTranslatorProviderTests()
    {
        _country = new Country(Emoji.FlagFrance, ["fr"]);

        _client = IAzureTranslatorClient.Mock();

        _logger = Mock.Logger<AzureTranslatorProvider>();

        var environment = IHostEnvironment.Mock();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment.Object);

        _sut = new AzureTranslatorProvider(_client.Object, _instrumentation, _logger);
    }

    [Before(Test)]
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        using var languagesResponse = IApiResponse<Languages>.Mock();
        languagesResponse.IsSuccessStatusCode.Returns(true);
        languagesResponse.Content.Returns(
            new Languages
            {
                LangCodes = new Dictionary<string, Language>
                {
                    { "en", new Language { Name = "English" } },
                    { "fr", new Language { Name = "French" } },
                },
            });

        _client.GetLanguagesAsync(cancellationToken).Returns(languagesResponse.Object);
        await _sut.InitializeSupportedLanguagesAsync(cancellationToken);
    }

    public void Dispose()
    {
        _instrumentation.Dispose();
    }

    [Test]
    public async Task TranslateAsync_WithSourceLanguage_Returns_Expected(CancellationToken cancellationToken)
    {
        // Arrange
        var targetLanguage = new SupportedLanguage("fr", "French");
        const string sourceLangCode = "en";

        const string text = "test";

        var expected = new TranslationResult
        {
            DetectedLanguageCode = null,
            DetectedLanguageName = null,
            TargetLanguageCode = "fr",
            TargetLanguageName = "French",
            TranslatedText = "translated",
        };

        using var response = IApiResponse<IList<TranslateResult>>.Mock();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
            [new TranslateResult { Translations = [new TranslationData { Text = expected.TranslatedText }] }]);

        _client
            .TranslateAsync(
                expected.TargetLanguageCode,
                Is<IList<TranslateRequest>>(x => x[0].Text == text),
                cancellationToken,
                sourceLangCode)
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

        var expected = new TranslationResult
        {
            DetectedLanguageCode = "en",
            DetectedLanguageName = "English",
            TargetLanguageCode = "fr",
            TargetLanguageName = "French",
            TranslatedText = "translated",
        };

        using var response = IApiResponse<IList<TranslateResult>>.Mock();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
        [
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = expected.DetectedLanguageCode },
                Translations = [new TranslationData { Text = expected.TranslatedText }],
            },
        ]);

        _client
            .TranslateAsync(
                expected.TargetLanguageCode,
                Is<IList<TranslateRequest>>(x => x[0].Text == text),
                cancellationToken,
                Any<string?>())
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

        using var response = IApiResponse<Languages>.Mock();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns(new Languages { LangCodes = new Dictionary<string, Language>() });

        _client.GetLanguagesAsync(cancellationToken).Returns(response.Object);

        var sut = new AzureTranslatorProvider(_client.Object, _instrumentation, _logger);

        // Act & Assert
        await Assert.That(() => sut.InitializeSupportedLanguagesAsync(cancellationToken))
            .Throws<InvalidOperationException>()
            .WithMessage("Languages endpoint returned no language codes.", StringComparison.Ordinal);

        _client.GetLanguagesAsync(cancellationToken).WasCalled(Times.Once);
    }

    [Test]
    public async Task TranslateByCountryAsync_TextExceedsCharacterLimit_ReturnsProviderFailure(CancellationToken cancellationToken)
    {
        // Arrange
        var text = new string('a', AzureTranslatorProvider.TextCharacterLimit + 1);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, cancellationToken);
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.Reason).Contains("can't exceed");

        _client
            .TranslateAsync(AnyArgs()).WasNeverCalled();
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.ServiceUnavailable)]
    public async Task TranslateByCountryAsync_UnsuccessfulStatusCode_ReturnsProviderFailure(
        HttpStatusCode statusCode,
        CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "test";

        using var response = IApiResponse<IList<TranslateResult>>.Mock();
        response.IsSuccessStatusCode.Returns(false);
        response.StatusCode.Returns(statusCode);

        _client.TranslateAsync(AnyArgs()).Returns(response.Object);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, cancellationToken);
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.StatusCode).IsEqualTo(statusCode);

        _client.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
    }

    [Test]
    public async Task TranslateByCountryAsync_NoTranslations_ReturnsProviderFailure(CancellationToken cancellationToken)
    {
        // Arrange
        const string text = "test";

        using var response = IApiResponse<IList<TranslateResult>>.Mock();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns(
        [
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = "en" },
                Translations = [],
            },
        ]);

        _client.TranslateAsync(AnyArgs()).Returns(response.Object);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, cancellationToken);
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.Reason).IsEqualTo("No translation returned.");

        _client.TranslateAsync(AnyArgs()).WasCalled(Times.Once);
    }

    [Test]
    public async Task TranslateByCountryAsync_TransportException_ReturnsProviderFailure(CancellationToken cancellationToken)
    {
        // Arrange
        var error = new HttpRequestException("Translation endpoint unreachable.");
        _client.TranslateAsync(AnyArgs()).Throws(error);

        // Act
        var outcome = await _sut.TranslateByCountryAsync(_country, "test", cancellationToken);

        // Assert
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.Cause).IsSameReferenceAs(error);
    }
}
