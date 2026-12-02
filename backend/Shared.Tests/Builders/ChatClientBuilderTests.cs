using Microsoft.Extensions.AI;
using NSubstitute;
using OllamaSharp;
using Shared.Builders;
using Shared.Llm;
using Shouldly;

namespace Shared.Tests.Builders;

public class ChatClientBuilderTests
{
    private static ChatClientBuilder CreateBuilder()
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient());
        var settings = new OllamaSettings();
        return new ChatClientBuilder(httpClientFactory, settings, new OllamaRequestLimiter(settings));
    }

    [Fact]
    public void Ollama_NeedsNoApiKeyAndIsGuarded()
    {
        var result = CreateBuilder()
            .WithProvider("ollama")
            .WithEndpoint(new Uri("http://localhost:11434"))
            .WithModel("qwen3.5:9b")
            .WithApiKey(null)
            .Build();

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<OllamaGuardedChatClient>();
        // The native client stays reachable, e.g. for the status check that lists installed models.
        var ollama = result.Value.GetService<OllamaApiClient>();
        ollama.ShouldNotBeNull();
        ollama.SelectedModel.ShouldBe("qwen3.5:9b");
        result.Value.GetService<ChatClientMetadata>()!.DefaultModelId.ShouldBe("qwen3.5:9b");
    }

    [Theory]
    [InlineData(null, "http://localhost:11434", "qwen3.5:9b")]
    [InlineData("ollama", null, "qwen3.5:9b")]
    [InlineData("ollama", "http://localhost:11434", " ")]
    [InlineData("unknown", "http://localhost:11434", "qwen3.5:9b")]
    public void IncompleteOrUnknownConfig_ReturnsConfigError(string? provider, string? endpoint, string model)
    {
        var result = CreateBuilder()
            .WithProvider(provider)
            .WithEndpoint(endpoint is null ? null : new Uri(endpoint))
            .WithModel(model)
            .Build();

        result.IsError.ShouldBeTrue();
        result.ErrorCode.ShouldBe(ErrorCode.LlmConfigError);
    }
}
