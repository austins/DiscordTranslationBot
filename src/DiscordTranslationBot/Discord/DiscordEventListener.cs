using Discord;
using Discord.WebSocket;
using DiscordTranslationBot.Countries;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Notifications.Events;

namespace DiscordTranslationBot.Discord;

/// <summary>
/// Configures the events for the Discord client.
/// </summary>
internal sealed partial class DiscordEventListener
{
    private readonly DiscordSocketClient _client;
    private readonly DiscordNotificationDispatcher _dispatcher;
    private readonly ILogger<DiscordEventListener> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordEventListener" /> class.
    /// </summary>
    /// <param name="client">The <see cref="DiscordSocketClient" /> that raises gateway events.</param>
    /// <param name="dispatcher">Dispatches notifications without blocking the gateway.</param>
    /// <param name="logger">Logs event registration.</param>
    public DiscordEventListener(
        IDiscordClient client,
        DiscordNotificationDispatcher dispatcher,
        ILogger<DiscordEventListener> logger)
    {
        _client = (DiscordSocketClient)client;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <summary>
    /// Hooks up the events to be published to Mediator handlers.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token to use.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public Task InitializeEventsAsync(CancellationToken cancellationToken)
    {
        _client.Ready += () => _dispatcher.DispatchAsync(new ReadyNotification(), cancellationToken);

        _client.Log += logMessage => _dispatcher.DispatchAsync(
            new LogNotification { LogMessage = logMessage },
            cancellationToken);

        _client.JoinedGuild += guild => _dispatcher.DispatchAsync(
            new JoinedGuildNotification { Guild = guild },
            cancellationToken);

        _client.MessageCommandExecuted += messageCommand => _dispatcher.DispatchAsync(
            new MessageCommandExecutedNotification { Interaction = messageCommand },
            cancellationToken);

        _client.ModalSubmitted += modal => _dispatcher.DispatchAsync(
            new ModalSubmittedNotification { Interaction = modal },
            cancellationToken);

        _client.SlashCommandExecuted += slashCommand => _dispatcher.DispatchAsync(
            new SlashCommandExecutedNotification { Interaction = slashCommand },
            cancellationToken);

        _client.ReactionAdded += (message, channel, reaction) =>
            // Only country flag reactions are handled, so skip downloading the message and channel for others.
            !CountryConstants.SupportedCountries.ContainsKey(reaction.Emote.Name)
                ? Task.CompletedTask
                : _dispatcher.DispatchAsync(
                    async () => new ReactionAddedNotification
                    {
                        Message = await message.GetOrDownloadAsync(),
                        Channel = await channel.GetOrDownloadAsync(),
                        ReactionInfo = ReactionInfo.FromSocketReaction(reaction),
                    },
                    cancellationToken);

        EventsInitialized();

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Discord events initialized.")]
    private partial void EventsInitialized();
}
