using DiscordTranslationBot.Services;

namespace DiscordTranslationBot.Tests.Unit.Services;

internal sealed class TranslationRateLimiterTests : IDisposable
{
    private readonly MockLogger<TranslationRateLimiter> _logger;
    private readonly TranslationRateLimiter _sut;

    public TranslationRateLimiterTests()
    {
        _logger = Mock.Logger<TranslationRateLimiter>();
        _sut = new TranslationRateLimiter(_logger);
    }

    public void Dispose()
    {
        _sut.Dispose();
    }

    [Test]
    public async Task TryAcquire_ReturnsFalse_WhenPermitLimitExceeded()
    {
        // Arrange
        const ulong userId = 1UL;

        for (var i = 0; i < TranslationRateLimiter.PermitLimit; i++)
        {
            await Assert.That(_sut.TryAcquire(userId)).IsTrue();
        }

        // Act
        var result = _sut.TryAcquire(userId);

        // Assert
        await Assert.That(result).IsFalse();
        await Assert.That(_logger.Entries).HasSingleItem();
        await Assert.That(_logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Warning);
    }

    [Test]
    public async Task TryAcquire_IsPartitionedByUser()
    {
        // Arrange
        for (var i = 0; i < TranslationRateLimiter.PermitLimit; i++)
        {
            _sut.TryAcquire(1UL);
        }

        // Act
        var result = _sut.TryAcquire(2UL);

        // Assert
        await Assert.That(result).IsTrue();
    }
}
