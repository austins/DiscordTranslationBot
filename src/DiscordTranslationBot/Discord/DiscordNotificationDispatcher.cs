using Discord;
using DiscordTranslationBot.Discord.Models;
using DiscordTranslationBot.Notifications.Events;
using DiscordTranslationBot.Telemetry;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;

namespace DiscordTranslationBot.Discord;

/// <summary>
/// Publishes Discord notifications without blocking the gateway.
/// </summary>
internal sealed partial class DiscordNotificationDispatcher
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> NotificationPropertyCache = new();
    private readonly Log _log;
    private readonly IPublisher _publisher;
    private readonly ILogger<DiscordNotificationDispatcher> _logger;
    private readonly Instrumentation _instrumentation;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordNotificationDispatcher" /> class.
    /// </summary>
    /// <param name="publisher">Publishes notifications to Mediator handlers.</param>
    /// <param name="logger">Provides notification scopes and logs cancellations and failures.</param>
    /// <param name="instrumentation">Provides the activity source for notification traces.</param>
    public DiscordNotificationDispatcher(
        IPublisher publisher,
        ILogger<DiscordNotificationDispatcher> logger,
        Instrumentation instrumentation)
    {
        _publisher = publisher;
        _logger = logger;
        _instrumentation = instrumentation;
        _log = new Log(logger);
    }

    /// <summary>
    /// Queues an existing notification for background processing.
    /// </summary>
    /// <param name="notification">The Discord event notification to publish.</param>
    /// <param name="cancellationToken">Cancels pending work and signals running handlers to stop.</param>
    /// <returns>A completed task so the gateway does not wait for handlers to finish.</returns>
    public Task DispatchAsync(INotification notification, CancellationToken cancellationToken)
    {
        return DispatchAsync(() => ValueTask.FromResult(notification), cancellationToken);
    }

    /// <summary>
    /// Queues notification creation and publishing so any required Discord downloads run off the gateway thread.
    /// </summary>
    /// <param name="notificationFactory">Creates the notification in the background.</param>
    /// <param name="cancellationToken">Cancels pending work and signals running handlers to stop.</param>
    /// <returns>A completed task so the gateway does not wait for the factory or handlers.</returns>
    public Task DispatchAsync(Func<ValueTask<INotification>> notificationFactory, CancellationToken cancellationToken)
    {
        _ = PublishInBackgroundAsync(notificationFactory, cancellationToken);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Runs the notification factory and publishes its result in the background, logging failures.
    /// </summary>
    /// <param name="notificationFactory">Creates the notification to publish.</param>
    /// <param name="cancellationToken">Can prevent the factory from starting and is passed to the handlers.</param>
    /// <returns>The background task itself, which gateway callbacks must not await.</returns>
    internal Task PublishInBackgroundAsync(
        Func<ValueTask<INotification>> notificationFactory,
        CancellationToken cancellationToken)
    {
        return Task.Run(
            async () =>
            {
                try
                {
                    var notification = await notificationFactory();
                    await PublishAsync(notification, cancellationToken);
                }
                catch (Exception ex)
                {
                    _log.FailedToPublishInBackground(ex);
                }
            },
            cancellationToken);
    }

    /// <summary>
    /// Builds a state with contextual information about a notification initiated by an event for a logger scope.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns>State for a logger scope.</returns>
    private static Dictionary<string, object> BuildTraceState(INotification notification)
    {
        var traceState = new Dictionary<string, object>();
        const string guildIdKey = "guildId";
        const string channelIdKey = "channelId";
        const string userIdKey = "userId";

        var props = NotificationPropertyCache.GetOrAdd(
            notification.GetType(),
            type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance));

        foreach (var prop in props)
        {
            if (prop.GetValue(notification) is { } value)
            {
                switch (value)
                {
                    case IDiscordInteraction interaction:
                        TryAddStateIfNotNull(guildIdKey, interaction.GuildId);
                        TryAddStateIfNotNull(channelIdKey, interaction.ChannelId);
                        TryAddStateIfNotNull(userIdKey, interaction.User.Id);
                        break;
                    case IChannel channel:
                        TryAddStateIfNotNull(guildIdKey, (channel as IGuildChannel)?.GuildId);
                        TryAddStateIfNotNull(channelIdKey, channel.Id);
                        break;
                    case ReactionInfo reaction:
                        TryAddStateIfNotNull(userIdKey, reaction.UserId);
                        break;
                }
            }
        }

        return traceState;

        void TryAddStateIfNotNull(string name, object? value)
        {
            if (value is not null)
            {
                traceState.TryAdd($"{TelemetryConstants.TraceStatePrefix}{name}", value);
            }
        }
    }

    private async Task PublishAsync(INotification notification, CancellationToken cancellationToken)
    {
        var notificationName = notification.GetType().Name;

        // Skip tracing log notifications to avoid creating a span for every Discord log entry.
        using var traceActivity = notification is LogNotification
            ? null
            : _instrumentation.ActivitySource.CreateActivity(
                $"{nameof(DiscordEventListener)}.{nameof(PublishInBackgroundAsync)}: {{notificationName}}",
                ActivityKind.Internal);

        Dictionary<string, object>? traceState = null;
        if (notification is not LogNotification)
        {
            traceActivity?.Start();
            traceActivity?.SetTag("notificationName", notificationName);
            traceState = BuildTraceState(notification);
        }

        using var traceLogScope = traceState is null ? null : _logger.BeginScope(traceState);

        try
        {
            await _publisher.Publish(notification, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log.NotificationCancelled(notificationName);
        }
        catch (Exception ex)
        {
            traceActivity?.AddException(ex);
            traceActivity?.SetStatus(ActivityStatusCode.Error);
            _log.NotificationException(ex, notificationName);
        }
    }

    private sealed partial class Log(ILogger logger)
    {
        [LoggerMessage(
            Level = LogLevel.Error,
            Message = "An exception was thrown while publishing notification '{notificationName}'.")]
        public partial void NotificationException(Exception ex, string notificationName);

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Notification '{notificationName}' was cancelled because the application is stopping.")]
        public partial void NotificationCancelled(string notificationName);

        [LoggerMessage(Level = LogLevel.Error, Message = "Failed to publish notification in background.")]
        public partial void FailedToPublishInBackground(Exception ex);
    }
}
