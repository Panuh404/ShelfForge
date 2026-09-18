using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubNavigationAnalysisResult
    {
        public required string FilePath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? EpubVersion { get; set; }
        public string? NavDocumentPath { get; set; }
        public string? NcxPath { get; set; }
        public bool NavDocumentAnalyzed { get; set; }
        public bool NcxAnalyzed { get; set; }
        
        public int ManifestItemCount { get; set; }
        public int SpineItemCount { get; set; }
        public int SpineContentDocumentCount { get; set; }
        public int NavDocumentEntryCount { get; set; }
        public int NcxEntryCount { get; set; }
        public int TotalNavigationEntryCount => NavDocumentEntryCount + NcxEntryCount;
        public int MissingTargetCount { get; set; }
        public int DuplicateTargetCount { get; set; }
        public int SpineItemsMissingFromNavigationCount { get; set; }
        public int NavigationEntriesOutsideSpineCount { get; set; }
        public int SpineItemsCoveredByNavigationCount { get; set; }
        public bool DualNavigationCompared { get; set; }
        public int SharedNavigationTargetCount { get; set; }
        public int NavOnlyNavigationTargetCount { get; set; }
        public int NcxOnlyNavigationTargetCount { get; set; }
        public int SharedNavigationLabelMismatchCount { get; set; }

        public bool CanCompareDualNavigation => HasNavDocument && HasNcx && NavDocumentAnalyzed && NcxAnalyzed;
        public int DualNavigationDifferenceCount => NavOnlyNavigationTargetCount + NcxOnlyNavigationTargetCount + SharedNavigationLabelMismatchCount;
        public bool NavigationSourcesDiffer => DualNavigationCompared && DualNavigationDifferenceCount > 0;
        public double DirectSpineNavigationCoveragePercent => SpineContentDocumentCount <= 0 ? 0 : SpineItemsCoveredByNavigationCount * 100.0 / SpineContentDocumentCount;
        public bool HasNavDocument => !string.IsNullOrWhiteSpace(NavDocumentPath);
        public bool HasNcx => !string.IsNullOrWhiteSpace(NcxPath);
        public bool HasAnyNavigation => HasNavDocument || HasNcx;
        
        public List<EpubSpineItemInfo> SpineItems { get; } = [];
        public List<EpubNavigationEntry> Entries { get; } = [];
        public List<EpubSpineItemInfo> SpineItemsMissingFromNavigation { get; } = [];
        public List<EpubNavigationEntry> NavigationEntriesOutsideSpine { get; } = [];
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool HasWarnings => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Warning);
    }
}
