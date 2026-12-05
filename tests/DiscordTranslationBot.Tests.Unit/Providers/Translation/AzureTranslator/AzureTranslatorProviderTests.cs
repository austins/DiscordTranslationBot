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

public sealed class AzureTranslatorProviderTests : IAsyncLifetime
{
    private readonly IAzureTranslatorClient _client;
    private readonly Country _country;
    private readonly Instrumentation _instrumentation;
    private readonly LoggerFake<AzureTranslatorProvider> _logger;
    private readonly AzureTranslatorProvider _sut;

    public AzureTranslatorProviderTests()
    {
        _country = new Country(Emoji.FlagFrance, ["fr"]);

        _client = Substitute.For<IAzureTranslatorClient>();

        var languagesResponse = Substitute.For<IApiResponse<Languages>>();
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

        _client.GetLanguagesAsync(default).ReturnsForAnyArgs(languagesResponse);

        _logger = new LoggerFake<AzureTranslatorProvider>();

        var environment = Substitute.For<IHostEnvironment>();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment);

        _sut = new AzureTranslatorProvider(_client, _instrumentation, _logger);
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
    public async Task TranslateAsync_WithSourceLanguage_Returns_Expected()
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

        var response = Substitute.For<IApiResponse<IList<TranslateResult>>>();
        response.IsSuccessStatusCode.Returns(true);

        response.Content.Returns(
            [new TranslateResult { Translations = [new TranslationData { Text = expected.TranslatedText }] }]);

        _client
            .TranslateAsync(
                expected.TargetLanguageCode,
                Arg.Is<IList<TranslateRequest>>(x => x[0].Text == text),
                TestContext.Current.CancellationToken,
                sourceLangCode)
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

        var expected = new TranslationResult
        {
            DetectedLanguageCode = "en",
            DetectedLanguageName = "English",
            TargetLanguageCode = "fr",
            TargetLanguageName = "French",
            TranslatedText = "translated",
        };

        var response = Substitute.For<IApiResponse<IList<TranslateResult>>>();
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
                Arg.Is<IList<TranslateRequest>>(x => x[0].Text == text),
                TestContext.Current.CancellationToken,
                Arg.Any<string?>())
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

        var response = Substitute.For<IApiResponse<Languages>>();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns(new Languages { LangCodes = new Dictionary<string, Language>() });

        _client.GetLanguagesAsync(TestContext.Current.CancellationToken).Returns(response);

        // Create a new instance of the SUT as the constructor has already called InitializeSupportedLanguagesAsync on the class _sut.
        var sut = new AzureTranslatorProvider(_client, _instrumentation, _logger);

        // Act & Assert
        await sut
            .Awaiting(x => x.InitializeSupportedLanguagesAsync(TestContext.Current.CancellationToken))
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("Languages endpoint returned no language codes.");

        await _client.Received(1).GetLanguagesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TranslateByCountryAsync_TextExceedsCharacterLimit_ReturnsProviderFailure()
    {
        // Arrange
        var text = new string('a', AzureTranslatorProvider.TextCharacterLimit + 1);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, TestContext.Current.CancellationToken);
        outcome.Value.Should().BeOfType<ProviderFailure>().Which.Reason.Should().Contain("can't exceed");

        await _client
            .DidNotReceiveWithAnyArgs()
            .TranslateAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task TranslateByCountryAsync_UnsuccessfulStatusCode_ReturnsProviderFailure(
        HttpStatusCode statusCode)
    {
        // Arrange
        const string text = "test";

        var response = Substitute.For<IApiResponse<IList<TranslateResult>>>();
        response.IsSuccessStatusCode.Returns(false);
        response.StatusCode.Returns(statusCode);

        _client.TranslateAsync(default!, default!, TestContext.Current.CancellationToken).ReturnsForAnyArgs(response);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, TestContext.Current.CancellationToken);
        outcome.Value.Should().BeOfType<ProviderFailure>().Which.StatusCode.Should().Be(statusCode);

        await _client.ReceivedWithAnyArgs(1).TranslateAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TranslateByCountryAsync_NoTranslations_ReturnsProviderFailure()
    {
        // Arrange
        const string text = "test";

        var response = Substitute.For<IApiResponse<IList<TranslateResult>>>();
        response.IsSuccessStatusCode.Returns(true);
        response.Content.Returns(
        [
            new TranslateResult
            {
                DetectedLanguage = new DetectedLanguage { LanguageCode = "en" },
                Translations = [],
            },
        ]);

        _client.TranslateAsync(default!, default!, TestContext.Current.CancellationToken).ReturnsForAnyArgs(response);

        // Act & Assert
        var outcome = await _sut.TranslateByCountryAsync(_country, text, TestContext.Current.CancellationToken);
        outcome.Value.Should().BeOfType<ProviderFailure>().Which.Reason.Should().Be("No translation returned.");

        await _client.ReceivedWithAnyArgs(1).TranslateAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TranslateByCountryAsync_TransportException_ReturnsProviderFailure()
    {
        // Arrange
        var error = new HttpRequestException("Translation endpoint unreachable.");
        _client.TranslateAsync(default!, default!, TestContext.Current.CancellationToken).ThrowsAsyncForAnyArgs(error);

        // Act
        var outcome = await _sut.TranslateByCountryAsync(_country, "test", TestContext.Current.CancellationToken);

        // Assert
        outcome.Value.Should().BeOfType<ProviderFailure>().Which.Cause.Should().BeSameAs(error);
    }
}
