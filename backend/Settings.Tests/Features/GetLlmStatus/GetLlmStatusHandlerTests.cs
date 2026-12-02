using Mediator;
using Microsoft.Extensions.AI;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Settings.Contracts.Features.GetLlmConfig;
using Settings.Features.GetLlmStatus;
using Shared;
using Shared.Interfaces;
using Shouldly;

namespace Settings.Tests.Features.GetLlmStatus;

public class GetLlmStatusHandlerTests
{
    [Fact]
    public async Task WhenGetLlmConfigFails_ReturnsErrorCode()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var chatClientBuilder = Substitute.For<IChatClientBuilder>();

        mediator.Send(Arg.Any<GetLlmConfigQuery>(), Arg.Any<CancellationToken>()).Returns(ErrorCode.LlmConfigError);

        var handler = new GetLlmStatusHandler(mediator, chatClientBuilder);
        var request = new GetLlmStatusQuery { UserId = Guid.NewGuid() };

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.LlmConfigError);
    }

    [Fact]
    public async Task WhenBuildReturnsError_ReturnsConfigError()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var chatClientBuilder = Substitute.For<IChatClientBuilder>();

        // mediator first — before any Arg.Any builder setups
        mediator
            .Send(Arg.Any<GetLlmConfigQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetLlmConfigResponse
                {
                    ProviderName = "invalid",
                    Endpoint = new Uri("http://localhost"),
                    ModelName = "",
                    ApiKey = Guid.NewGuid().ToString(),
                }
            );

        chatClientBuilder.WithProvider(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.WithEndpoint(Arg.Any<Uri>()).Returns(chatClientBuilder);
        chatClientBuilder.WithModel(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.WithApiKey(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.Build().Returns(ErrorCode.LlmConfigError);

        var handler = new GetLlmStatusHandler(mediator, chatClientBuilder);
        var request = new GetLlmStatusQuery { UserId = Guid.NewGuid() };

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.LlmConfigError);
    }

    [Fact]
    public async Task WhenConfigIsValidButPingFails_ReturnsIsConnectedFalseWithMetadata()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var chatClientBuilder = Substitute.For<IChatClientBuilder>();
        var chatClient = Substitute.For<IChatClient>();

        // mediator first — before any Arg.Any builder setups
        mediator
            .Send(Arg.Any<GetLlmConfigQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetLlmConfigResponse
                {
                    ProviderName = "Ollama",
                    Endpoint = new Uri("http://localhost:9999"),
                    ModelName = "dummy",
                    ApiKey = Guid.NewGuid().ToString(),
                }
            );

        chatClientBuilder.WithProvider(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.WithEndpoint(Arg.Any<Uri>()).Returns(chatClientBuilder);
        chatClientBuilder.WithModel(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.WithApiKey(Arg.Any<string>()).Returns(chatClientBuilder);

        chatClientBuilder.Build().Returns(Result.Success(chatClient));

        // GetResponseAsync(string) is an extension method — mock the actual interface method instead
        chatClient
            .GetResponseAsync(Arg.Any<IList<ChatMessage>>(), Arg.Any<ChatOptions>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("simulated failure"));

        chatClient
            .GetService<ChatClientMetadata>()
            .Returns(new ChatClientMetadata("ollama", new Uri("http://localhost:9999"), "dummy"));

        var handler = new GetLlmStatusHandler(mediator, chatClientBuilder);
        var request = new GetLlmStatusQuery { UserId = Guid.NewGuid() };

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.IsConnected.ShouldBeFalse();
        result.Value.ProviderName.ShouldBe("ollama");
        result.Value.Endpoint.ShouldBe(new Uri("http://localhost:9999"));
        result.Value.ModelName.ShouldBe("dummy");
    }

    // ---- Ollama: checks the installed models instead of running a prompt ----

    /// <summary>Plays the Ollama server: answers /api/tags with the given models and records every request path.</summary>
    private sealed class FakeOllamaServer(string[]? installedModels) : HttpMessageHandler
    {
        public List<string> RequestedPaths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestedPaths.Add(request.RequestUri!.AbsolutePath);
            if (installedModels is null)
            {
                throw new HttpRequestException("Connection refused");
            }

            var models = string.Join(",", installedModels.Select(m => $$"""{"name":"{{m}}","model":"{{m}}"}"""));
            return Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"models":[{{models}}]}""", System.Text.Encoding.UTF8, "application/json"),
                }
            );
        }
    }

    private static async Task<(GetLlmStatusResponse Status, FakeOllamaServer Server)> CheckOllamaAsync(
        string[]? installedModels
    )
    {
        var server = new FakeOllamaServer(installedModels);
        var ollama = new OllamaSharp.OllamaApiClient(
            new HttpClient(server) { BaseAddress = new Uri("http://localhost:11434") },
            "qwen3.5:9b"
        );

        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetLlmConfigQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetLlmConfigResponse
                {
                    ProviderName = "ollama",
                    Endpoint = new Uri("http://localhost:11434"),
                    ModelName = "qwen3.5:9b",
                    ApiKey = null,
                }
            );
        var chatClientBuilder = Substitute.For<IChatClientBuilder>();
        chatClientBuilder.WithProvider(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.WithEndpoint(Arg.Any<Uri>()).Returns(chatClientBuilder);
        chatClientBuilder.WithModel(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.WithApiKey(Arg.Any<string>()).Returns(chatClientBuilder);
        chatClientBuilder.Build().Returns(Result.Success<IChatClient>(ollama));

        var result = await new GetLlmStatusHandler(mediator, chatClientBuilder).Handle(
            new GetLlmStatusQuery { UserId = Guid.NewGuid() },
            CancellationToken.None
        );
        return (result.Value!, server);
    }

    [Theory]
    [InlineData("qwen3.5:9b")]
    [InlineData("QWEN3.5:9B")]
    public async Task Ollama_WhenTheModelIsInstalled_IsConnectedWithoutRunningAPrompt(string installed)
    {
        var (status, server) = await CheckOllamaAsync(["llama3.1:8b", installed]);

        status.IsConnected.ShouldBeTrue();
        status.ModelName.ShouldBe("qwen3.5:9b");
        server.RequestedPaths.ShouldBe(["/api/tags"]);
    }

    [Fact]
    public async Task Ollama_WhenTheModelIsNotInstalled_IsNotConnected()
    {
        var (status, _) = await CheckOllamaAsync(["llama3.1:8b"]);

        status.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task Ollama_WhenTheServerCannotBeReached_IsNotConnected()
    {
        var (status, _) = await CheckOllamaAsync(installedModels: null);

        status.IsConnected.ShouldBeFalse();
    }
}
