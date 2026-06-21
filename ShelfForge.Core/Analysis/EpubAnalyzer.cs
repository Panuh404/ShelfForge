using System.IO.Compression;
using System.Xml.Linq;
using ImageMagick;
using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;

namespace ShelfForge.Core.Analysis
{
    public sealed class EpubAnalyzer
    {
        private const string RequiredMimeType = "application/epub+zip";
        private const string ContainerArchivePath = "META-INF/container.xml";

        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly XNamespace OpfNamespace = "http://www.idpf.org/2007/opf";
        private static readonly XNamespace DcNamespace = "http://purl.org/dc/elements/1.1/";

        public async Task<EpubAnalysisResult> AnalyzeAsync(string epubPath, CancellationToken ct = default)
        {
            var result = new EpubAnalysisResult
            {
                FilePath = epubPath
            };

            try
            {
                if (string.IsNullOrWhiteSpace(epubPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "EPUB_PATH_EMPTY",
                        "The EPUB path is empty."));

                    result.ErrorMessage = "The EPUB path is empty.";
                    return result;
                }

                if (!File.Exists(epubPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "EPUB_FILE_NOT_FOUND",
                        "The EPUB file does not exist.",
                        epubPath));

                    result.ErrorMessage = "File not found.";
                    return result;
                }

                await using var fileStream = File.OpenRead(epubPath);
                using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read, leaveOpen: false);

                AnalyzeMimeType(archive, result);

                var opfPath = await ReadOpfPathAsync(archive, result, cancellationToken);

                if (string.IsNullOrWhiteSpace(opfPath))
                {
                    result.ErrorMessage = "Could not locate the OPF package document.";
                    return result;
                }

                result.OpfPath = opfPath;

                var opfEntry = archive.GetEntry(opfPath);

                if (opfEntry is null)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "OPF_FILE_NOT_FOUND",
                        $"The OPF package document '{opfPath}' was declared but does not exist in the EPUB archive.",
                        opfPath));

                    result.ErrorMessage = "OPF file not found.";
                    return result;
                }

                var opfDocument = await ReadXmlEntryAsync(opfEntry, cancellationToken);

                AnalyzePackage(opfDocument, result);
                AnalyzeMetadata(opfDocument, result);
                AnalyzeCover(archive, opfPath, opfDocument, result);

                result.Completed = true;
                return result;
            }
            catch (InvalidDataException ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INVALID_ZIP_ARCHIVE",
                    $"The file is not a valid ZIP/EPUB archive. {ex.Message}",
                    epubPath));

                result.ErrorMessage = ex.Message;
                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "ANALYSIS_CANCELLED",
                    "The EPUB analysis was cancelled.",
                    epubPath));

                result.ErrorMessage = "Analysis cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "EPUB_ANALYSIS_FAILED",
                    ex.Message,
                    epubPath));

                result.ErrorMessage = ex.Message;
                return result;
            }
        }

    }
}
