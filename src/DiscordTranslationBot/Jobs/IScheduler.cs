namespace DiscordTranslationBot.Jobs;

internal interface IScheduler
{
    /// <summary>
    /// The count tasks in the queue.
    /// </summary>
    public int Count { get; }

    /// <summary>
    /// Queues a Mediator command to run at a specific time.
    /// </summary>
    /// <param name="command">Mediator command to schedule.</param>
    /// <param name="executeAt">Time to execute the job at.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public Task ScheduleAsync(ICommand command, DateTimeOffset executeAt, CancellationToken cancellationToken);

    /// <summary>
    /// Queues a Mediator command to run at a specific time.
    /// </summary>
    /// <param name="command">Mediator command to schedule.</param>
    /// <param name="executionDelay">Delay for executing the job from now.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public Task ScheduleAsync(ICommand command, TimeSpan executionDelay, CancellationToken cancellationToken);

    /// <summary>
    /// Get the next scheduled job due to be executed.
    /// If a job exists, it is dequeued.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Scheduled job to be executed or null.</returns>
    public Task<ScheduledJob?> GetNextJobDueAsync(CancellationToken cancellationToken);
}
