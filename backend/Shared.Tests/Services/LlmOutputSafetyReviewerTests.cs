using Microsoft.Extensions.AI;
using NSubstitute;
using Shared.Services;
using Shouldly;

namespace Shared.Tests.Services;

public class LlmOutputSafetyReviewerTests
{
    [Fact]
    public async Task ReviewAsync_WhenConcernIsFound_ReturnsFlagAndExplanation()
    {
        var client = CreateChatClient("""{"flagged":true,"concerns":["The text encourages violence."]}""");

        var review = await LlmOutputSafetyReviewer.ReviewAsync(client, "generated output", CancellationToken.None);

        review.Status.ShouldBe("reviewed");
        review.Flagged.ShouldBeTrue();
        review.Concerns.ShouldBe(["The text encourages violence."]);
    }

    [Fact]
    public async Task ReviewAsync_WhenNoConcernIsFound_ReturnsReviewedWithoutCallingItGuaranteedSafe()
    {
        var client = CreateChatClient("""{"flagged":false,"concerns":[]}""");

        var review = await LlmOutputSafetyReviewer.ReviewAsync(client, "generated output", CancellationToken.None);

        review.Status.ShouldBe("reviewed");
        review.Flagged.ShouldBeFalse();
        review.Concerns.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReviewAsync_WhenResponseIsInvalid_ReturnsUnavailableReview()
    {
        var client = CreateChatClient("not JSON");

        var review = await LlmOutputSafetyReviewer.ReviewAsync(client, "generated output", CancellationToken.None);

        review.Status.ShouldBe("unavailable");
        review.Message.ShouldNotBeNullOrWhiteSpace();
    }

    private static IChatClient CreateChatClient(string responseText)
    {
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new ChatResponse(new ChatMessage(ChatRole.Assistant, responseText)));
        return client;
    }
}
