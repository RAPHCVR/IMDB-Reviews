using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ImdbAiDesktop.Core.Interfaces;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;

namespace ImdbAiDesktop.Infrastructure;

public sealed class OpenAiLlmProvider(
    HttpClient httpClient,
    ISettingsService settingsService,
    NoOpLlmProvider fallbackProvider) : ILLMProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string ResponsesEndpoint = "https://api.openai.com/v1/responses";

    public async Task<LlmResponse> AskAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        if (ShouldForceLocalFallback())
        {
            return await fallbackProvider.AskAsync(request, cancellationToken);
        }

        var apiKey = await settingsService.GetSecretAsync("openai_api_key", cancellationToken);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return await fallbackProvider.AskAsync(request, cancellationToken);
        }

        var settings = await settingsService.GetAsync(cancellationToken);
        var model = OpenAiModels.NormalizePreferredModel(settings.PreferredOpenAiModel);
        var askProfile = OpenAiModels.GetAskProfile(request.AskProfile);

        var validCitations = request.ContextBlocks
            .Select(block => $"{block.SourceType}:{block.SourceId}")
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (validCitations.Count == 0)
        {
            return await fallbackProvider.AskAsync(request, cancellationToken);
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, settings.RequestTimeoutSeconds)));

            using var message = new HttpRequestMessage(HttpMethod.Post, ResponsesEndpoint);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            message.Content = new StringContent(
                JsonSerializer.Serialize(BuildRequestPayload(request, validCitations, askProfile, model), JsonOptions),
                Encoding.UTF8,
                "application/json");

            using var response = await httpClient.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token);

            var payload = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return await BuildUnavailableFallbackAsync(request, cancellationToken);
            }

            if (!TryExtractOutputText(payload, out var outputText) || string.IsNullOrWhiteSpace(outputText))
            {
                return await BuildUnavailableFallbackAsync(request, cancellationToken);
            }

            TryExtractResponseId(payload, out var providerResponseId);

            if (TryParseStructuredResponse(outputText, validCitations, out var answer, out var citations))
            {
                return new LlmResponse($"openai:{model}", answer, citations, providerResponseId);
            }

            return new LlmResponse(
                Provider: $"openai:{model}",
                Answer: outputText.Trim(),
                Citations: ExtractCitationsFromText(outputText, validCitations),
                ProviderResponseId: providerResponseId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return await BuildUnavailableFallbackAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            return await BuildUnavailableFallbackAsync(request, cancellationToken);
        }
    }

    private static bool ShouldForceLocalFallback()
    {
        return IsEnabled("IMDB_AI_DESKTOP_DISABLE_LLM_NETWORK") ||
               !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IMDB_AI_DESKTOP_AUTOMATION_SCENARIO"));
    }

    private static bool IsEnabled(string variableName)
    {
        var value = Environment.GetEnvironmentVariable(variableName);
        return value is not null &&
               (value.Equals("1", StringComparison.OrdinalIgnoreCase) ||
                value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                value.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<LlmResponse> BuildUnavailableFallbackAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var fallback = await fallbackProvider.AskAsync(request, cancellationToken);
        return fallback with
        {
            Provider = "openai-unavailable/local-evidence-fallback",
        };
    }

    private static string BuildInstructions(AskProfileDefinition askProfile)
    {
        var useFrench = AppLocalization.UsesFrenchText();
        var reasoningText = AskProfileText.GetReasoningEffortText(askProfile.ReasoningEffort);
        var verbosityText = AskProfileText.GetVerbosityText(askProfile.TextVerbosity);
        var builder = new StringBuilder();
        if (useFrench)
        {
            builder.AppendLine("Tu reponds a des questions ancrees sur exactement un titre IMDb.");
            builder.AppendLine();
            builder.AppendLine("Objectif :");
            builder.AppendLine("1. Lis chaque bloc de preuves.");
            builder.AppendLine("2. Identifie le signal de note, le consensus des reviews ecrites, les eloges recurrents, les critiques recurrentes, et tout signal de decalage ou de desaccord.");
            builder.AppendLine("3. Reponds a la question en t'appuyant uniquement sur le pack de preuves fourni.");
            builder.AppendLine("4. Si les preuves sont minces, partielles ou contradictoires, dis-le clairement.");
            builder.AppendLine();
            builder.AppendLine("Regles critiques :");
            builder.AppendLine("- Utilise uniquement le pack de preuves fourni.");
            builder.AppendLine("- N'utilise aucune connaissance externe.");
            builder.AppendLine("- N'invente ni themes, ni comptages, ni citations.");
            builder.AppendLine("- Quand ils divergent, traite les blocs corpus et consensus comme des preuves plus fortes qu'une review brute isolee.");
            builder.AppendLine("- Distingue les tendances larges des opinions isolees.");
            builder.AppendLine("- Si des blocs query-focus ou review-focus sont presents, traite-les comme les meilleures preuves pour les questions de scene, personnage ou detail rare.");
            builder.AppendLine("- Si le bloc query-focus dit que les mentions directes sont etroites ou absentes, dis-le clairement au lieu d'extrapoler.");
            builder.AppendLine("- Reponds dans la langue de la question. Si la langue est ambigue, privilegie le francais.");
            builder.AppendLine("- Garde une reponse analytique, centree sur les notes, le consensus des reviews, l'echelle de l'audience, les signaux de desaccord et les limites de couverture quand c'est pertinent.");
            builder.AppendLine();
            builder.AppendLine("Guide du mode :");
            builder.AppendLine($"- Mode actuel : {askProfile.Label}.");
            builder.AppendLine($"- Effort de raisonnement : {reasoningText}. Verbosite du texte : {verbosityText}.");
            builder.AppendLine($"- {BuildModeGuidance(askProfile.Profile, useFrench)}");
            builder.AppendLine();
            builder.AppendLine("Sortie :");
            builder.AppendLine("Retourne uniquement un JSON strict de cette forme :");
            builder.AppendLine("{\"answer\":\"...\",\"citations\":[\"source-type:source-id\"]}");
            builder.AppendLine("- answer doit etre une seule chaine.");
            builder.AppendLine("- citations doit contenir uniquement des ids presents dans la liste des citations autorisees.");
            builder.AppendLine("- N'ecris rien avant ou apres l'objet JSON.");
        }
        else
        {
            builder.AppendLine("You answer grounded questions about exactly one IMDb title.");
            builder.AppendLine();
            builder.AppendLine("Task:");
            builder.AppendLine("1. Read every evidence block.");
            builder.AppendLine("2. Identify the rating signal, written-review consensus, repeated praise, repeated criticism, and any mismatch or disagreement signal.");
            builder.AppendLine("3. Answer the question using only the supplied evidence pack.");
            builder.AppendLine("4. If the evidence is thin, partial, or conflicting, say so plainly.");
            builder.AppendLine();
            builder.AppendLine("Critical rules:");
            builder.AppendLine("- Use only the supplied evidence pack.");
            builder.AppendLine("- Do not use outside knowledge.");
            builder.AppendLine("- Do not invent themes, counts, quotes, or citations.");
            builder.AppendLine("- Treat corpus and consensus blocks as stronger evidence than a single raw review when they disagree.");
            builder.AppendLine("- Distinguish broad patterns from isolated opinions.");
            builder.AppendLine("- If query-focus or review-focus blocks are present, treat them as the best evidence for scene, character, or rare-detail questions.");
            builder.AppendLine("- If the query-focus block says direct mentions are narrow or absent, say that plainly instead of extrapolating.");
            builder.AppendLine("- Respond in the same language as the question. If the language is ambiguous, default to English.");
            builder.AppendLine("- Keep the answer analytical and focused on ratings, review consensus, audience scale, disagreement signals, and coverage limits when relevant.");
            builder.AppendLine();
            builder.AppendLine("Mode guidance:");
            builder.AppendLine($"- Current mode: {askProfile.Label}.");
            builder.AppendLine($"- Reasoning effort: {reasoningText}. Text verbosity: {verbosityText}.");
            builder.AppendLine($"- {BuildModeGuidance(askProfile.Profile, useFrench)}");
            builder.AppendLine();
            builder.AppendLine("Output:");
            builder.AppendLine("Return strict JSON only with this shape:");
            builder.AppendLine("{\"answer\":\"...\",\"citations\":[\"source-type:source-id\"]}");
            builder.AppendLine("- The answer must be a single string.");
            builder.AppendLine("- Citations must contain only source ids that appear in the allowed citation list.");
            builder.AppendLine("- Output nothing before or after the JSON object.");
        }

        return builder.ToString().Trim();
    }

    private static Dictionary<string, object> BuildRequestPayload(
        LlmRequest request,
        IReadOnlyCollection<string> validCitations,
        AskProfileDefinition askProfile,
        string model)
    {
        var payload = new Dictionary<string, object>
        {
            ["model"] = model,
            ["reasoning"] = new Dictionary<string, string>
            {
                ["effort"] = askProfile.ReasoningEffort,
            },
            ["text"] = new Dictionary<string, string>
            {
                ["verbosity"] = askProfile.TextVerbosity,
            },
            ["instructions"] = BuildInstructions(askProfile),
            ["input"] = BuildInput(
                request,
                validCitations,
                askProfile,
                includeConversationHistory: string.IsNullOrWhiteSpace(request.PreviousProviderResponseId)),
        };

        if (!string.IsNullOrWhiteSpace(request.PreviousProviderResponseId))
        {
            payload["previous_response_id"] = request.PreviousProviderResponseId;
        }

        return payload;
    }

    private static string BuildInput(
        LlmRequest request,
        IReadOnlyCollection<string> validCitations,
        AskProfileDefinition askProfile,
        bool includeConversationHistory)
    {
        var useFrench = AppLocalization.UsesFrenchText();
        var reasoningText = AskProfileText.GetReasoningEffortText(askProfile.ReasoningEffort);
        var verbosityText = AskProfileText.GetVerbosityText(askProfile.TextVerbosity);
        var builder = new StringBuilder();
        builder.AppendLine(useFrench ? "Question :" : "Question:");
        builder.AppendLine(request.Question.Trim());
        builder.AppendLine();

        if (!string.IsNullOrWhiteSpace(request.TitleId))
        {
            builder.Append(useFrench ? "Identifiant du titre : " : "Title id: ");
            builder.AppendLine(request.TitleId);
            builder.AppendLine();
        }

        if (includeConversationHistory && request.ConversationHistory?.Count > 0)
        {
            builder.AppendLine(useFrench ? "Fil de conversation recent :" : "Recent conversation thread:");
            foreach (var turn in request.ConversationHistory.TakeLast(6))
            {
                builder.AppendLine(
                    turn.Role == LlmConversationRole.Assistant
                        ? (useFrench ? "Assistant :" : "Assistant:")
                        : (useFrench ? "Utilisateur :" : "User:"));
                builder.AppendLine(TrimForPrompt(turn.Content, 800));
                if (turn.Citations is { Count: > 0 })
                {
                    builder.Append(useFrench ? "Citations : " : "Citations: ");
                    builder.AppendLine(string.Join(", ", turn.Citations.Where(value => !string.IsNullOrWhiteSpace(value)).Take(6)));
                }

                builder.AppendLine();
            }
        }

        builder.AppendLine(useFrench ? "Mode de reponse :" : "Response mode:");
        builder.AppendLine($"{askProfile.Label} ({(useFrench ? "raisonnement" : "reasoning")} {reasoningText}, {(useFrench ? "verbosite" : "verbosity")} {verbosityText})");
        builder.AppendLine();

        builder.AppendLine(useFrench
            ? $"Pack de preuves ({request.ContextBlocks.Count} bloc(s)) :"
            : $"Evidence pack ({request.ContextBlocks.Count} block(s)):");
        foreach (var block in request.ContextBlocks.OrderByDescending(item => item.Score))
        {
            builder.Append('[');
            builder.Append(block.SourceType);
            builder.Append(':');
            builder.Append(block.SourceId);
            builder.AppendLine("]");

            builder.Append(useFrench ? "Libelle : " : "Label: ");
            builder.AppendLine(block.Label.Trim());
            builder.Append("Score: ");
            builder.AppendLine(block.Score.ToString("0.000", CultureInfo.InvariantCulture));
            builder.Append(useFrench ? "Contenu : " : "Content: ");
            builder.AppendLine(TrimForPrompt(block.Content, askProfile.MaxPromptBlockLength));
            builder.AppendLine();
        }

        builder.AppendLine(useFrench ? "Citations autorisees :" : "Allowed citations:");
        builder.AppendLine(string.Join(", ", validCitations));
        builder.AppendLine();
        builder.AppendLine(useFrench ? "Retourne uniquement du JSON." : "Return JSON only.");
        return builder.ToString();
    }

    private static string BuildModeGuidance(AskResponseProfile askProfile, bool useFrench)
    {
        if (useFrench)
        {
            return askProfile switch
            {
                AskResponseProfile.Fast => "Priorise l'explication la plus solide et au plus une reserve importante. Un seul court paragraphe suffit.",
                AskResponseProfile.Deep => "Synthetise le panorama des reviews, explique les signaux de desaccord, et nomme les limites de preuve. Jusqu'a deux courts paragraphes conviennent.",
                _ => "Couvre l'explication principale, les eloges ou critiques recurrents, et tout decalage notable en un ou deux courts paragraphes.",
            };
        }

        return askProfile switch
        {
            AskResponseProfile.Fast => "Prioritize the strongest explanation and at most one important caveat. Keep the answer to one short paragraph.",
            AskResponseProfile.Deep => "Synthesize the broader review picture, explain disagreement signals, and call out evidence limits. Up to two short paragraphs is fine.",
            _ => "Cover the main explanation, repeated praise or criticism, and any notable mismatch in one or two short paragraphs.",
        };
    }

    private static string TrimForPrompt(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : $"{normalized[..maxLength].Trim()}...";
    }

    private static bool TryExtractOutputText(string payload, out string outputText)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        if (root.TryGetProperty("output_text", out var outputTextElement) &&
            outputTextElement.ValueKind == JsonValueKind.String)
        {
            outputText = outputTextElement.GetString() ?? string.Empty;
            return !string.IsNullOrWhiteSpace(outputText);
        }

        if (root.TryGetProperty("output", out var outputElement) &&
            outputElement.ValueKind == JsonValueKind.Array)
        {
            var segments = new List<string>();
            foreach (var item in outputElement.EnumerateArray())
            {
                if (!item.TryGetProperty("content", out var contentElement) ||
                    contentElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var content in contentElement.EnumerateArray())
                {
                    if (!content.TryGetProperty("type", out var typeElement) ||
                        typeElement.ValueKind != JsonValueKind.String ||
                        !string.Equals(typeElement.GetString(), "output_text", StringComparison.OrdinalIgnoreCase) ||
                        !content.TryGetProperty("text", out var textElement) ||
                        textElement.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    var text = textElement.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        segments.Add(text);
                    }
                }
            }

            outputText = string.Join(Environment.NewLine, segments);
            return !string.IsNullOrWhiteSpace(outputText);
        }

        outputText = string.Empty;
        return false;
    }

    private static bool TryExtractResponseId(string payload, out string? providerResponseId)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        if (root.TryGetProperty("id", out var idElement) &&
            idElement.ValueKind == JsonValueKind.String)
        {
            providerResponseId = idElement.GetString();
            return !string.IsNullOrWhiteSpace(providerResponseId);
        }

        providerResponseId = null;
        return false;
    }

    private static bool TryParseStructuredResponse(
        string outputText,
        IReadOnlySet<string> validCitations,
        out string answer,
        out IReadOnlyList<string> citations)
    {
        answer = string.Empty;
        citations = Array.Empty<string>();

        var candidateJson = TryExtractJsonObject(outputText);
        if (candidateJson is null)
        {
            return false;
        }

        using var document = JsonDocument.Parse(candidateJson);
        if (!document.RootElement.TryGetProperty("answer", out var answerElement) ||
            answerElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        answer = answerElement.GetString()?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(answer))
        {
            return false;
        }

        if (document.RootElement.TryGetProperty("citations", out var citationsElement) &&
            citationsElement.ValueKind == JsonValueKind.Array)
        {
            citations = citationsElement
                .EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString())
                .Where(item => !string.IsNullOrWhiteSpace(item) && validCitations.Contains(item!))
                .Cast<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        return true;
    }

    private static string? TryExtractJsonObject(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstLineBreak = trimmed.IndexOf('\n');
            if (firstLineBreak >= 0)
            {
                trimmed = trimmed[(firstLineBreak + 1)..];
            }

            var closingFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (closingFence >= 0)
            {
                trimmed = trimmed[..closingFence];
            }
        }

        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        return trimmed[start..(end + 1)];
    }

    private static IReadOnlyList<string> ExtractCitationsFromText(
        string outputText,
        IReadOnlySet<string> validCitations)
    {
        return validCitations
            .Where(citation => outputText.Contains(citation, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }
}
