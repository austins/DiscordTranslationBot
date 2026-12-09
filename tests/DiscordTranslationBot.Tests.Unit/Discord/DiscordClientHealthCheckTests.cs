using Discord;
using Discord.WebSocket;
using DiscordTranslationBot.Discord;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DiscordTranslationBot.Tests.Unit.Discord;

internal sealed class DiscordClientHealthCheckTests : IDisposable
{
    private readonly Mock<DiscordSocketClient> _client;
    private readonly DiscordClientHealthCheck _sut;

    public DiscordClientHealthCheckTests()
    {
        _client = DiscordSocketClient.Mock();
        _sut = new DiscordClientHealthCheck(_client.Object);
    }

    public void Dispose()
    {
        _client.Object.Dispose();
    }

    [Test]
    public async Task CheckHealthAsync_Returns_Healthy(CancellationToken cancellationToken)
    {
        // Arrange
        _client.ConnectionState.Returns(ConnectionState.Connected);

        const int guildCount = 1;
        _client.Guilds.Returns(new SocketGuild[guildCount]);

        var expectedDescription = ConnectionState.Connected.ToString();
        var expectedData = new Dictionary<string, object> { { "GuildCount", guildCount } };

        // Act
        var result = await _sut.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        // Assert
        await Assert.That(result.Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(result.Description).IsEqualTo(expectedDescription);
        await Assert.That(result.Data).IsEquivalentTo(expectedData);
    }

    [Test]
    [Arguments(ConnectionState.Connecting)]
    [Arguments(ConnectionState.Disconnecting)]
    public async Task CheckHealthAsync_Returns_Degraded(ConnectionState state, CancellationToken cancellationToken)
    {
        // Arrange
        _client.ConnectionState.Returns(state);

        var expectedDescription = state.ToString();

        // Act
        var result = await _sut.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        // Assert
        await Assert.That(result.Status).IsEqualTo(HealthStatus.Degraded);
        await Assert.That(result.Description).IsEqualTo(expectedDescription);
        await Assert.That(result.Data).IsEmpty();

        _client.Guilds.WasNeverCalled();
    }

    [Test]
    public async Task CheckHealthAsync_Returns_Unhealthy(CancellationToken cancellationToken)
    {
        // Arrange
        _client.ConnectionState.Returns(ConnectionState.Disconnected);

        var expectedDescription = ConnectionState.Disconnected.ToString();

        // Act
        var result = await _sut.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        // Assert
        await Assert.That(result.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(result.Description).IsEqualTo(expectedDescription);
        await Assert.That(result.Data).IsEmpty();

        _client.Guilds.WasNeverCalled();
    }
}
