using DiscordTranslationBot.Countries;

namespace DiscordTranslationBot.Tests.Unit.Countries;

internal sealed class CountryConstantsTests
{
    [Test]
    public async Task SupportedCountries_InitializesWithValidFlagEmojis_DoesNotThrow()
    {
        // Arrange
        var supportedCountries = () => CountryConstants.SupportedCountries;

        // Act & Assert
        await Assert.That(supportedCountries).ThrowsNothing();
        await Assert.That(supportedCountries()).IsNotEmpty();
    }
}
