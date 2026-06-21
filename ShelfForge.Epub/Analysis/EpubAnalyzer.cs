using System.IO.Compression;
using System.Xml.Linq;
using ImageMagick;
using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;

namespace ShelfForge.Epub.Analysis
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

                var opfPath = await ReadOpfPathAsync(archive, result, ct);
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

                var opfDocument = await ReadXmlEntryAsync(opfEntry, ct);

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
        
        private static void AnalyzeMimeType(ZipArchive archive, EpubAnalysisResult result)
        {
            var entries = archive.Entries.ToList();
            if (entries.Count == 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error("EPUB_ARCHIVE_EMPTY", "The EPUB archive is empty."));
                return;
            }

            var firstEntry = entries[0];
            if (!string.Equals(firstEntry.FullName, "mimetype", StringComparison.Ordinal))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "MIMETYPE_NOT_FIRST",
                    "The 'mimetype' entry should be the first entry in the EPUB archive.",
                    "mimetype"));
            }

            var mimetypeEntry = archive.GetEntry("mimetype");
            if (mimetypeEntry is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "MIMETYPE_MISSING",
                    "The EPUB is missing the required 'mimetype' file.",
                    "mimetype"));

                return;
            }

            using var stream = mimetypeEntry.Open();
            using var reader = new StreamReader(stream);

            var content = reader.ReadToEnd();
            if (!string.Equals(content, RequiredMimeType, StringComparison.Ordinal))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "MIMETYPE_INVALID",
                    $"The 'mimetype' file must contain exactly '{RequiredMimeType}'.",
                    "mimetype"));
            }
        }

        private static async Task<string?> ReadOpfPathAsync(ZipArchive archive, EpubAnalysisResult result, CancellationToken ct)
        {
            result.ContainerPath = ContainerArchivePath;
            var containerEntry = archive.GetEntry(ContainerArchivePath);
            if (containerEntry is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "CONTAINER_XML_MISSING",
                    "The EPUB is missing 'META-INF/container.xml'.",
                    ContainerArchivePath));

                return null;
            }

            XDocument containerDocument;
            try
            {
                containerDocument = await ReadXmlEntryAsync(containerEntry, ct);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "CONTAINER_XML_INVALID",
                    $"Could not parse 'META-INF/container.xml'. {ex.Message}",
                    ContainerArchivePath));

                return null;
            }

            var rootFile = containerDocument
                .Descendants(ContainerNamespace + "rootfile")
                .FirstOrDefault()
                ?? containerDocument
                    .Descendants()
                    .FirstOrDefault(x => x.Name.LocalName == "rootfile");

            var fullPath = rootFile?.Attribute("full-path")?.Value;

            if (string.IsNullOrWhiteSpace(fullPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OPF_PATH_MISSING",
                    "Could not find the OPF full-path inside 'META-INF/container.xml'.",
                    ContainerArchivePath));

                return null;
            }

            return EpubPathHelper.NormalizeArchivePath(fullPath);
        }

        private static async Task<XDocument> ReadXmlEntryAsync(ZipArchiveEntry entry, CancellationToken ct)
        {
            await using var entryStream = entry.Open();
            using var memoryStream = new MemoryStream();
            await entryStream.CopyToAsync(memoryStream, ct);
            memoryStream.Position = 0;
            return XDocument.Load(memoryStream);
        }

        private static void AnalyzePackage(XDocument opfDocument, EpubAnalysisResult result)
        {
            var packageElement = opfDocument.Root;
            if (packageElement is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OPF_EMPTY",
                    "The OPF package document is empty.",
                    result.OpfPath));

                return;
            }

            if (packageElement.Name.LocalName != "package")
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "OPF_ROOT_UNEXPECTED",
                    $"The OPF root element is '{packageElement.Name.LocalName}', expected 'package'.",
                    result.OpfPath));
            }

            result.EpubVersion = packageElement.Attribute("version")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(result.EpubVersion))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "EPUB_VERSION_MISSING",
                    "The OPF package document is missing the EPUB version.",
                    result.OpfPath));
            }
        }

        private static void AnalyzeMetadata(XDocument opfDocument, EpubAnalysisResult result)
        {
            result.Title = FirstDcValue(opfDocument, "title");
            result.Author = FirstDcValue(opfDocument, "creator");
            result.Language = FirstDcValue(opfDocument, "language");
            result.Publisher = FirstDcValue(opfDocument, "publisher");

            if (string.IsNullOrWhiteSpace(result.Title))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "TITLE_MISSING",
                    "The book is missing 'dc:title' metadata.",
                    result.OpfPath));
            }

            if (string.IsNullOrWhiteSpace(result.Author))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "AUTHOR_MISSING",
                    "The book is missing 'dc:creator' metadata.",
                    result.OpfPath));
            }

            if (string.IsNullOrWhiteSpace(result.Language))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "LANGUAGE_MISSING",
                    "The book is missing 'dc:language' metadata.",
                    result.OpfPath));
            }
        }

        private static string? FirstDcValue(XDocument document, string elementName)
        {
            var valueWithNamespace = document
                .Descendants(DcNamespace + elementName)
                .Select(x => x.Value.Trim())
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

            if (!string.IsNullOrWhiteSpace(valueWithNamespace))
                return valueWithNamespace;

            return document
                .Descendants()
                .Where(x => x.Name.LocalName == elementName)
                .Select(x => x.Value.Trim())
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        }

        private static void AnalyzeCover(ZipArchive archive, string opfPath, XDocument opfDocument, EpubAnalysisResult result)
        {
            var coverItem = FindCoverManifestItem(opfDocument, result);
            if (coverItem is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "COVER_NOT_FOUND",
                    "Could not find a declared cover image in the OPF manifest.",
                    opfPath));

                return;
            }

            var cover = new EpubCoverInfo
            {
                Id = coverItem.Attribute("id")?.Value?.Trim(),
                Href = coverItem.Attribute("href")?.Value?.Trim(),
                MediaType = coverItem.Attribute("media-type")?.Value?.Trim()
            };
            result.Cover = cover;
            if (string.IsNullOrWhiteSpace(cover.Href))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "COVER_HREF_MISSING",
                    "The detected cover item does not have an href.",
                    opfPath));

                return;
            }

            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);
            var coverArchivePath = EpubPathHelper.CombineArchivePath(opfDirectory, cover.Href);

            cover.ArchivePath = coverArchivePath;
            
            var coverEntry = archive.GetEntry(coverArchivePath);
            if (coverEntry is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "COVER_FILE_MISSING",
                    $"The declared cover image '{coverArchivePath}' does not exist in the EPUB archive.",
                    coverArchivePath));

                return;
            }

            cover.Exists = true;
            try
            {
                using var coverStream = coverEntry.Open();
                using var image = new MagickImage(coverStream);

                cover.Width = image.Width;
                cover.Height = image.Height;
                cover.IsReadableImage = true;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "COVER_IMAGE_INVALID",
                    $"The cover image exists but could not be read as an image. {ex.Message}",
                    coverArchivePath));
            }
        }

        private static XElement? FindCoverManifestItem(XDocument opfDocument, EpubAnalysisResult result)
        {
            var manifestItems = opfDocument
                .Descendants()
                .Where(x => x.Name == OpfNamespace + "item" || x.Name.LocalName == "item")
                .ToList();

            if (manifestItems.Count == 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "MANIFEST_EMPTY_OR_MISSING",
                    "Could not find manifest items in the OPF package document.",
                    result.OpfPath));

                return null;
            }

            var epub3Cover = manifestItems.FirstOrDefault(item =>
            {
                var properties = item.Attribute("properties")?.Value;

                if (string.IsNullOrWhiteSpace(properties))
                    return false;

                return properties
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(x => string.Equals(x, "cover-image", StringComparison.OrdinalIgnoreCase));
            });

            if (epub3Cover is not null)
                return epub3Cover;

            var epub2CoverId = opfDocument
                .Descendants()
                .Where(x => x.Name == OpfNamespace + "meta" || x.Name.LocalName == "meta")
                .FirstOrDefault(meta =>
                    string.Equals(meta.Attribute("name")?.Value, "cover", StringComparison.OrdinalIgnoreCase))
                ?.Attribute("content")
                ?.Value
                ?.Trim();

            if (!string.IsNullOrWhiteSpace(epub2CoverId))
            {
                var epub2Cover = manifestItems.FirstOrDefault(item =>
                    string.Equals(item.Attribute("id")?.Value, epub2CoverId, StringComparison.Ordinal));

                if (epub2Cover is not null)
                    return epub2Cover;

                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "COVER_ID_DECLARED_BUT_NOT_FOUND",
                    $"The OPF declares cover id '{epub2CoverId}', but no manifest item uses that id.",
                    result.OpfPath));
            }

            var imageItems = manifestItems
                .Where(IsImageManifestItem)
                .ToList();

            var fallbackCover = imageItems.FirstOrDefault(item =>
            {
                var id = item.Attribute("id")?.Value ?? string.Empty;
                var href = item.Attribute("href")?.Value ?? string.Empty;

                return id.Contains("cover", StringComparison.OrdinalIgnoreCase)
                       || href.Contains("cover", StringComparison.OrdinalIgnoreCase);
            });

            if (fallbackCover is not null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "COVER_FOUND_BY_FALLBACK",
                    "The cover was not explicitly declared, but an image with 'cover' in its id or href was found.",
                    result.OpfPath));
            }

            return fallbackCover;
        }

        private static bool IsImageManifestItem(XElement item)
        {
            var mediaType = item.Attribute("media-type")?.Value;

            if (string.IsNullOrWhiteSpace(mediaType))
                return false;

            return mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        }
    }
}
