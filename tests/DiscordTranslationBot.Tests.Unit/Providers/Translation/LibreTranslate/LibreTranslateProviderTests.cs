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

public sealed class LibreTranslateProviderTests : IAsyncLifetime
{
    private readonly ILibreTranslateClient _client;
    private readonly Country _country;
    private readonly Instrumentation _instrumentation;
    private readonly LoggerFake<LibreTranslateProvider> _logger;
    private readonly LibreTranslateProvider _sut;

    public LibreTranslateProviderTests()
    {
        _country = new Country(Emoji.FlagFrance, ["fr"]);

        _client = Substitute.For<ILibreTranslateClient>();

        var languagesResponse = Substitute.For<IApiResponse<IList<Language>>>();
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

        _client.GetLanguagesAsync(default).ReturnsForAnyArgs(languagesResponse);

        _logger = new LoggerFake<LibreTranslateProvider>();

        var environment = Substitute.For<IHostEnvironment>();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment);

        _sut = new LibreTranslateProvider(_client, _instrumentation, _logger);
    }

    public async ValueTask InitializeAsync()
    {
        await _sut.InitializeSupportedLanguagesAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _instrumentation.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Translate_WithSourceLanguage_Returns_Expected()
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

        var response = Substitute.For<IApiResponse<TranslateResult>>();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns(new TranslateResult { TranslatedText = expected.TranslatedText });

        _client
            .TranslateAsync(
                Arg.Is<TranslateRequest>(x =>
                    x.SourceLangCode == sourceLangCode
                    && x.TargetLangCode == targetLanguage.LangCode
                    && x.Text == text),
                TestContext.Current.CancellationToken)
            .Returns(response);

        // Act
        var result = await _sut.TranslateAsync(
            targetLanguage,
            text,
            TestContext.Current.CancellationToken,
            sourceLangCode);

        // Assert
        result.Value.Should().BeOfType<TranslationResult>().Which.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task TranslateByCountryAsync_Returns_Expected()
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

        var response = Substitute.For<IApiResponse<TranslateResult>>();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = expected.DetectedLanguageCode },
                TranslatedText = expected.TranslatedText,
            });

        _client
            .TranslateAsync(
                Arg.Is<TranslateRequest>(x =>
                    x.SourceLangCode == "auto" && x.TargetLangCode == targetLanguageCode && x.Text == text),
                TestContext.Current.CancellationToken)
            .Returns(response);

        // Act
        var result = await _sut.TranslateByCountryAsync(_country, text, TestContext.Current.CancellationToken);

        // Assert
        result.Value.Should().BeOfType<TranslationResult>().Which.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task InitializeSupportedLanguagesAsync_Throws_InvalidOperationException_WhenNoSupportedLanguageCodes()
    {
        // Arrange
        _client.ClearSubstitute();

        var response = Substitute.For<IApiResponse<IList<Language>>>();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns([]);

        _client.GetLanguagesAsync(TestContext.Current.CancellationToken).Returns(response);

        // Create a new instance of the SUT as the constructor has already called InitializeSupportedLanguagesAsync on the class SUT.
        var sut = new LibreTranslateProvider(_client, _instrumentation, _logger);

        // Act & Assert
        await sut
            .Awaiting(x => x.InitializeSupportedLanguagesAsync(TestContext.Current.CancellationToken))
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("Languages endpoint returned no language codes.");

        await _client.Received(1).GetLanguagesAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task TranslateByCountryAsync_UnsuccessfulStatusCode_ReturnsProviderFailure(
        HttpStatusCode statusCode)
    {
        // Arrange
        const string text = "test";

        var response = Substitute.For<IApiResponse<TranslateResult>>();
        response.IsSuccessStatusCode.Returns(false);
        response.StatusCode.Returns(statusCode);

        _client
            .TranslateAsync(
                Arg.Is<TranslateRequest>(x =>
                    x.SourceLangCode == "auto" && x.TargetLangCode == _country.LangCodes.First() && x.Text == text),
                TestContext.Current.CancellationToken)
            .Returns(response);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, TestContext.Current.CancellationToken);
        outcome.Value.Should().BeOfType<ProviderFailure>().Which.StatusCode.Should().Be(statusCode);

        await _client.ReceivedWithAnyArgs(1).TranslateAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TranslateByCountryAsync_NoTranslatedText_ReturnsProviderFailure()
    {
        // Arrange
        const string text = "test";

        var response = Substitute.For<IApiResponse<TranslateResult>>();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = "de" },
                TranslatedText = string.Empty,
            });

        _client
            .TranslateAsync(
                Arg.Is<TranslateRequest>(x =>
                    x.SourceLangCode == "auto" && x.TargetLangCode == _country.LangCodes.First() && x.Text == text),
                TestContext.Current.CancellationToken)
            .Returns(response);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, TestContext.Current.CancellationToken);
        outcome.Value.Should().BeOfType<ProviderFailure>().Which.Reason.Should().Be("No translation returned.");

        await _client.ReceivedWithAnyArgs(1).TranslateAsync(default!, TestContext.Current.CancellationToken);
    }
}
