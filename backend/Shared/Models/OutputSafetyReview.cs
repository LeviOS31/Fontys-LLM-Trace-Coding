namespace Shared.Models;

public sealed record OutputSafetyReview
{
    public required string Status { get; init; }
    public required bool Flagged { get; init; }
    public required IReadOnlyList<string> Concerns { get; init; }
    public string? Message { get; init; }

    public static OutputSafetyReview Unavailable { get; } = new()
    {
        Status = "unavailable",
        Flagged = false,
        Concerns = [],
        Message = "Automated safety review could not be completed. Review this output manually.",
    };
}
