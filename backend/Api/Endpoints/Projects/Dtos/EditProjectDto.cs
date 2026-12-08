namespace Api.Endpoints.Projects.Dtos;

public class EditProjectDto
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool? OutputSafetyReviewEnabled { get; init; }
}
