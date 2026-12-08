namespace Api.Endpoints.AxialCode.Dtos;

public sealed record AxialCodeExampleDto(string Trace, string Reasoning);

public sealed record AxialCodeExamplesDto(AxialCodeExampleDto? Positive, AxialCodeExampleDto? Negative);