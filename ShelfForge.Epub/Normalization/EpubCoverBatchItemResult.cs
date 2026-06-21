using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverBatchItemResult
    {
        public required string InputPath { get; init; }
        public required string OutputPath { get; init; }
        public EpubCoverBatchItemStatus Status { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? CoverArchivePath { get; set; }
        public uint? OriginalWidth { get; set; }
        public uint? OriginalHeight { get; set; }
        public uint? NewWidth { get; set; }
        public uint? NewHeight { get; set; }
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Status == EpubCoverBatchItemStatus.Failed || Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool HasWarnings => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Warning); 

        public static EpubCoverBatchItemResult FromNormalizationResult(EpubCoverNormalizationResult result)
        {
            var item = new EpubCoverBatchItemResult
            {
                InputPath = result.InputPath,
                OutputPath = result.OutputPath,
                Status = result.IsSuccessful
                    ? EpubCoverBatchItemStatus.Normalized
                    : EpubCoverBatchItemStatus.Failed,
                ErrorMessage = result.ErrorMessage,
                OpfPath = result.OpfPath,
                CoverArchivePath = result.CoverArchivePath,
                OriginalWidth = result.OriginalWidth,
                OriginalHeight = result.OriginalHeight,
                NewWidth = result.NewWidth,
                NewHeight = result.NewHeight
            };

            item.Diagnostics.AddRange(result.Diagnostics);

            return item;
        }
    }
}
