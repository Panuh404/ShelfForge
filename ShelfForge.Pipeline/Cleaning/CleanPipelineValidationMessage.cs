namespace ShelfForge.Pipeline.Cleaning;

public sealed class CleanPipelineValidationMessage
{
    public required string Severity { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
    public string? Location { get; init; }
}