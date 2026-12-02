using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.AI;
using OllamaSharp.Models.Exceptions;
using Shared.Llm;
using Shouldly;

namespace Shared.Tests.Llm;

public class OllamaGuardedChatClientTests
{
    /// <summary>A chat client whose answer is decided by the test, and that records how many calls overlap.</summary>
    private sealed class FakeChatClient(Func<CancellationToken, Task<ChatResponse>> respond) : IChatClient
    {
        private int _running;

        public int MaxRunning { get; private set; }

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default
        )
        {
            var running = Interlocked.Increment(ref _running);
            lock (this)
            {
                MaxRunning = Math.Max(MaxRunning, running);
            }

            try
            {
                return await respond(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType == typeof(ChatClientMetadata)
                ? new ChatClientMetadata("ollama", new Uri("http://localhost:11434"), "qwen3.5:9b")
                : null;

        public void Dispose() { }
    }

    private static readonly ChatResponse Answer = new(new ChatMessage(ChatRole.Assistant, "ok"));

    private static OllamaGuardedChatClient Guard(
        FakeChatClient inner,
        TimeSpan? timeout = null,
        int maxConcurrentRequests = 1
    )
    {
        var settings = new OllamaSettings
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
            MaxConcurrentRequests = maxConcurrentRequests,
        };
        return new OllamaGuardedChatClient(inner, settings, new OllamaRequestLimiter(settings));
    }

    private static Task<ChatResponse> AskAsync(IChatClient client, CancellationToken cancellationToken = default) =>
        client.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")], cancellationToken: cancellationToken);

    [Fact]
    public async Task RunsOneRequestAtATimeByDefault()
    {
        var inner = new FakeChatClient(async ct =>
        {
            await Task.Delay(50, ct);
            return Answer;
        });
        var client = Guard(inner);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AskAsync(client)));

        inner.MaxRunning.ShouldBe(1);
    }

    [Fact]
    public async Task AllowsTheConfiguredNumberOfParallelRequests()
    {
        var inner = new FakeChatClient(async ct =>
        {
            await Task.Delay(100, ct);
            return Answer;
        });
        var client = Guard(inner, maxConcurrentRequests: 2);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AskAsync(client)));

        inner.MaxRunning.ShouldBe(2);
    }

    [Fact]
    public async Task WhenTheModelTakesTooLong_FailsWithLlmTimeout()
    {
        var client = Guard(
            new FakeChatClient(async ct =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return Answer;
            }),
            timeout: TimeSpan.FromMilliseconds(100)
        );

        var ex = await Should.ThrowAsync<LlmException>(() => AskAsync(client));

        ex.ErrorCode.ShouldBe(ErrorCode.LlmTimeout);
    }

    [Fact]
    public async Task TimeSpentWaitingInTheQueueDoesNotCountTowardsTheTimeout()
    {
        // Each answer takes 0.6 s with a 1 s timeout: the second request waits 0.6 s first and must still succeed.
        var client = Guard(
            new FakeChatClient(async ct =>
            {
                await Task.Delay(600, ct);
                return Answer;
            }),
            timeout: TimeSpan.FromSeconds(1)
        );

        var answers = await Task.WhenAll(AskAsync(client), AskAsync(client));

        answers.ShouldAllBe(a => a.Text == "ok");
    }

    [Fact]
    public async Task WhenTheCallerCancels_DoesNotReportATimeout()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var client = Guard(
            new FakeChatClient(async ct =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return Answer;
            })
        );

        await Should.ThrowAsync<OperationCanceledException>(() => AskAsync(client, cancellation.Token));
    }

    public static TheoryData<Exception, ErrorCode> Failures =>
        new()
        {
            { new HttpRequestException("Connection refused", new SocketException(10061)), ErrorCode.LlmUnavailable },
            { new HttpRequestException("No such host"), ErrorCode.LlmUnavailable },
            { new HttpRequestException("Not found", null, HttpStatusCode.NotFound), ErrorCode.LlmModelNotFound },
            { new ResponseError("model 'qwen3.5:9b' not found"), ErrorCode.LlmModelNotFound },
            { new OllamaException("model \"qwen3.5:9b\" not found, try pulling it first"), ErrorCode.LlmModelNotFound },
            { new HttpRequestException("Server error", null, HttpStatusCode.InternalServerError), ErrorCode.LlmError },
            { new OllamaException("model requires more system memory"), ErrorCode.LlmError },
            { new InvalidOperationException("unexpected"), ErrorCode.LlmError },
        };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task NamesTheCauseOfAFailure(Exception failure, ErrorCode expected)
    {
        var client = Guard(new FakeChatClient(_ => Task.FromException<ChatResponse>(failure)));

        var ex = await Should.ThrowAsync<LlmException>(() => AskAsync(client));

        ex.ErrorCode.ShouldBe(expected);
        ex.InnerException.ShouldBe(failure);
        LlmErrors.ToErrorCode(ex).ShouldBe(expected);
    }

    [Fact]
    public async Task AFailedRequestFreesItsSlot()
    {
        var calls = 0;
        var client = Guard(
            new FakeChatClient(_ =>
                Interlocked.Increment(ref calls) == 1
                    ? Task.FromException<ChatResponse>(new HttpRequestException("Connection refused"))
                    : Task.FromResult(Answer)
            )
        );

        await Should.ThrowAsync<LlmException>(() => AskAsync(client));
        (await AskAsync(client)).Text.ShouldBe("ok");
    }

    [Fact]
    public void ErrorsFromOtherSourcesAreReportedAsGenericLlmErrors()
    {
        LlmErrors.ToErrorCode(new InvalidOperationException()).ShouldBe(ErrorCode.LlmError);
    }
}
