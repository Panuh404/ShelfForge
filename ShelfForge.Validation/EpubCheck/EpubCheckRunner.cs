using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace ShelfForge.Validation.EpubCheck
{
    public sealed class EpubCheckRunner
    {
        public async Task<EpubCheckResult> ValidateAsync(string epubPath, EpubCheckOptions? options = null, CancellationToken ct = default)
        {
            options ??= new EpubCheckOptions();
            var result = new EpubCheckResult
            {
                FilePath = epubPath,
                ToolPath = options.EpubCheckPath,
                FailOnWarnings = options.FailOnWarnings
            };
            var jsonReportPath = Path.Combine(Path.GetTempPath(), "ShelfForge", "epubcheck", $"{Guid.NewGuid():N}.json"); 
            
            try
            {
                ValidateInput(epubPath, options, result);
                if (result.HasErrors) return result;

                Directory.CreateDirectory(Path.GetDirectoryName(jsonReportPath)!);
                using var process = CreateProcess(epubPath, jsonReportPath, options);
                process.Start();

                var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
                var stderrTask = process.StandardError.ReadToEndAsync(ct);
                await process.WaitForExitAsync(ct);

                result.ExitCode = process.ExitCode;
                result.StandardOutput = await stdoutTask;
                result.StandardError = await stderrTask;

                EpubCheckJsonParser.ApplyJsonReport(result, jsonReportPath);

                result.Completed = true;
                if (result.ExitCode != 0 && result.Messages.Count == 0)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "EPUBCHECK_FAILED",
                        BuildFailureMessage(result),
                        epubPath));

                    result.ErrorMessage = "EPUBCheck failed.";
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "EPUBCHECK_CANCELLED",
                    "EPUBCheck validation was cancelled.",
                    epubPath));

                result.ErrorMessage = "Validation cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUBCHECK_RUNNER_FAILED",
                    ex.Message,
                    epubPath));

                result.ErrorMessage = ex.Message;
                return result;
            }
            finally
            {
                TryDeleteFile(jsonReportPath);
            }
        }

        private static void ValidateInput(string epubPath, EpubCheckOptions options, EpubCheckResult result)
        {
            if (string.IsNullOrWhiteSpace(epubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUB_PATH_EMPTY",
                    "The EPUB path is empty."));

                result.ErrorMessage = "EPUB path is empty.";
                return;
            }

            if (!File.Exists(epubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUB_FILE_NOT_FOUND",
                    "The EPUB file does not exist.",
                    epubPath));

                result.ErrorMessage = "EPUB file not found.";
                return;
            }

            if (string.IsNullOrWhiteSpace(options.EpubCheckPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUBCHECK_PATH_EMPTY",
                    "EPUBCheck path/command is empty."));

                result.ErrorMessage = "EPUBCheck path is empty.";
                return;
            }

            if (IsJarPath(options.EpubCheckPath) && !File.Exists(options.EpubCheckPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUBCHECK_JAR_NOT_FOUND",
                    "The EPUBCheck jar file could not be found. Rebuild ShelfForge or provide an explicit --epubcheck override.",
                    options.EpubCheckPath));

                result.ErrorMessage = "EPUBCheck jar not found.";
                return;
            }

            if (LooksLikeFilePath(options.EpubCheckPath)
                && !IsJarPath(options.EpubCheckPath)
                && !File.Exists(options.EpubCheckPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUBCHECK_COMMAND_NOT_FOUND",
                    "The EPUBCheck executable path does not exist. If EPUBCheck is in PATH, pass only the command name.",
                    options.EpubCheckPath));

                result.ErrorMessage = "EPUBCheck command not found.";
            }
        }

        private static Process CreateProcess(string epubPath, string jsonReportPath, EpubCheckOptions options)
        {
            var isJar = options.EpubCheckPath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);

            var startInfo = new ProcessStartInfo
            {
                FileName = isJar ? options.JavaPath : options.EpubCheckPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            if (isJar)
            {
                startInfo.ArgumentList.Add("-jar");
                startInfo.ArgumentList.Add(options.EpubCheckPath);
            }

            startInfo.ArgumentList.Add(epubPath);
            startInfo.ArgumentList.Add("--json");
            startInfo.ArgumentList.Add(jsonReportPath);

            if (options.FailOnWarnings) startInfo.ArgumentList.Add("--failonwarnings");

            return new Process
            {
                StartInfo = startInfo,
                EnableRaisingEvents = true
            };
        }

        private static string BuildFailureMessage(EpubCheckResult result)
        {
            var error = string.IsNullOrWhiteSpace(result.StandardError)
                ? result.StandardOutput
                : result.StandardError;

            if (string.IsNullOrWhiteSpace(error))
                return $"EPUBCheck exited with code {result.ExitCode}.";

            return $"EPUBCheck exited with code {result.ExitCode}. {error.Trim()}";
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Temporary report cleanup failure should not fail validation.
            }
        }

        private static bool IsJarPath(string path)
        {
            return path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LooksLikeFilePath(string path)
        {
            return path.Contains(Path.DirectorySeparatorChar) || path.Contains(Path.AltDirectorySeparatorChar) || Path.IsPathRooted(path);
        }
    }
}
