using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverNormalizationResult
    {
        public required string InputPath { get; init; }
        public required string OutputPath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? CoverArchivePath { get; set; }
        public uint? OriginalWidth { get; set; }
        public uint? OriginalHeight { get; set; }
        public uint? NewWidth { get; set; }
        public uint? NewHeight { get; set; }
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool IsSuccessful => Completed && !HasErrors;
    }
}
