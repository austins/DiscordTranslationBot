using System.ComponentModel.DataAnnotations;

namespace DiscordTranslationBot.Mediator;

/// <summary>
/// Exception thrown when a message fails validation.
/// </summary>
public sealed class MessageValidationException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MessageValidationException" /> class.
    /// </summary>
    /// <param name="messageName">Name of the message that failed validation.</param>
    /// <param name="validationResults">The validation results.</param>
    public MessageValidationException(string messageName, IReadOnlyList<ValidationResult> validationResults)
        : base(BuildExceptionMessage(messageName, validationResults))
    {
        ValidationResults = validationResults;
    }

    /// <summary>
    /// The validation results that caused the failure.
    /// </summary>
    public IReadOnlyList<ValidationResult> ValidationResults { get; }

    private static string BuildExceptionMessage(string messageName, IReadOnlyList<ValidationResult> validationResults)
    {
        return $"Message validation failed for '{messageName}':{string.Concat(
            validationResults.Select(
                x =>
                    $"{Environment.NewLine} -- Members: '{string.Join(", ", x.MemberNames)}' with the error: '{x.ErrorMessage}'."))}";
    }
}
