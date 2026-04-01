using System.Net;
using System.Text;
using System.Text.Json;
using ImdbAiDesktop.Core.Models;
using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Tests.TestSupport;

namespace ImdbAiDesktop.Tests;

public sealed class OpenAiLlmProviderTests
{
    [Fact]
    public async Task AskAsync_without_api_key_uses_local_fallback()
    {
        using var culture = new CultureScope("en-US");
        var settings = new FakeSettingsService();
        var handler = new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"output_text":"unused"}""", Encoding.UTF8, "application/json"),
            });
        var provider = new OpenAiLlmProvider(new HttpClient(handler), settings, new NoOpLlmProvider());

        var response = await provider.AskAsync(CreateRequest());

        Assert.Equal("local-evidence-fallback", response.Provider);
        Assert.Contains("Local evidence preview", response.Answer);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AskAsync_with_api_key_returns_structured_openai_answer()
    {
        using var culture = new CultureScope("en-US");
        var settings = new FakeSettingsService();
        settings.Secrets["openai_api_key"] = "test-key";
        var askProfile = OpenAiModels.GetAskProfile(AskResponseProfile.Balanced);

        var handler = new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "id": "resp_123",
                      "output": [
                        {
                          "content": [
                            {
                              "type": "output_text",
                              "text": "{\"answer\":\"The imported evidence points to strong audience approval and a highly aligned review set.\",\"citations\":[\"title-facts:tt0133093\",\"review:rv1\"]}"
                            }
                          ]
                        }
                      ]
                    }
                    """,
                    Encoding.UTF8,
                    "application/json"),
            });
        var provider = new OpenAiLlmProvider(new HttpClient(handler), settings, new NoOpLlmProvider());

        var response = await provider.AskAsync(CreateRequest());

        Assert.Equal($"openai:{OpenAiModels.DefaultPreferredModel}", response.Provider);
        Assert.Equal("The imported evidence points to strong audience approval and a highly aligned review set.", response.Answer);
        Assert.Equal(new[] { "title-facts:tt0133093", "review:rv1" }, response.Citations);
        Assert.Equal("resp_123", response.ProviderResponseId);
        Assert.Single(handler.Requests);
        Assert.Equal("Bearer test-key", handler.Requests[0].Headers.Authorization?.ToString());
        using var requestJson = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Equal(OpenAiModels.DefaultPreferredModel, requestJson.RootElement.GetProperty("model").GetString());
        Assert.Equal(askProfile.ReasoningEffort, requestJson.RootElement.GetProperty("reasoning").GetProperty("effort").GetString());
        Assert.Equal(askProfile.TextVerbosity, requestJson.RootElement.GetProperty("text").GetProperty("verbosity").GetString());
        Assert.Contains("Balanced", requestJson.RootElement.GetProperty("instructions").GetString());
        Assert.Contains("query-focus or review-focus blocks", requestJson.RootElement.GetProperty("instructions").GetString());
        Assert.Contains("Balanced (reasoning low, verbosity low)", requestJson.RootElement.GetProperty("input").GetString());
    }

    [Fact]
    public async Task AskAsync_when_openai_is_unavailable_falls_back_without_throwing()
    {
        using var culture = new CultureScope("en-US");
        var settings = new FakeSettingsService();
        settings.Secrets["openai_api_key"] = "test-key";

        var handler = new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.BadGateway)
            {
                Content = new StringContent("""{"error":{"message":"upstream failed"}}""", Encoding.UTF8, "application/json"),
            });
        var provider = new OpenAiLlmProvider(new HttpClient(handler), settings, new NoOpLlmProvider());

        var response = await provider.AskAsync(CreateRequest());

        Assert.Equal("openai-unavailable/local-evidence-fallback", response.Provider);
        Assert.Contains("Local evidence preview", response.Answer);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task AskAsync_with_deep_profile_uses_medium_reasoning_and_medium_verbosity()
    {
        using var culture = new CultureScope("en-US");
        var settings = new FakeSettingsService();
        settings.Secrets["openai_api_key"] = "test-key";
        var askProfile = OpenAiModels.GetAskProfile(AskResponseProfile.Deep);

        var handler = new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"output_text":"{\"answer\":\"Deep review synthesis.\",\"citations\":[\"title-facts:tt0133093\"]}"}""", Encoding.UTF8, "application/json"),
            });
        var provider = new OpenAiLlmProvider(new HttpClient(handler), settings, new NoOpLlmProvider());

        var response = await provider.AskAsync(CreateRequest(AskResponseProfile.Deep));

        Assert.Equal($"openai:{OpenAiModels.DefaultPreferredModel}", response.Provider);
        using var requestJson = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Equal(askProfile.ReasoningEffort, requestJson.RootElement.GetProperty("reasoning").GetProperty("effort").GetString());
        Assert.Equal(askProfile.TextVerbosity, requestJson.RootElement.GetProperty("text").GetProperty("verbosity").GetString());
        Assert.Contains("Deep", requestJson.RootElement.GetProperty("instructions").GetString());
        Assert.Contains("Deep (reasoning medium, verbosity medium)", requestJson.RootElement.GetProperty("input").GetString());
    }

    [Fact]
    public async Task AskAsync_with_previous_response_id_includes_thread_resume_id()
    {
        using var culture = new CultureScope("en-US");
        var settings = new FakeSettingsService();
        settings.Secrets["openai_api_key"] = "test-key";

        var handler = new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"resp_456","output_text":"{\"answer\":\"Follow-up answer.\",\"citations\":[\"title-facts:tt0133093\"]}"}""", Encoding.UTF8, "application/json"),
            });
        var provider = new OpenAiLlmProvider(new HttpClient(handler), settings, new NoOpLlmProvider());

        var response = await provider.AskAsync(
            new LlmRequest(
                Question: "What about the follow-up?",
                TitleId: "tt0133093",
                ContextBlocks:
                [
                    new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
                ],
                AskProfile: AskResponseProfile.Balanced,
                ConversationHistory:
                [
                    new LlmConversationTurn(LlmConversationRole.User, "Why is it rated this way?"),
                    new LlmConversationTurn(LlmConversationRole.Assistant, "Because the audience score and reviews align.", new[] { "title-facts:tt0133093" }),
                ],
                PreviousProviderResponseId: "resp_prev"));

        Assert.Equal("resp_456", response.ProviderResponseId);
        using var requestJson = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Equal("resp_prev", requestJson.RootElement.GetProperty("previous_response_id").GetString());
        Assert.DoesNotContain("Recent conversation thread", requestJson.RootElement.GetProperty("input").GetString());
    }

    [Fact]
    public async Task AskAsync_in_french_culture_sends_french_prompt_and_french_fallback()
    {
        using var culture = new CultureScope("fr-FR");
        var settings = new FakeSettingsService();
        settings.Secrets["openai_api_key"] = "test-key";

        var handler = new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"output_text":"{\"answer\":\"Les preuves importees pointent vers une forte adhesion du public.\",\"citations\":[\"title-facts:tt0133093\"]}"}""", Encoding.UTF8, "application/json"),
            });
        var provider = new OpenAiLlmProvider(new HttpClient(handler), settings, new NoOpLlmProvider());

        var response = await provider.AskAsync(CreateRequest());

        Assert.Equal($"openai:{OpenAiModels.DefaultPreferredModel}", response.Provider);
        using var requestJson = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Contains("Tu reponds a des questions ancrees", requestJson.RootElement.GetProperty("instructions").GetString());
        Assert.Contains("query-focus ou review-focus", requestJson.RootElement.GetProperty("instructions").GetString());
        Assert.Contains("Mode de reponse", requestJson.RootElement.GetProperty("input").GetString());
        Assert.Contains("Citations autorisees", requestJson.RootElement.GetProperty("input").GetString());

        var fallback = await new OpenAiLlmProvider(new HttpClient(handler), new FakeSettingsService(), new NoOpLlmProvider())
            .AskAsync(CreateRequest());
        Assert.Contains("Apercu des preuves locales", fallback.Answer);
    }

    private static LlmRequest CreateRequest(AskResponseProfile askProfile = AskResponseProfile.Balanced)
    {
        return new LlmRequest(
            Question: "Why is this title rated this way?",
            TitleId: "tt0133093",
            ContextBlocks:
            [
                new RetrievalContextBlock("title-facts", "tt0133093", "tt0133093", "Matrix snapshot", "Rated 8.7/10 from 2.2M votes.", 1.0),
                new RetrievalContextBlock("review", "rv1", "tt0133093", "Wake up", "Follow the white rabbit.", 0.8),
            ],
            AskProfile: askProfile);
    }

    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> RequestBodies { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null
                ? string.Empty
                : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
            return Task.FromResult(responder(request));
        }
    }
}
