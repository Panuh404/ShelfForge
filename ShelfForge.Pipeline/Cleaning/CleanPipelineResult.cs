namespace ShelfForge.Pipeline.Cleaning;

public sealed class CleanPipelineResult
{
    public required string InputPath { get; init; }
    public required string OutputPath { get; init; }

    public bool Completed { get; set; }
    public bool Successful { get; set; }
    public bool OutputWritten { get; set; }

    public bool ValidationCompleted { get; set; }
    public bool ValidationValid { get; set; }
    public int ValidationErrorCount { get; set; }
    public int ValidationWarningCount { get; set; }

    public string? ErrorMessage { get; set; }

    public List<CleanPipelineStepResult> Steps { get; } = [];
    public List<CleanPipelineValidationMessage> ValidationMessages { get; } = [];
}