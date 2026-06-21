using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssNormalizationResult
    {
        public required string InputPath { get; init; }
        public required string OutputPath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? StylesheetArchivePath { get; set; }
        public int XhtmlResourceCount { get; set; }
        public int UpdatedXhtmlCount { get; set; }
        public int AlreadyLinkedXhtmlCount { get; set; }
        public bool ManifestUpdated { get; set; }
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool IsSuccessful => Completed && !HasErrors;
    }
}
