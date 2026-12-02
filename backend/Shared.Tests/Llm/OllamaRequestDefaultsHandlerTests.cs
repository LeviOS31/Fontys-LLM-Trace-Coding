using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Shared.Llm;
using Shouldly;

namespace Shared.Tests.Llm;

public class OllamaRequestDefaultsHandlerTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private static async Task<string?> SendAsync(
        OllamaSettings settings,
        string path,
        string body,
        HttpMethod? method = null
    )
    {
        var capture = new CapturingHandler();
        using var invoker = new HttpMessageInvoker(
            new OllamaRequestDefaultsHandler(settings) { InnerHandler = capture }
        );
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, $"http://localhost:11434{path}")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        await invoker.SendAsync(request, CancellationToken.None);
        return capture.Body;
    }

    private static readonly OllamaSettings Defaults = new() { ContextLength = 16384, Think = false };

    [Theory]
    [InlineData("/api/chat")]
    [InlineData("/api/generate")]
    public async Task AddsThinkAndContextLengthToInferenceRequests(string path)
    {
        var body = await SendAsync(Defaults, path, """{"model":"qwen3.5:9b","stream":false}""");

        var json = JsonNode.Parse(body!)!;
        json["think"]!.GetValue<bool>().ShouldBeFalse();
        json["options"]!["num_ctx"]!.GetValue<int>().ShouldBe(16384);
        json["model"]!.GetValue<string>().ShouldBe("qwen3.5:9b");
    }

    [Fact]
    public async Task KeepsValuesTheCallerAlreadySet()
    {
        var body = await SendAsync(
            Defaults,
            "/api/chat",
            """{"model":"m","think":true,"options":{"num_ctx":4096,"temperature":0.1}}"""
        );

        var json = JsonNode.Parse(body!)!;
        json["think"]!.GetValue<bool>().ShouldBeTrue();
        json["options"]!["num_ctx"]!.GetValue<int>().ShouldBe(4096);
        json["options"]!["temperature"]!.GetValue<double>().ShouldBe(0.1);
    }

    [Fact]
    public async Task FillsOptionsThatWereSentAsNull()
    {
        var body = await SendAsync(Defaults, "/api/chat", """{"model":"m","think":null,"options":null}""");

        var json = JsonNode.Parse(body!)!;
        json["think"]!.GetValue<bool>().ShouldBeFalse();
        json["options"]!["num_ctx"]!.GetValue<int>().ShouldBe(16384);
    }

    [Fact]
    public async Task LeavesOtherEndpointsUntouched()
    {
        const string original = """{"model":"m"}""";

        (await SendAsync(Defaults, "/api/show", original)).ShouldBe(original);
        (await SendAsync(Defaults, "/api/chat", original, HttpMethod.Put)).ShouldBe(original);
    }

    [Fact]
    public async Task WithoutConfiguredDefaults_SendsTheBodyAsIs()
    {
        const string original = """{"model":"m"}""";

        (await SendAsync(new OllamaSettings(), "/api/chat", original)).ShouldBe(original);
    }
}
