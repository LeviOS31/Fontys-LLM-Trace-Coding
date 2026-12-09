using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Shared.Llm;
using Shouldly;

namespace Shared.Tests.Llm;

public class OllamaContinuationTests
{
    private const string ChatResponseWithLogprobs = """
        {"message":{"role":"assistant","content":" false"},
         "logprobs":[{"token":" false","logprob":-0.4,"top_logprobs":[
            {"token":" false","logprob":-0.4},{"token":" true","logprob":-1.1},{"token":" The","logprob":-4.5}]}],
         "prompt_eval_count":824,"eval_count":1}
        """;

    [Fact]
    public void ReadsTheNextTokenCandidatesAndTheTokenCounts()
    {
        var continuation = OllamaContinuation.FromChatResponse(JsonNode.Parse(ChatResponseWithLogprobs));

        continuation.Candidates.Select(c => c.Token).ShouldBe([" false", " true", " The"]);
        continuation.Candidates[1].LogProbability.ShouldBe(-1.1);
        continuation.InputTokens.ShouldBe(824);
        continuation.OutputTokens.ShouldBe(1);
    }

    [Fact]
    public void WithoutLogprobs_ThereAreNoCandidates()
    {
        var continuation = OllamaContinuation.FromChatResponse(JsonNode.Parse("""{"message":{"content":"x"}}"""));

        continuation.Candidates.ShouldBeEmpty();
        continuation.InputTokens.ShouldBe(0);
    }

    /// <summary>Plays Ollama: records the request body and answers with a chat response carrying logprobs.</summary>
    private sealed class FakeOllama : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public JsonNode? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Path = request.RequestUri!.AbsolutePath;
            Body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ChatResponseWithLogprobs) };
        }
    }

    private sealed class MetadataOnlyClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType == typeof(ChatClientMetadata)
                ? new ChatClientMetadata("ollama", new Uri("http://localhost:11434/"), "qwen3.5:35b-a3b")
                : null;

        public void Dispose() { }
    }

    [Fact]
    public async Task ContinueAssistant_AsksOllamaToContinueTheAssistantMessageForOneGreedyToken()
    {
        var ollama = new FakeOllama();
        var settings = new OllamaSettings();
        var client = new OllamaGuardedChatClient(
            new MetadataOnlyClient(),
            settings,
            new OllamaRequestLimiter(settings),
            new HttpClient(ollama) { BaseAddress = new Uri("http://localhost:11434/") }
        );

        var continuation = await client.ContinueAssistantAsync("JUDGE PROMPT", "It invents a fee.\nVerdict:", 20, CancellationToken.None);

        ollama.Path.ShouldBe("/api/chat");
        ollama.Body!["model"]!.GetValue<string>().ShouldBe("qwen3.5:35b-a3b");
        ollama.Body["stream"]!.GetValue<bool>().ShouldBeFalse();
        ollama.Body["logprobs"]!.GetValue<bool>().ShouldBeTrue();
        ollama.Body["top_logprobs"]!.GetValue<int>().ShouldBe(20);
        ollama.Body["messages"]![0]!["role"]!.GetValue<string>().ShouldBe("user");
        ollama.Body["messages"]![0]!["content"]!.GetValue<string>().ShouldBe("JUDGE PROMPT");
        ollama.Body["messages"]![1]!["role"]!.GetValue<string>().ShouldBe("assistant");
        ollama.Body["messages"]![1]!["content"]!.GetValue<string>().ShouldBe("It invents a fee.\nVerdict:");
        ollama.Body["options"]!["temperature"]!.GetValue<int>().ShouldBe(0);
        ollama.Body["options"]!["num_predict"]!.GetValue<int>().ShouldBe(1);
        continuation.Candidates.Count.ShouldBe(3);
    }

    [Fact]
    public async Task ContinueAssistant_ReportsAnUnreachableServerLikeOtherCalls()
    {
        var settings = new OllamaSettings();
        var client = new OllamaGuardedChatClient(
            new MetadataOnlyClient(),
            settings,
            new OllamaRequestLimiter(settings),
            new HttpClient(new RefusingHandler()) { BaseAddress = new Uri("http://localhost:11434/") }
        );

        var ex = await Should.ThrowAsync<LlmException>(() =>
            client.ContinueAssistantAsync("p", "a", 20, CancellationToken.None)
        );

        ex.ErrorCode.ShouldBe(ErrorCode.LlmUnavailable);
    }

    private sealed class RefusingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => throw new HttpRequestException("Connection refused");
    }
}
