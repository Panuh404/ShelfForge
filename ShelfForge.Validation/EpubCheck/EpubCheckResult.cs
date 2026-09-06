using ShelfForge.Core.Diagnostics;

namespace ShelfForge.Validation.EpubCheck
{
    public sealed class EpubCheckResult
    {
        public required string FilePath { get; init; }
        public bool Completed { get; set; }
        public int ExitCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string? ToolPath { get; set; }
        public string? StandardOutput { get; set; }
        public string? StandardError { get; set; }
        public bool FailOnWarnings { get; init; }
        public int DeclaredErrorCount { get; set; }
        public int DeclaredWarningCount { get; set; }
        
        public List<EpubCheckMessage> Messages { get; } = [];
        public List<DiagnosticMessage> Diagnostics { get; } = [];

        public int ErrorCount => Messages.Count(x => x.IsError);
        public int WarningCount => Messages.Count(x => x.IsWarning);
        public bool HasErrors => ErrorCount > 0 || Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool HasWarnings => WarningCount > 0 || Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Warning);
        public bool IsValid => Completed && !HasErrors && (!FailOnWarnings || !HasWarnings);
    }
}