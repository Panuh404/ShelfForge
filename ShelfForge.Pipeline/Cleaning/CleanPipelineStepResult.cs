namespace ShelfForge.Pipeline.Cleaning;

public sealed class CleanPipelineStepResult
{
    public required string Name { get; init; }
    public required string InputPath { get; init; }
    public required string OutputPath { get; init; }

    public bool Completed { get; init; }
    public bool Successful { get; init; }

    public string? Details { get; init; }
    public string? ErrorMessage { get; init; }

    public static CleanPipelineStepResult Failed(string name, string inputPath, string outputPath, string errorMessage)
    {
        return new CleanPipelineStepResult
        {
            Name = name,
            InputPath = inputPath,
            OutputPath = outputPath,
            Completed = false,
            Successful = false,
            ErrorMessage = errorMessage
        };
    }
}