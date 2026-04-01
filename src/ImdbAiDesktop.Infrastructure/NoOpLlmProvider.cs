using System.Text;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Infrastructure;

public sealed class NoOpLlmProvider : ILLMProvider
{
    public Task<LlmResponse> AskAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        var useFrench = AppLocalization.UsesFrenchText();
        var blocks = request.ContextBlocks
            .Where(block => !string.IsNullOrWhiteSpace(block.Content))
            .OrderByDescending(block => block.Score)
            .Take(6)
            .ToArray();

        if (blocks.Length == 0)
        {
            return Task.FromResult(
                new LlmResponse(
                    Provider: "local-evidence-fallback",
                    Answer: useFrench
                        ? "Aucune preuve locale n'est encore disponible pour ce titre. Importez d'abord les details du titre et quelques reviews, puis relancez Ask."
                        : "No local evidence is available yet for this title. Import the title details and some reviews first, then ask again.",
                    Citations: Array.Empty<string>(),
                    ProviderResponseId: null));
        }

        var builder = new StringBuilder();
        builder.AppendLine(useFrench ? "Apercu des preuves locales" : "Local evidence preview");
        builder.AppendLine();

        if (request.ConversationHistory?.Count > 0)
        {
            builder.AppendLine(useFrench ? "Contexte recent du fil :" : "Recent thread context:");
            foreach (var turn in request.ConversationHistory.TakeLast(4))
            {
                builder.Append(turn.Role == LlmConversationRole.Assistant
                    ? (useFrench ? "- Assistant: " : "- Assistant: ")
                    : (useFrench ? "- Utilisateur: " : "- User: "));
                builder.AppendLine(TrimForAnswer(turn.Content));
            }

            builder.AppendLine();
        }

        var titleFacts = blocks.FirstOrDefault(block => block.SourceType == "title-facts");
        if (titleFacts is not null)
        {
            builder.AppendLine(titleFacts.Content.Trim());
            builder.AppendLine();
        }

        var corpusBlock = blocks.FirstOrDefault(block => block.SourceType == "review-corpus");
        if (corpusBlock is not null)
        {
            builder.AppendLine(corpusBlock.Content.Trim());
            builder.AppendLine();
        }

        var consensusBlock = blocks.FirstOrDefault(block => block.SourceType == "consensus");
        if (consensusBlock is not null)
        {
            builder.AppendLine(consensusBlock.Content.Trim());
            builder.AppendLine();
        }

        var signalBlocks = blocks
            .Where(block => block.SourceType is "positive-signals" or "critical-signals")
            .ToArray();
        if (signalBlocks.Length > 0)
        {
            builder.AppendLine(useFrench ? "Signaux recurrents dans les reviews :" : "Recurring review signals:");
            foreach (var block in signalBlocks)
            {
                builder.Append("- ");
                builder.Append(block.Label);
                builder.Append(": ");
                builder.AppendLine(TrimForAnswer(block.Content));
            }

            builder.AppendLine();
        }

        var reviewBlocks = blocks.Where(block => block.SourceType == "review").ToArray();
        if (reviewBlocks.Length > 0)
        {
            builder.AppendLine(useFrench ? "Reviews brutes les plus pertinentes :" : "Most relevant review evidence:");
            foreach (var block in reviewBlocks)
            {
                builder.Append("- ");
                builder.Append(block.Label);
                builder.Append(": ");
                builder.AppendLine(TrimForAnswer(block.Content));
            }

            builder.AppendLine();
        }

        var plotBlock = blocks.FirstOrDefault(block => block.SourceType == "plot");
        if (plotBlock is not null)
        {
            builder.Append(useFrench ? "Contexte de plot : " : "Plot context: ");
            builder.AppendLine(TrimForAnswer(plotBlock.Content));
            builder.AppendLine();
        }

        builder.Append(useFrench ? "Question posee : " : "Question asked: ");
        builder.AppendLine(request.Question.Trim());
        builder.AppendLine();
        builder.Append(
            useFrench
                ? "Cette reponse locale garde le workflow utilisable sans provider reseau. Le meme pack de preuves classe est reutilise quand un provider live est active, donc la surface de raisonnement reste inspectable."
                : "This fallback answer keeps the workflow usable without a networked provider. The same ranked evidence pack is reused when a live provider is enabled, so the reasoning surface stays inspectable.");

        return Task.FromResult(
            new LlmResponse(
                Provider: "local-evidence-fallback",
                Answer: builder.ToString().Trim(),
                Citations: blocks.Select(block => $"{block.SourceType}:{block.SourceId}").ToArray(),
                ProviderResponseId: null));
    }

    private static string TrimForAnswer(string value)
    {
        const int maxLength = 220;
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : $"{normalized[..maxLength].Trim()}...";
    }
}
