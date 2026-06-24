using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubNavigationNormalizationResult
    {
        public required string InputPath { get; init; }
        public required string OutputPath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? EpubVersion { get; set; }
        public string? NcxPath { get; set; }
        public int NavPointCount { get; set; }
        public int LabelsNormalizedCount { get; set; }
        public int PlayOrderUpdatedCount { get; set; }
        public int MissingIdFixedCount { get; set; }
        public int DuplicateIdFixedCount { get; set; }
        public int ContentSrcNormalizedCount { get; set; }
        public int MissingTargetCount { get; set; }
        public int MissingTargetsRemovedCount { get; set; }
        public int DuplicateTargetCount { get; set; }
        public int DuplicateTargetsRemovedCount { get; set; }
        public int FragmentReferencesFixedCount { get; set; }
        public bool NcxUpdated { get; set; }

        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool IsSuccessful => Completed && !HasErrors;
    }
}
