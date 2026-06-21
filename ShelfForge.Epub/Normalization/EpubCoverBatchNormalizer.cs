using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverBatchNormalizer
    {
        public async Task<EpubCoverBatchNormalizationResult> NormalizeDirectoryAsync(string inputDirectory, string outputDirectory,
            EpubCoverBatchNormalizationOptions? options = null, IProgress<EpubCoverBatchProgress>? progress = null, CancellationToken ct = default)
        {
            options ??= new EpubCoverBatchNormalizationOptions();
            var result = new EpubCoverBatchNormalizationResult
            {
                InputDirectory = inputDirectory,
                OutputDirectory = outputDirectory
            };

            try
            {
                ValidateInput(inputDirectory, outputDirectory, result);
                if (result.HasErrors) return result;

                Directory.CreateDirectory(outputDirectory);

                var searchOption = options.Recursive
                    ? SearchOption.AllDirectories
                    : SearchOption.TopDirectoryOnly;

                var files = Directory
                    .EnumerateFiles(inputDirectory, "*.epub", searchOption)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (files.Count == 0)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "NO_EPUB_FILES_FOUND",
                        "No EPUB files were found in the input directory.",
                        inputDirectory));

                    result.Completed = true;
                    return result;
                }

                var normalizer = new EpubCoverNormalizer();

                for (var index = 0; index < files.Count; index++)
                {
                    ct.ThrowIfCancellationRequested();

                    var inputPath = files[index];
                    var outputPath = BuildOutputPath(inputDirectory, outputDirectory, inputPath, options);
                    progress?.Report(new EpubCoverBatchProgress
                    {
                        CurrentIndex = index + 1,
                        TotalCount = files.Count,
                        CurrentInputPath = inputPath,
                        CurrentOutputPath = outputPath
                    });

                    if (File.Exists(outputPath) && !options.Overwrite)
                    {
                        var skipped = new EpubCoverBatchItemResult
                        {
                            InputPath = inputPath,
                            OutputPath = outputPath,
                            Status = EpubCoverBatchItemStatus.Skipped,
                            ErrorMessage = "Output file already exists."
                        };

                        skipped.Diagnostics.Add(DiagnosticMessage.Warning(
                            "OUTPUT_FILE_EXISTS",
                            "Output file already exists. Use --overwrite to replace it.",
                            outputPath));

                        result.Items.Add(skipped);
                        continue;
                    }

                    var itemResult = await normalizer.NormalizeAsync(inputPath, outputPath, options.CoverOptions, ct);
                    result.Items.Add(EpubCoverBatchItemResult.FromNormalizationResult(itemResult));
                }

                result.Completed = true;
                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "BATCH_COVER_NORMALIZATION_CANCELLED",
                    "Batch cover normalization was cancelled.",
                    inputDirectory));

                result.ErrorMessage = "Batch cover normalization cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "BATCH_COVER_NORMALIZATION_FAILED",
                    ex.Message,
                    inputDirectory));

                result.ErrorMessage = ex.Message;
                return result;
            }
        }

        private static void ValidateInput(string inputDirectory, string outputDirectory, EpubCoverBatchNormalizationResult result)
        {
            if (string.IsNullOrWhiteSpace(inputDirectory))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_DIRECTORY_EMPTY",
                    "Input directory is empty."));

                result.ErrorMessage = "Input directory is empty.";
                return;
            }

            if (string.IsNullOrWhiteSpace(outputDirectory))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OUTPUT_DIRECTORY_EMPTY",
                    "Output directory is empty."));

                result.ErrorMessage = "Output directory is empty.";
                return;
            }

            if (!Directory.Exists(inputDirectory))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_DIRECTORY_NOT_FOUND",
                    "Input directory does not exist.",
                    inputDirectory));

                result.ErrorMessage = "Input directory not found.";
                return;
            }

            var fullInput = Path.GetFullPath(inputDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var fullOutput = Path.GetFullPath(outputDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(fullInput, fullOutput, StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_OUTPUT_DIRECTORY_SAME",
                    "Input and output directories must be different. ShelfForge does not batch-normalize in place.",
                    inputDirectory));

                result.ErrorMessage = "Input and output directories are the same.";
            }
        }

        private static string BuildOutputPath(string inputDirectory, string outputDirectory, string inputPath, EpubCoverBatchNormalizationOptions options)
        {
            if (!options.PreserveDirectoryStructure)
                return Path.Combine(outputDirectory, Path.GetFileName(inputPath));

            var relativePath = Path.GetRelativePath(inputDirectory, inputPath);
            return Path.Combine(outputDirectory, relativePath);
        }
    }
}
