using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ShelfForge.Epub.Content
{
    public sealed class EpubContentAnalyzer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";

        public async Task<EpubContentAnalysisResult> AnalyzeAsync(string epubPath, CancellationToken ct = default)
        {
            var result = new EpubContentAnalysisResult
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

                    result.ErrorMessage = "EPUB path is empty.";
                    return result;
                }

                if (!File.Exists(epubPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "EPUB_FILE_NOT_FOUND",
                        "The EPUB file does not exist.",
                        epubPath));

                    result.ErrorMessage = "EPUB file not found.";
                    return result;
                }

                await using var fileStream = File.OpenRead(epubPath);
                using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read, leaveOpen: false);

                var opfPath = await ReadOpfPathAsync(archive, result, ct);
                if (string.IsNullOrWhiteSpace(opfPath)) return result;
                result.OpfPath = opfPath;
                
                var opfEntry = archive.GetEntry(opfPath);
                if (opfEntry is null)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "OPF_FILE_NOT_FOUND",
                        $"The OPF package document '{opfPath}' was declared but does not exist.",
                        opfPath));

                    result.ErrorMessage = "OPF file not found.";
                    return result;
                }

                var opfDocument = await ReadXmlEntryAsync(opfEntry, ct);
                AnalyzePackage(opfDocument, result);

                var manifestItems = ReadManifestItems(opfDocument, opfPath);
                var spineIdRefs = ReadSpineIdRefs(opfDocument);

                result.ManifestItemCount = manifestItems.Count;
                result.SpineItemCount = spineIdRefs.Count;

                AnalyzeManifest(manifestItems, result);
                await AnalyzeNcxAsync(archive, result, ct);
                await AnalyzeSpineContentAsync(archive, manifestItems, spineIdRefs, result, ct);
                ClassifyRisk(result);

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
                    "CONTENT_ANALYSIS_CANCELLED",
                    "Content analysis was cancelled.",
                    epubPath));

                result.ErrorMessage = "Content analysis cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "CONTENT_ANALYSIS_FAILED",
                    ex.Message,
                    epubPath));

                result.ErrorMessage = ex.Message;
                return result;
            }
        }

        private static async Task<string?> ReadOpfPathAsync(ZipArchive archive, EpubContentAnalysisResult result, CancellationToken ct)
        {
            var containerEntry = archive.GetEntry(ContainerArchivePath);
            if (containerEntry is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "CONTAINER_XML_MISSING",
                    "The EPUB is missing 'META-INF/container.xml'.",
                    ContainerArchivePath));

                result.ErrorMessage = "Container XML missing.";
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

                result.ErrorMessage = "Container XML invalid.";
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

                result.ErrorMessage = "OPF path missing.";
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

        private static void AnalyzePackage(XDocument opfDocument, EpubContentAnalysisResult result)
        {
            var package = opfDocument.Root;
            if (package is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OPF_EMPTY",
                    "The OPF package document is empty.",
                    result.OpfPath));

                return;
            }

            result.EpubVersion = package.Attribute("version")?.Value?.Trim();
            result.IsFixedLayout = DetectFixedLayout(opfDocument);
            if (result.IsFixedLayout)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "FIXED_LAYOUT_EPUB",
                    "This EPUB appears to be fixed-layout. Automatic content normalization should be skipped or handled conservatively.",
                    result.OpfPath));
            }
        }

        private static bool DetectFixedLayout(XDocument opfDocument)
        {
            var metadataElements = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "meta");

            foreach (var meta in metadataElements)
            {
                var property = meta.Attribute("property")?.Value?.Trim();
                var name = meta.Attribute("name")?.Value?.Trim();
                var content = meta.Attribute("content")?.Value?.Trim();
                var value = string.IsNullOrWhiteSpace(content)
                    ? meta.Value.Trim()
                    : content;

                if (string.Equals(property, "rendition:layout", StringComparison.OrdinalIgnoreCase)
                    && value.Contains("pre-paginated", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (string.Equals(name, "fixed-layout", StringComparison.OrdinalIgnoreCase)
                    && value.Contains("true", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static List<ManifestItemInfo> ReadManifestItems(XDocument opfDocument, string opfPath)
        {
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);

            return opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "item")
                .Select(item =>
                {
                    var id = item.Attribute("id")?.Value?.Trim() ?? string.Empty;
                    var href = item.Attribute("href")?.Value?.Trim() ?? string.Empty;
                    var mediaType = item.Attribute("media-type")?.Value?.Trim() ?? string.Empty;
                    var properties = item.Attribute("properties")?.Value?.Trim() ?? string.Empty;

                    return new ManifestItemInfo(
                        Id: id,
                        Href: href,
                        MediaType: mediaType,
                        Properties: properties,
                        ArchivePath: EpubPathHelper.CombineArchivePath(opfDirectory, href));
                })
                .ToList();
        }

        private static List<string> ReadSpineIdRefs(XDocument opfDocument)
        {
            return opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "itemref")
                .Select(x => x.Attribute("idref")?.Value?.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .ToList();
        }

        private static void AnalyzeManifest(List<ManifestItemInfo> manifestItems, EpubContentAnalysisResult result)
        {
            result.XhtmlResourceCount = manifestItems.Count(IsXhtmlItem);
            result.CssResourceCount = manifestItems.Count(IsCssItem);
            result.ImageResourceCount = manifestItems.Count(x => x.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase));
            result.FontResourceCount = manifestItems.Count(IsFontItem);
            result.ScriptResourceCount = manifestItems.Count(IsScriptItem);

            var navItem = manifestItems.FirstOrDefault(x =>
                HasProperty(x, "nav")
                || x.Href.EndsWith("nav.xhtml", StringComparison.OrdinalIgnoreCase)
                || x.Href.EndsWith("nav.html", StringComparison.OrdinalIgnoreCase));

            result.NavDocumentPath = navItem?.ArchivePath;

            var ncxItem = manifestItems.FirstOrDefault(x =>
                string.Equals(x.MediaType, "application/x-dtbncx+xml", StringComparison.OrdinalIgnoreCase)
                || x.Href.EndsWith(".ncx", StringComparison.OrdinalIgnoreCase));

            result.NcxPath = ncxItem?.ArchivePath;

            if (IsEpub3(result) && !result.HasNavDocument)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAV_DOCUMENT_MISSING",
                    "No EPUB 3 navigation document was found.",
                    result.OpfPath));
            }

            if (IsEpub2(result) && !result.HasNcx)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NCX_DOCUMENT_MISSING",
                    "No EPUB 2 NCX navigation document was found.",
                    result.OpfPath));
            }

            if (!IsEpub2(result) && !IsEpub3(result) && !result.HasAnyNavigation)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAVIGATION_MISSING",
                    "No navigation document was found.",
                    result.OpfPath));
            }

            if (result.CssResourceCount == 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "NO_CSS_FILES",
                    "No CSS files were declared in the manifest.",
                    result.OpfPath));
            }
        }

        private static async Task AnalyzeNcxAsync(ZipArchive archive, EpubContentAnalysisResult result, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(result.NcxPath)) return;
            var ncxEntry = archive.GetEntry(result.NcxPath);
            if (ncxEntry is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NCX_FILE_MISSING",
                    $"The NCX file '{result.NcxPath}' was declared but does not exist.",
                    result.NcxPath));

                return;
            }

            try
            {
                var ncxDocument = await ReadXmlEntryAsync(ncxEntry, ct);

                result.NcxNavPointCount = ncxDocument
                    .Descendants()
                    .Count(x => x.Name.LocalName == "navPoint");

                if (result.NcxNavPointCount == 0)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "NCX_HAS_NO_NAVPOINTS",
                        "The NCX navigation file exists but contains no navPoint elements.",
                        result.NcxPath));
                }
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NCX_UNREADABLE",
                    $"The NCX navigation file could not be parsed. {ex.Message}",
                    result.NcxPath));
            }
        }

        private static async Task AnalyzeSpineContentAsync(ZipArchive archive, List<ManifestItemInfo> manifestItems, List<string> spineIdRefs, 
            EpubContentAnalysisResult result, CancellationToken ct)
        {
            var manifestById = manifestItems
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .GroupBy(x => x.Id, StringComparer.Ordinal)
                .ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);

            var spineContentItems = spineIdRefs
                .Select(idref => manifestById.TryGetValue(idref, out var item) ? item : null)
                .Where(x => x is not null)
                .Select(x => x!)
                .Where(IsXhtmlItem)
                .ToList();

            result.SpineContentDocumentCount = spineContentItems.Count;

            foreach (var item in spineContentItems)
            {
                ct.ThrowIfCancellationRequested();

                var entry = archive.GetEntry(item.ArchivePath);
                if (entry is null)
                {
                    result.UnreadableXhtmlCount++;
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "SPINE_DOCUMENT_MISSING",
                        $"The spine document '{item.ArchivePath}' does not exist in the archive.",
                        item.ArchivePath));

                    continue;
                }

                XDocument document;

                try
                {
                    document = await ReadXmlEntryAsync(entry, ct);
                }
                catch
                {
                    result.UnreadableXhtmlCount++;
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "SPINE_DOCUMENT_UNREADABLE",
                        $"The spine document '{item.ArchivePath}' could not be parsed as XML/XHTML.",
                        item.ArchivePath));

                    continue;
                }

                result.ParsedXhtmlCount++;
                AnalyzeXhtmlDocument(document, result);
            }
        }

        private static void AnalyzeXhtmlDocument(XDocument document, EpubContentAnalysisResult result)
        {
            var elements = document
                .Descendants()
                .ToList();

            var headingCount = elements.Count(IsHeadingElement);
            if (headingCount == 0) result.SpineDocumentsWithoutHeadingCount++;
            result.HeadingElementCount += headingCount;

            var hasTitleElement = document
                .Descendants()
                .Any(x =>
                    x.Name.LocalName == "title"
                    && !string.IsNullOrWhiteSpace(x.Value));

            if (hasTitleElement) result.SpineDocumentsWithTitleElementCount++;
            var headingCandidateCount = elements.Count(IsHeadingCandidateElement);

            result.DetectedHeadingCandidateCount += headingCandidateCount;

            if (headingCount > 0 || hasTitleElement || headingCandidateCount > 0)
                result.SpineDocumentsWithHeadingCandidateCount++;
            else
                result.SpineDocumentsWithoutHeadingOrTitleCount++;

            result.InlineStyleAttributeCount += elements.Count(x => x.Attribute("style") is not null);
            result.StylesheetLinkCount += elements.Count(x => x.Name.LocalName == "link" && (x.Attribute("rel")?.Value ?? string.Empty)
                .Contains("stylesheet", StringComparison.OrdinalIgnoreCase));
            result.CalibreClassReferenceCount += elements.Count(HasCalibreClass);
            result.ImageElementCount += elements.Count(x => x.Name.LocalName == "img" || x.Name.LocalName == "image");
            result.TableElementCount += elements.Count(x => x.Name.LocalName == "table");
            result.SvgElementCount += elements.Count(x => x.Name.LocalName == "svg");
            result.MathElementCount += elements.Count(x => x.Name.LocalName == "math");
            result.ScriptElementCount += elements.Count(x => x.Name.LocalName == "script");
        }

        private static void ClassifyRisk(EpubContentAnalysisResult result)
        {
            if (result.CalibreClassReferenceCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "CALIBRE_CLASSES_DETECTED",
                    $"Detected {result.CalibreClassReferenceCount} Calibre class references. This is common and can usually be normalized by a CSS/profile pass.",
                    result.OpfPath));
            }

            if (result.InlineStyleAttributeCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "INLINE_STYLES_DETECTED",
                    $"Detected {result.InlineStyleAttributeCount} inline style attributes.",
                    result.OpfPath));
            }

            if (result.IsFixedLayout || result.UnreadableXhtmlCount > 0)
            {
                result.RiskLevel = EpubContentRiskLevel.High;
                result.RecommendedProfile = EpubContentProfileRecommendation.Skip;
                return;
            }

            if (!result.HasAnyNavigation)
            {
                result.RiskLevel = EpubContentRiskLevel.Medium;
                result.RecommendedProfile = EpubContentProfileRecommendation.Conservative;
                return;
            }

            if (result.ScriptResourceCount > 0
                || result.ScriptElementCount > 0
                || result.MathElementCount > 0
                || result.TableElementCount > 0)
            {
                result.RiskLevel = EpubContentRiskLevel.Medium;
                result.RecommendedProfile = EpubContentProfileRecommendation.Conservative;
                return;
            }

            if (result.SpineDocumentsWithoutHeadingOrTitleCount > 0
                && result.NcxNavPointCount == 0)
            {
                result.RiskLevel = EpubContentRiskLevel.Medium;
                result.RecommendedProfile = EpubContentProfileRecommendation.Conservative;
                return;
            }

            if (result.SvgElementCount > 5)
            {
                result.RiskLevel = EpubContentRiskLevel.Medium;
                result.RecommendedProfile = EpubContentProfileRecommendation.Conservative;
                return;
            }

            result.RiskLevel = EpubContentRiskLevel.Low;
            result.RecommendedProfile = EpubContentProfileRecommendation.Standard;
        }

        private static bool IsEpub2(EpubContentAnalysisResult result)
        {
            return result.EpubVersion?.StartsWith("2", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool IsEpub3(EpubContentAnalysisResult result)
        {
            return result.EpubVersion?.StartsWith("3", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool IsHeadingCandidateElement(XElement element)
        {
            var localName = element.Name.LocalName;
            if (localName is not ("p" or "div" or "section" or "header" or "span")) return false;
            
            var searchableAttributes = element
                .Attributes()
                .Where(x => x.Name.LocalName is "class" or "id" or "type")
                .Select(x => x.Value);

            var combined = string.Join(' ', searchableAttributes);
            if (string.IsNullOrWhiteSpace(combined)) return false;
            return combined.Contains("chapter", StringComparison.OrdinalIgnoreCase)
                   || combined.Contains("title", StringComparison.OrdinalIgnoreCase)
                   || combined.Contains("heading", StringComparison.OrdinalIgnoreCase)
                   || combined.Contains("part", StringComparison.OrdinalIgnoreCase)
                   || combined.Contains("section", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsXhtmlItem(ManifestItemInfo item)
        {
            return string.Equals(item.MediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCssItem(ManifestItemInfo item)
        {
            return string.Equals(item.MediaType, "text/css", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".css", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFontItem(ManifestItemInfo item)
        {
            return item.MediaType.Contains("font", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".woff", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".woff2", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsScriptItem(ManifestItemInfo item)
        {
            return string.Equals(item.MediaType, "text/javascript", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(item.MediaType, "application/javascript", StringComparison.OrdinalIgnoreCase)
                   || item.Href.EndsWith(".js", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasProperty(ManifestItemInfo item, string propertyName)
        {
            return item.Properties
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(x => string.Equals(x, propertyName, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsHeadingElement(XElement element)
        {
            return element.Name.LocalName is "h1" or "h2" or "h3" or "h4" or "h5" or "h6";
        }

        private static bool HasCalibreClass(XElement element)
        {
            var classValue = element.Attribute("class")?.Value;

            return !string.IsNullOrWhiteSpace(classValue)
                   && classValue.Contains("calibre", StringComparison.OrdinalIgnoreCase);
        }

        private sealed record ManifestItemInfo(string Id, string Href, string MediaType, string Properties, string ArchivePath);
    }
}
