using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssAnalysisResult
    {
        public required string FilePath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? EpubVersion { get; set; }
        public int CssResourceCount { get; set; }
        public int ParsedCssResourceCount { get; set; }
        public int UnreadableCssResourceCount { get; set; }
        public int XhtmlResourceCount { get; set; }
        public int ParsedXhtmlResourceCount { get; set; }
        public int StylesheetLinkCount { get; set; }
        public int ClassAttributeCount { get; set; }
        public int ClassReferenceCount { get; set; }
        public int UniqueClassReferenceCount { get; set; }
        public int UniqueCssClassSelectorCount { get; set; }
        public int CalibreClassReferenceCount { get; set; }
        public int MissingCssClassCount { get; set; }
        public int UnusedCssClassCount { get; set; }

        public List<EpubCssResourceInfo> CssResources { get; } = [];
        public List<EpubCssClassUsage> Classes { get; } = [];
        public List<DiagnosticMessage> Diagnostics { get; } = [];

        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool HasWarnings => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Warning);
    }
}
