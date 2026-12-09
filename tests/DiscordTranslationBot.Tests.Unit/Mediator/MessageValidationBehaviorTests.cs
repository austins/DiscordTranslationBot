using DiscordTranslationBot.Mediator;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace DiscordTranslationBot.Tests.Unit.Mediator;

internal sealed class MessageValidationBehaviorTests
{
    private readonly MessageValidationBehavior<IMessage, bool> _sut = new();

    [Test]
    public async Task Handle_ValidMessage_NotValidatable_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var message = IMessage.Mock();

        // Act & Assert
        await Assert.That(async () => await _sut.Handle(
                message.Object,
                (_, _) => ValueTask.FromResult(true),
                cancellationToken))
            .ThrowsNothing();
    }

    [Test]
    public async Task Handle_ValidMessage_Success(CancellationToken cancellationToken)
    {
        // Arrange
        var message = new MessageFake
        {
            Name = "Test",
            Value = 1,
        };

        // Act & Assert
        await Assert.That(async () => await _sut.Handle(
                message,
                (_, _) => ValueTask.FromResult(true),
                cancellationToken))
            .ThrowsNothing();
    }

    [Test]
    public async Task Handle_InvalidMessage_Throws(CancellationToken cancellationToken)
    {
        // Arrange
        var message = new MessageFake
        {
            Name = null,
            Value = 0,
        };

        // Act & Assert
        var exception = await Assert.That(async () => await _sut.Handle(
                message,
                (_, _) => ValueTask.FromResult(true),
                cancellationToken))
            .Throws<MessageValidationException>();
        await Assert.That(exception!.ValidationResults)
            .HasSingleItem(x => x.MemberNames.Contains(nameof(message.Name)))
            .And.HasSingleItem(x => x.MemberNames.Contains(nameof(message.Value)))
            .And.Count().IsEqualTo(2);
    }

    private sealed class MessageFake : IMessage
    {
        [Required]
        public string? Name { get; init; }

        [Range(0, int.MaxValue, MinimumIsExclusive = true)]
        public required int Value { get; init; }
    }
}
