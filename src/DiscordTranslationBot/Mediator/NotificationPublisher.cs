using DiscordTranslationBot.Extensions;
using DiscordTranslationBot.Notifications.Events;
using System.Diagnostics;

namespace DiscordTranslationBot.Mediator;

internal sealed partial class NotificationPublisher : INotificationPublisher
{
    private readonly Log _log;
    private readonly TaskWhenAllPublisher _taskWhenAllPublisher = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationPublisher" /> class.
    /// </summary>
    /// <param name="logger">Logs handler execution time except for Discord log notifications.</param>
    public NotificationPublisher(ILogger<NotificationPublisher> logger)
    {
        _log = new Log(logger);
    }

    /// <summary>
    /// Validates a notification and runs its handlers concurrently.
    /// </summary>
    /// <typeparam name="TNotification">The notification type.</typeparam>
    /// <param name="handlers">The handlers registered for the notification.</param>
    /// <param name="notification">The notification to validate and publish.</param>
    /// <param name="cancellationToken">The cancellation token passed to each handler.</param>
    /// <returns>A task that completes when the handlers finish.</returns>
    /// <exception cref="MessageValidationException">The notification failed validation.</exception>
    /// <exception cref="OperationCanceledException">
    /// A handler propagated cancellation, or cancellation was requested and all aggregated failures were cancellations.
    /// </exception>
    public async ValueTask Publish<TNotification>(
        NotificationHandlers<TNotification> handlers,
        TNotification notification,
        CancellationToken cancellationToken)
        where TNotification : INotification
    {
        if (!notification.TryValidate(out var validationResults))
        {
            throw new MessageValidationException(notification.GetType().Name, validationResults);
        }

        long? startingTimestamp = notification is LogNotification ? null : Stopwatch.GetTimestamp();

        try
        {
            await _taskWhenAllPublisher.Publish(handlers, notification, cancellationToken);
        }
        catch (AggregateException ex) when (
            cancellationToken.IsCancellationRequested
            && ex.Flatten().InnerExceptions is { Count: > 0 } errors
            && errors.All(static error => error is OperationCanceledException))
        {
            // TaskWhenAllPublisher wraps cancellations when multiple handlers receive a notification.
            throw new OperationCanceledException(null, ex, cancellationToken);
        }

        if (startingTimestamp is not null)
        {
            var elapsed = Stopwatch.GetElapsedTime(startingTimestamp.Value);
            _log.NotificationHandlersExecuted(notification.GetType().Name, elapsed.TotalMilliseconds);
        }
    }

    private sealed partial class Log(ILogger logger)
    {
        [LoggerMessage(
            Level = LogLevel.Debug,
            Message = "Executed notification handler(s) for '{notificationName}'. Elapsed time: {elapsedMs}ms.")]
        public partial void NotificationHandlersExecuted(string notificationName, double elapsedMs);
    }
}
