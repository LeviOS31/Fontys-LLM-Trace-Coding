namespace Api.Endpoints.Judge.Dtos;

public record ReviewUploadedTraceDto
{
    public required bool IsAcceptable { get; init; }
    public required string Notes { get; init; }
}
