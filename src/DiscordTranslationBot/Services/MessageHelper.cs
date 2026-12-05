using Discord;
using DiscordTranslationBot.Providers.Translation.Models;
using System.Text;
using IMessage = Discord.IMessage;

namespace DiscordTranslationBot.Services;

internal sealed class MessageHelper : IMessageHelper
{
    public string BuildTranslationReplyWithReference(
        IMessage referencedMessage,
        TranslationResult translationResult,
        ulong? interactionUserId = null)
    {
        var stringBuilder =
            new StringBuilder(interactionUserId is null ? "You" : MentionUtils.MentionUser(interactionUserId.Value))
                .Append(" translated ")
                .Append(referencedMessage.GetJumpUrl());

        if (interactionUserId != referencedMessage.Author.Id)
        {
            stringBuilder.Append(" by ").Append(MentionUtils.MentionUser(referencedMessage.Author.Id));
        }

        if (!string.IsNullOrWhiteSpace(translationResult.DetectedLanguageCode))
        {
            stringBuilder
                .Append(" from ")
                .Append(
                    Format.Italics(translationResult.DetectedLanguageName ?? translationResult.DetectedLanguageCode));
        }

        return stringBuilder
            .Append(" to ")
            .Append(Format.Italics(translationResult.TargetLanguageName ?? translationResult.TargetLanguageCode))
            .Append(":\n")
            .Append(Format.BlockQuote(translationResult.TranslatedText))
            .ToString();
    }
}
