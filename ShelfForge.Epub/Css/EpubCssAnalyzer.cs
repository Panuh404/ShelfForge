using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssAnalyzer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly Regex CssClassSelectorRegex = new(@"(?<![A-Za-z0-9_-])\.([A-Za-z_][A-Za-z0-9_-]*)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public async Task<EpubCssAnalysisResult> AnalyzeAsync(string epubPath, CancellationToken ct = default)
        {
            var result = new EpubCssAnalysisResult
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
                result.EpubVersion = opfDocument.Root?.Attribute("version")?.Value?.Trim();

                var manifestItems = ReadManifestItems(opfDocument, opfPath);
                var cssItems = manifestItems
                    .Where(IsCssItem)
                    .ToList();
                var xhtmlItems = manifestItems
                    .Where(IsXhtmlItem)
                    .ToList();

                result.CssResourceCount = cssItems.Count;
                result.XhtmlResourceCount = xhtmlItems.Count;

                var cssClassCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var xhtmlClassCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                await AnalyzeCssResourcesAsync(archive, cssItems, cssClassCounts, result, ct);
                await AnalyzeXhtmlResourcesAsync(archive, xhtmlItems, xhtmlClassCounts, result, ct);
                BuildClassUsage(cssClassCounts, xhtmlClassCounts, result); 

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
                    "CSS_ANALYSIS_CANCELLED",
                    "CSS analysis was cancelled.",
                    epubPath));

                result.ErrorMessage = "CSS analysis cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "CSS_ANALYSIS_FAILED",
                    ex.Message,
                    epubPath));

                result.ErrorMessage = ex.Message;
                return result;
            }
        }

        private static async Task<string?> ReadOpfPathAsync(ZipArchive archive, EpubCssAnalysisResult result, CancellationToken ct)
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

        private static async Task<string> ReadTextEntryAsync(ZipArchiveEntry entry, CancellationToken ct)
        {
            await using var entryStream = entry.Open();
            using var reader = new StreamReader(entryStream);
            return await reader.ReadToEndAsync(ct);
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

                    return new ManifestItemInfo(
                        Id: id,
                        Href: href,
                        MediaType: mediaType,
                        ArchivePath: EpubPathHelper.CombineArchivePath(opfDirectory, href));
                })
                .ToList();
        }

        private static async Task AnalyzeCssResourcesAsync(ZipArchive archive, List<ManifestItemInfo> cssItems, Dictionary<string, int> cssClassCounts, 
            EpubCssAnalysisResult result, CancellationToken ct)
        {
            foreach (var item in cssItems)
            {
                ct.ThrowIfCancellationRequested();
                var entry = archive.GetEntry(item.ArchivePath);
                if (entry is null)
                {
                    result.UnreadableCssResourceCount++;
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "CSS_FILE_MISSING",
                        $"The CSS file '{item.ArchivePath}' was declared but does not exist.",
                        item.ArchivePath));

                    continue;
                }

                var resource = new EpubCssResourceInfo
                {
                    ArchivePath = item.ArchivePath,
                    SizeBytes = entry.Length
                };

                try
                {
                    var css = await ReadTextEntryAsync(entry, ct);
                    var selectorCount = CountSelectors(css);
                    var classSelectorMatches = CssClassSelectorRegex.Matches(css);

                    resource.SelectorCount = selectorCount;
                    resource.ClassSelectorCount = classSelectorMatches.Count;

                    foreach (Match match in classSelectorMatches)
                    {
                        var className = match.Groups[1].Value.Trim();
                        if (string.IsNullOrWhiteSpace(className)) continue;
                        Increment(cssClassCounts, className);
                    }

                    result.ParsedCssResourceCount++;
                    result.CssResources.Add(resource);
                }
                catch (Exception ex)
                {
                    result.UnreadableCssResourceCount++;
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "CSS_FILE_UNREADABLE",
                        $"The CSS file '{item.ArchivePath}' could not be read. {ex.Message}",
                        item.ArchivePath));
                }
            }
        }

        private static async Task AnalyzeXhtmlResourcesAsync(ZipArchive archive, List<ManifestItemInfo> xhtmlItems, Dictionary<string, int> xhtmlClassCounts,
            EpubCssAnalysisResult result, CancellationToken ct)
        {
            foreach (var item in xhtmlItems)
            {
                ct.ThrowIfCancellationRequested();
                var entry = archive.GetEntry(item.ArchivePath);
                if (entry is null)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "XHTML_FILE_MISSING",
                        $"The XHTML file '{item.ArchivePath}' was declared but does not exist.",
                        item.ArchivePath));

                    continue;
                }
                XDocument document;

                try
                {
                    document = await ReadXmlEntryAsync(entry, ct);
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "XHTML_FILE_UNREADABLE",
                        $"The XHTML file '{item.ArchivePath}' could not be parsed. {ex.Message}",
                        item.ArchivePath));

                    continue;
                }

                result.ParsedXhtmlResourceCount++;

                var elements = document
                    .Descendants()
                    .ToList();

                result.StylesheetLinkCount += elements.Count(x =>
                    x.Name.LocalName == "link"
                    && (x.Attribute("rel")?.Value ?? string.Empty)
                        .Contains("stylesheet", StringComparison.OrdinalIgnoreCase));

                var classAttributes = elements
                    .Select(x => x.Attribute("class")?.Value)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToList();

                result.ClassAttributeCount += classAttributes.Count;
                foreach (var classAttribute in classAttributes)
                {
                    var classNames = classAttribute.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    foreach (var className in classNames)
                    {
                        result.ClassReferenceCount++;
                        Increment(xhtmlClassCounts, className);
                    }
                }
            }
        }

        private static void BuildClassUsage(Dictionary<string, int> cssClassCounts, Dictionary<string, int> xhtmlClassCounts, EpubCssAnalysisResult result)
        {
            var allClassNames = cssClassCounts.Keys
                .Concat(xhtmlClassCounts.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var className in allClassNames)
            {
                cssClassCounts.TryGetValue(className, out var cssCount);
                xhtmlClassCounts.TryGetValue(className, out var xhtmlCount);
                result.Classes.Add(new EpubCssClassUsage
                {
                    ClassName = className,
                    CssSelectorCount = cssCount,
                    XhtmlReferenceCount = xhtmlCount
                });
            }

            result.UniqueClassReferenceCount = xhtmlClassCounts.Count;
            result.UniqueCssClassSelectorCount = cssClassCounts.Count;
            result.CalibreClassReferenceCount = result.Classes
                .Where(x => x.IsCalibreClass)
                .Sum(x => x.XhtmlReferenceCount);
            result.MissingCssClassCount = result.Classes.Count(x => x.IsUsedInXhtml && !x.IsDefinedInCss);
            result.UnusedCssClassCount = result.Classes.Count(x => x.IsDefinedInCss && !x.IsUsedInXhtml);

            if (result.MissingCssClassCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "MISSING_CSS_CLASSES",
                    $"Detected {result.MissingCssClassCount} classes used in XHTML but not defined in CSS.",
                    result.OpfPath));
            }

            if (result.UnusedCssClassCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "UNUSED_CSS_CLASSES",
                    $"Detected {result.UnusedCssClassCount} classes defined in CSS but not used in XHTML.",
                    result.OpfPath));
            }
        }

        private static int CountSelectors(string css)
        {
            var count = 0;

            foreach (var block in css.Split('}'))
            {
                var braceIndex = block.IndexOf('{');
                if (braceIndex <= 0) continue;

                var selectorText = block[..braceIndex];
                count += selectorText
                    .Split(',')
                    .Select(x => x.Trim())
                    .Count(x => !string.IsNullOrWhiteSpace(x));
            }

            return count;
        }

        private static void Increment(Dictionary<string, int> dictionary, string key)
        {
            if (dictionary.TryGetValue(key, out var count)) dictionary[key] = count + 1;
            else dictionary[key] = 1;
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

        private sealed record ManifestItemInfo(string Id, string Href, string MediaType, string ArchivePath);
    }
}
