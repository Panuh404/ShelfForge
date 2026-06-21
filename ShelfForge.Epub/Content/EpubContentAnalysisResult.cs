using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Content
{
    public sealed class EpubContentAnalysisResult
    {
        public required string FilePath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? EpubVersion { get; set; }
        public bool IsFixedLayout { get; set; }
        public int ManifestItemCount { get; set; }
        public int SpineItemCount { get; set; }
        public int SpineContentDocumentCount { get; set; }
        public int XhtmlResourceCount { get; set; }
        public int CssResourceCount { get; set; }
        public int ImageResourceCount { get; set; }
        public int FontResourceCount { get; set; }
        public int ScriptResourceCount { get; set; }
        public string? NavDocumentPath { get; set; }
        public string? NcxPath { get; set; }
        public int NcxNavPointCount { get; set; }
        public int SpineDocumentsWithTitleElementCount { get; set; }
        public int SpineDocumentsWithHeadingCandidateCount { get; set; }
        public int SpineDocumentsWithoutHeadingOrTitleCount { get; set; }
        public int DetectedHeadingCandidateCount { get; set; }
        public bool HasNavDocument => !string.IsNullOrWhiteSpace(NavDocumentPath);
        public bool HasNcx => !string.IsNullOrWhiteSpace(NcxPath);
        public bool HasAnyNavigation => HasNavDocument || HasNcx;
        public int ParsedXhtmlCount { get; set; }
        public int UnreadableXhtmlCount { get; set; }
        public int InlineStyleAttributeCount { get; set; }
        public int StylesheetLinkCount { get; set; }
        public int CalibreClassReferenceCount { get; set; }
        public int HeadingElementCount { get; set; }
        public int SpineDocumentsWithoutHeadingCount { get; set; }
        public int ImageElementCount { get; set; }
        public int TableElementCount { get; set; }
        public int SvgElementCount { get; set; }
        public int MathElementCount { get; set; }
        public int ScriptElementCount { get; set; }
        public EpubContentRiskLevel RiskLevel { get; set; } = EpubContentRiskLevel.Low;
        public EpubContentProfileRecommendation RecommendedProfile { get; set; } = EpubContentProfileRecommendation.Standard;
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool HasWarnings => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Warning);
    }
}
