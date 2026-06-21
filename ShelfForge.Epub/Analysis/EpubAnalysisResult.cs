using ShelfForge.Core.Diagnostics;

namespace ShelfForge.Epub.Analysis
{
    public sealed class EpubAnalysisResult
    {
        public required string FilePath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? ContainerPath { get; set; }
        public string? OpfPath { get; set; }
        public string? EpubVersion { get; set; }
        public string? Title { get; set; }
        public string? Author { get; set; }
        public string? Language { get; set; }
        public string? Publisher { get; set; }
        public EpubCoverInfo? Cover { get; set; }
        
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool HasWarnings => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Warning);
        public bool IsHealthy => Completed && !HasErrors;
    }
}
