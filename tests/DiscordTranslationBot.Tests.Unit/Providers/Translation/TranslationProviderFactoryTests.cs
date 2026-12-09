using Discord;
using DiscordTranslationBot.Providers.Translation;
using DiscordTranslationBot.Providers.Translation.Models;
using System.Collections.Frozen;
using System.Collections.Immutable;
using TUnit.Assertions.Enums;

namespace DiscordTranslationBot.Tests.Unit.Providers.Translation;

internal sealed class TranslationProviderFactoryTests
{
    private readonly Mock<ITranslationProvider> _lastProvider;
    private readonly Mock<ITranslationProvider> _primaryProvider;
    private readonly TranslationProviderFactory _sut;

    public TranslationProviderFactoryTests()
    {
        _primaryProvider = ITranslationProvider.Mock();
        _lastProvider = ITranslationProvider.Mock();

        _sut = new TranslationProviderFactory(
            [_primaryProvider.Object, _lastProvider.Object],
            Mock.Logger<TranslationProviderFactory>());
    }

    [Test]
    public async Task Providers_ThrowsIfNotInitialized(CancellationToken cancellationToken)
    {
        // Act + Assert
        await Assert.That(() => _sut.PrimaryProvider).Throws<InvalidOperationException>();
        await Assert.That(() => _sut.GetSupportedLanguagesForOptions()).Throws<InvalidOperationException>();

        await Assert.That(async () => await _sut.TranslateAsync(
                (_, _) => Task.FromResult<TranslationOutcome>(new ProviderFailure("Not available.")),
                cancellationToken))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Providers_ReturnsIfInitialized(CancellationToken cancellationToken)
    {
        // Arrange
        await _sut.InitializeProvidersAsync(cancellationToken);

        // Act + Assert
        await Assert.That(_sut.PrimaryProvider).IsSameReferenceAs(_primaryProvider.Object);
    }

    [Test]
    public async Task InitializeProvidersAsync_Success(CancellationToken cancellationToken)
    {
        // Act
        var result = await _sut.InitializeProvidersAsync(cancellationToken);

        // Assert
        await Assert.That(result).IsTrue();
        _primaryProvider.InitializeSupportedLanguagesAsync(cancellationToken).WasCalled(Times.Once);
        _lastProvider.InitializeSupportedLanguagesAsync(cancellationToken).WasCalled(Times.Once);
    }

    [Test]
    public async Task InitializeProvidersAsync_NoProviders_ReturnsFalse(CancellationToken cancellationToken)
    {
        // Arrange
        var logger = Mock.Logger<TranslationProviderFactory>();
        var sut = new TranslationProviderFactory([], logger);

        // Act
        var result = await sut.InitializeProvidersAsync(cancellationToken);

        // Assert
        await Assert.That(result).IsFalse();

        await Assert.That(logger.Entries).HasSingleItem();
        await Assert.That(logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Error);
        await Assert.That(logger.Entries[0].Message)
            .IsEqualTo("No translation providers enabled. Please configure and enable at least one translation provider.");
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task GetSupportedLanguagesForOptions_Success(bool hasTranslateCommandLangCodes, bool fillRemaining, CancellationToken cancellationToken)
    {
        // Arrange
        await _sut.InitializeProvidersAsync(cancellationToken);

        var supportedLanguages = new Dictionary<string, string>
        {
            { "c", "Charlie" },
            { "d", "Delta" },
            { "a", "Alpha" },
            { "b", "Beta" },
        }.ToFrozenDictionary();

        FrozenSet<string> translateCommandLangCodes;
        ImmutableArray<SupportedLanguage> expectedResult;

        if (!hasTranslateCommandLangCodes)
        {
            // Empty TranslateCommandLangCodes - take first N from SupportedLanguages.
            _primaryProvider.TranslateCommandLangCodes.Returns([]);

            expectedResult =
            [
                .. supportedLanguages
                    .Take(SlashCommandOptionBuilder.MaxChoiceCount)
                    .Select(lc => new SupportedLanguage(lc.Key, lc.Value))
                    .OrderBy(l => l.Name, StringComparer.Ordinal),
            ];
        }
        else if (fillRemaining)
        {
            // TranslateCommandLangCodes has fewer codes than MaxOptionsCount - fill from remaining.
            translateCommandLangCodes = new HashSet<string> { "a" }.ToFrozenSet();
            _primaryProvider.TranslateCommandLangCodes.Returns(translateCommandLangCodes);

            expectedResult =
            [
                new SupportedLanguage("a", "Alpha"),
                new SupportedLanguage("b", "Beta"),
                new SupportedLanguage("c", "Charlie"),
                new SupportedLanguage("d", "Delta"),
            ];
        }
        else
        {
            // TranslateCommandLangCodes has fewer codes than MaxOptionsCount - fill from remaining.
            translateCommandLangCodes = new HashSet<string>
            {
                "a",
                "b",
            }.ToFrozenSet();

            _primaryProvider.TranslateCommandLangCodes.Returns(translateCommandLangCodes);

            expectedResult =
            [
                new SupportedLanguage("a", "Alpha"),
                new SupportedLanguage("b", "Beta"),
                new SupportedLanguage("c", "Charlie"),
                new SupportedLanguage("d", "Delta"),
            ];
        }

        _primaryProvider.SupportedLanguages.Returns(supportedLanguages);

        // Act
        var result = _sut.GetSupportedLanguagesForOptions();

        // Assert
        await Assert.That(result).IsEquivalentTo(expectedResult, CollectionOrdering.Matching);
        _primaryProvider.TranslateCommandLangCodes.WasCalled();
        _primaryProvider.SupportedLanguages.WasCalled();
        _lastProvider.TranslateCommandLangCodes.WasNeverCalled();
        _lastProvider.SupportedLanguages.WasNeverCalled();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TranslateAsync_ReturnsFirstSuccess(bool primarySucceeds, CancellationToken cancellationToken)
    {
        // Arrange
        await _sut.InitializeProvidersAsync(cancellationToken);

        var translationResult = new TranslationResult { TargetLanguageCode = "a" };
        var expectedOutcome = new TranslationOutcome(translationResult);
        _primaryProvider
            .TranslateAsync(AnyArgs())
            .Returns(primarySucceeds ? expectedOutcome : new TranslationOutcome(new ProviderFailure("Failed.")));
        _lastProvider
            .TranslateAsync(AnyArgs())
            .Returns(expectedOutcome);

        // Act
        var result = await _sut.TranslateAsync(
            async (translationProvider, ct) =>
                await translationProvider.TranslateAsync(new SupportedLanguage("a", "a"), "text", ct),
            cancellationToken);

        // Assert
        await Assert.That(result.Value).IsSameReferenceAs(translationResult);

        _primaryProvider
            .TranslateAsync(AnyArgs()).WasCalled(Times.Once);

        _lastProvider
            .TranslateAsync(AnyArgs()).WasCalled(Times.Exactly(primarySucceeds ? 0 : 1));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TranslateAsync_NoSuccess_ReturnsLastOutcome(bool lastProviderSupportsTarget, CancellationToken cancellationToken)
    {
        // Arrange
        await _sut.InitializeProvidersAsync(cancellationToken);

        TranslationOutcome failure = new ProviderFailure("Failed.");
        TranslationOutcome unsupported = new UnsupportedTargetLanguage("provider");
        var expected = lastProviderSupportsTarget ? failure : unsupported;

        _primaryProvider
            .TranslateAsync(AnyArgs())
            .Returns(lastProviderSupportsTarget ? unsupported : failure);

        _lastProvider
            .TranslateAsync(AnyArgs())
            .Returns(expected);

        // Act
        var outcome = await _sut.TranslateAsync(
            (provider, ct) => provider.TranslateAsync(new SupportedLanguage("a", "a"), "text", ct),
            cancellationToken);

        // Assert
        await Assert.That(outcome).IsEqualTo(expected);
    }

    [Test]
    public async Task TranslateAsync_ActionThrows_FailsOverToNextProvider(CancellationToken cancellationToken)
    {
        // Arrange
        await _sut.InitializeProvidersAsync(cancellationToken);

        var expected = new TranslationOutcome(new TranslationResult { TargetLanguageCode = "a" });
        _primaryProvider
            .TranslateAsync(AnyArgs())
            .Throws<InvalidOperationException>();
        _lastProvider
            .TranslateAsync(AnyArgs())
            .Returns(expected);

        // Act
        var outcome = await _sut.TranslateAsync(
            (provider, ct) => provider.TranslateAsync(new SupportedLanguage("a", "a"), "text", ct),
            cancellationToken);

        // Assert
        await Assert.That(outcome).IsEqualTo(expected);
    }

    [Test]
    public async Task TranslateAsync_Cancelled_DoesNotFailOver(CancellationToken cancellationToken)
    {
        // Arrange
        await _sut.InitializeProvidersAsync(cancellationToken);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _primaryProvider
            .TranslateAsync(AnyArgs())
            .Returns(() =>
            {
                cts.Cancel();
                return new TranslationOutcome(new ProviderFailure("Request cancelled."));
            });

        // Act & Assert
        await Assert.That(async () => await _sut.TranslateAsync(
                async (translationProvider, ct) =>
                    await translationProvider.TranslateAsync(new SupportedLanguage("a", "a"), "text", ct),
                cts.Token))
            .Throws<OperationCanceledException>();

        _lastProvider.TranslateAsync(AnyArgs()).WasNeverCalled();
    }
}
