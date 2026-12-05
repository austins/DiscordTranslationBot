namespace DiscordTranslationBot.Services;

internal interface ITranslationRateLimiter
{
    /// <summary>
    /// The message to respond with when a user is rate limited.
    /// </summary>
    public const string RateLimitedMessage = "You're translating too fast. Please wait a moment and try again.";

    /// <summary>
    /// Attempts to acquire a permit for a user to translate.
    /// </summary>
    /// <param name="userId">The ID of the user requesting a translation.</param>
    /// <returns><see langword="true" /> if the user can translate; <see langword="false" /> if rate limited.</returns>
    public bool TryAcquire(ulong userId);
}
