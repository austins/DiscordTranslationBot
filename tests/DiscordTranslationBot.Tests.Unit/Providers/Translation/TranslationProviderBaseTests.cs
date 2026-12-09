using DiscordTranslationBot.Countries.Models;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using DiscordTranslationBot.Telemetry;
using Microsoft.Extensions.Hosting;
using NeoSmart.Unicode;
using System.Diagnostics.Metrics;

namespace DiscordTranslationBot.Tests.Unit.Providers.Translation;

internal sealed class TranslationProviderBaseTests : IDisposable
{
    private readonly Instrumentation _instrumentation;
    private readonly TranslationProviderFake _sut;

    public TranslationProviderBaseTests()
    {
        var environment = IHostEnvironment.Mock();
        environment.ApplicationName.Returns("Test");
        _instrumentation = new Instrumentation(environment.Object);

        _sut = new TranslationProviderFake(_instrumentation);
    }

    public void Dispose()
    {
        _instrumentation.Dispose();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TranslateAsync_RecordsTranslationCharactersOnlyOnSuccess(bool success, CancellationToken cancellationToken)
    {
        // Arrange
        var measurements = new List<(long Value, object? Provider)>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            // Only listen to this test's instance so parallel tests don't add measurements.
            if (ReferenceEquals(instrument, _instrumentation.TranslationCharacters))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };

        meterListener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            measurements.Add((value, tags.ToArray().Single(t => t.Key == "provider").Value)));

        meterListener.Start();

        // Act
        _sut.Outcome = success
            ? new TranslationOutcome(new TranslationResult { TargetLanguageCode = "fr", TranslatedText = "bonjour" })
            : new TranslationOutcome(new ProviderFailure("No translation returned."));
        var outcome = await _sut.TranslateAsync(
            new SupportedLanguage("fr", "French"), "hello", cancellationToken);

        // Assert
        await Assert.That(outcome).IsEqualTo(_sut.Outcome);
        if (success)
        {
            await Assert.That(measurements).HasSingleItem().Item.IsEqualTo((5L, nameof(TranslationProviderFake)));
        }
        else
        {
            await Assert.That(measurements).IsEmpty();
        }
    }

    [Test]
    public async Task TranslateAsync_CoreThrows_ReturnsProviderFailureWithCause(CancellationToken cancellationToken)
    {
        // Arrange
        var error = new InvalidOperationException("Unexpected.");
        _sut.Error = error;

        // Act
        var outcome = await _sut.TranslateAsync(
            new SupportedLanguage("fr", "French"),
            "hello",
            cancellationToken);

        // Assert
        var failure = await Assert.That(outcome.Value).IsTypeOf<ProviderFailure>();
        await Assert.That(failure!.Cause).IsSameReferenceAs(error);
    }

    [Test]
    public async Task TranslateByCountryAsync_LanguageNotFound_ReturnsUnsupportedTargetLanguage(CancellationToken cancellationToken)
    {
        // Arrange
        var country = new Country(Emoji.FlagUnitedStates, ["unsupported-lang-code"]);

        const string text = "test";

        // Act
        var outcome = await _sut.TranslateByCountryAsync(country, text, cancellationToken);

        // Assert
        await Assert.That(outcome.Value).IsEqualTo(new UnsupportedTargetLanguage(nameof(TranslationProviderFake)));
    }

    private sealed class TranslationProviderFake(Instrumentation instrumentation)
        : TranslationProviderBase(instrumentation, Mock.Logger<TranslationProviderFake>())
    {
        public TranslationOutcome Outcome { get; set; }

        public Exception? Error { get; set; }

        public override Task InitializeSupportedLanguagesAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        protected override Task<TranslationOutcome> TranslateCoreAsync(
            SupportedLanguage targetLanguage,
            string text,
            CancellationToken cancellationToken,
            string? sourceLangCode = null)
        {
            return Error is null ? Task.FromResult(Outcome) : Task.FromException<TranslationOutcome>(Error);
        }
    }
}
