using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShelfForge.Epub.Normalization
{
    public static class EpubCoverBatchReportWriter
    {
        public static async Task WriteJsonAsync(EpubCoverBatchNormalizationResult result, string reportPath, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(reportPath)) throw new ArgumentException("Report path cannot be empty.", nameof(reportPath));

            var reportDirectory = Path.GetDirectoryName(reportPath);
            if (!string.IsNullOrWhiteSpace(reportDirectory)) Directory.CreateDirectory(reportDirectory);
            var document = EpubCoverBatchReportDocument.FromResult(result);
            
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };

            options.Converters.Add(new JsonStringEnumConverter());
            await using var stream = File.Create(reportPath);
            await JsonSerializer.SerializeAsync(stream, document, options, ct);
        }

        private sealed class EpubCoverBatchReportDocument
        {
            public string Tool { get; init; } = "ShelfForge";
            public string Operation { get; init; } = "normalize-cover-batch";
            public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
            public required string InputDirectory { get; init; }
            public required string OutputDirectory { get; init; }
            public bool Completed { get; init; }
            public bool Successful { get; init; }
            public string? ErrorMessage { get; init; }
            public int TotalCount { get; init; }
            public int NormalizedCount { get; init; }
            public int SkippedCount { get; init; }
            public int FailedCount { get; init; }
            public List<ReportDiagnostic> Diagnostics { get; init; } = [];
            public List<EpubCoverBatchReportItem> Items { get; init; } = [];
            
            public static EpubCoverBatchReportDocument FromResult(EpubCoverBatchNormalizationResult result)
            {
                return new EpubCoverBatchReportDocument
                {
                    InputDirectory = result.InputDirectory,
                    OutputDirectory = result.OutputDirectory,
                    Completed = result.Completed,
                    Successful = result.IsSuccessful,
                    ErrorMessage = result.ErrorMessage,
                    TotalCount = result.TotalCount,
                    NormalizedCount = result.NormalizedCount,
                    SkippedCount = result.SkippedCount,
                    FailedCount = result.FailedCount,
                    Diagnostics = result.Diagnostics
                        .Select(ReportDiagnostic.FromDiagnostic)
                        .ToList(),
                    Items = result.Items
                        .Select(EpubCoverBatchReportItem.FromResult)
                        .ToList()
                };
            }
        }

        private sealed class EpubCoverBatchReportItem
        {
            public required string InputPath { get; init; }
            public required string OutputPath { get; init; }
            public EpubCoverBatchItemStatus Status { get; init; }
            public string? ErrorMessage { get; init; }
            public string? OpfPath { get; init; }
            public string? CoverArchivePath { get; init; }
            public uint? OriginalWidth { get; init; }
            public uint? OriginalHeight { get; init; }
            public uint? NewWidth { get; init; }
            public uint? NewHeight { get; init; }
            public List<ReportDiagnostic> Diagnostics { get; init; } = [];

            public static EpubCoverBatchReportItem FromResult(EpubCoverBatchItemResult result)
            {
                return new EpubCoverBatchReportItem
                {
                    InputPath = result.InputPath,
                    OutputPath = result.OutputPath,
                    Status = result.Status,
                    ErrorMessage = result.ErrorMessage,
                    OpfPath = result.OpfPath,
                    CoverArchivePath = result.CoverArchivePath,
                    OriginalWidth = result.OriginalWidth,
                    OriginalHeight = result.OriginalHeight,
                    NewWidth = result.NewWidth,
                    NewHeight = result.NewHeight,
                    Diagnostics = result.Diagnostics
                        .Select(ReportDiagnostic.FromDiagnostic)
                        .ToList()
                };
            }
        }

        private sealed class ReportDiagnostic
        {
            public DiagnosticSeverity Severity { get; init; }
            public required string Code { get; init; }
            public required string Message { get; init; }
            public string? Location { get; init; }

            public static ReportDiagnostic FromDiagnostic(DiagnosticMessage diagnostic)
            {
                return new ReportDiagnostic
                {
                    Severity = diagnostic.Severity,
                    Code = diagnostic.Code,
                    Message = diagnostic.Message,
                    Location = diagnostic.Location
                };
            }
        }
    }
}
