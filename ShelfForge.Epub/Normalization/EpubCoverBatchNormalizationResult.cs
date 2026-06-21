using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverBatchNormalizationResult
    {
        public required string InputDirectory { get; init; }
        public required string OutputDirectory { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public List<EpubCoverBatchItemResult> Items { get; } = [];
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public int TotalCount => Items.Count;

        public int NormalizedCount => Items.Count(x => x.Status == EpubCoverBatchItemStatus.Normalized);
        public int SkippedCount => Items.Count(x => x.Status == EpubCoverBatchItemStatus.Skipped);
        public int FailedCount => Items.Count(x => x.Status == EpubCoverBatchItemStatus.Failed);
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error) || Items.Any(x => x.HasErrors);
        public bool IsSuccessful => Completed && !HasErrors;
    }
}
