using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubNavigationAnalyzer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";

        public async Task<EpubNavigationAnalysisResult> AnalyzeAsync(string epubPath, CancellationToken ct = default)
        {
            var result = new EpubNavigationAnalysisResult { FilePath = epubPath };
            try
            {
                if (string.IsNullOrWhiteSpace(epubPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error("EPUB_PATH_EMPTY", "The EPUB path is empty."));
                    result.ErrorMessage = "EPUB path is empty.";
                    return result;
                }

                if (!File.Exists(epubPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error("EPUB_FILE_NOT_FOUND", "The EPUB file does not exist.", epubPath));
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
                result.ManifestItemCount = manifestItems.Count;

                DetectNavigationDocuments(opfDocument, manifestItems, result);
                ReadSpineItems(opfDocument, manifestItems, result);

                await AnalyzeNavDocumentAsync(archive, result, ct);
                await AnalyzeNcxAsync(archive, result, ct);
                
                AnalyzeNavigationCoverage(archive, result);
                CompareDualNavigationSources(result);
                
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
                    "NAVIGATION_ANALYSIS_CANCELLED",
                    "Navigation analysis was cancelled.",
                    epubPath));

                result.ErrorMessage = "Navigation analysis cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "NAVIGATION_ANALYSIS_FAILED",
                    ex.Message,
                    epubPath));

                result.ErrorMessage = ex.Message;
                return result;
            }
        }

        private static async Task<string?> ReadOpfPathAsync(ZipArchive archive, EpubNavigationAnalysisResult result, CancellationToken ct)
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

        private static void DetectNavigationDocuments(XDocument opfDocument, List<ManifestItemInfo> manifestItems, EpubNavigationAnalysisResult result)
        {
            var navItem = manifestItems.FirstOrDefault(x =>
                HasProperty(x, "nav")
                || x.Href.EndsWith("nav.xhtml", StringComparison.OrdinalIgnoreCase)
                || x.Href.EndsWith("nav.html", StringComparison.OrdinalIgnoreCase));

            result.NavDocumentPath = navItem?.ArchivePath;
            var spineTocId = opfDocument
                .Descendants()
                .FirstOrDefault(x => x.Name.LocalName == "spine")
                ?.Attribute("toc")
                ?.Value
                ?.Trim();

            ManifestItemInfo? ncxItem = null;

            if (!string.IsNullOrWhiteSpace(spineTocId))
            {
                ncxItem = manifestItems.FirstOrDefault(x => string.Equals(x.Id, spineTocId, StringComparison.Ordinal));
            }

            ncxItem ??= manifestItems.FirstOrDefault(x =>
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
        }

        private static void ReadSpineItems(XDocument opfDocument, List<ManifestItemInfo> manifestItems, EpubNavigationAnalysisResult result)
        {
            var manifestById = manifestItems
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .GroupBy(x => x.Id, StringComparer.Ordinal)
                .ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);

            var itemRefs = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "itemref")
                .ToList();

            result.SpineItemCount = itemRefs.Count;
            for (var index = 0; index < itemRefs.Count; index++)
            {
                var itemRef = itemRefs[index];
                var idRef = itemRef.Attribute("idref")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(idRef)) continue;

                if (!manifestById.TryGetValue(idRef, out var item))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "SPINE_IDREF_NOT_FOUND",
                        $"The spine references manifest id '{idRef}', but no manifest item with that id exists.",
                        result.OpfPath));

                    continue;
                }

                var linearValue = itemRef.Attribute("linear")?.Value?.Trim();
                result.SpineItems.Add(new EpubSpineItemInfo
                {
                    IdRef = idRef,
                    ArchivePath = item.ArchivePath,
                    MediaType = item.MediaType,
                    Order = index + 1,
                    Linear = !string.Equals(linearValue, "no", StringComparison.OrdinalIgnoreCase)
                });
            }

            result.SpineContentDocumentCount = result.SpineItems.Count(IsXhtmlSpineItem);
        }

        private static async Task AnalyzeNavDocumentAsync(ZipArchive archive, EpubNavigationAnalysisResult result, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(result.NavDocumentPath)) return;
            
            var navEntry = archive.GetEntry(result.NavDocumentPath);
            if (navEntry is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAV_DOCUMENT_FILE_MISSING",
                    $"The navigation document '{result.NavDocumentPath}' was declared but does not exist.",
                    result.NavDocumentPath));

                return;
            }
            XDocument document;

            try
            {
                document = await ReadXmlEntryAsync(navEntry, ct);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAV_DOCUMENT_UNREADABLE",
                    $"The navigation document could not be parsed. {ex.Message}",
                    result.NavDocumentPath));

                return;
            }

            var tocNav = document
                .Descendants()
                .FirstOrDefault(IsTocNavElement);

            if (tocNav is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAV_TOC_MISSING",
                    "The navigation document exists but no TOC nav element was found.",
                    result.NavDocumentPath));

                return;
            }

            var links = tocNav
                .Descendants()
                .Where(x => x.Name.LocalName == "a")
                .Where(x => !string.IsNullOrWhiteSpace(x.Attribute("href")?.Value))
                .ToList();

            foreach (var link in links)
            {
                var href = link.Attribute("href")!.Value.Trim();
                if (IsExternalHref(href)) continue;

                var target = ResolveTarget(result.NavDocumentPath, href);
                var label = NormalizeLabel(link.Value);
                if (string.IsNullOrWhiteSpace(label)) label = href;

                var depth = link
                    .Ancestors()
                    .Count(x => x.Name.LocalName == "ol");

                result.Entries.Add(new EpubNavigationEntry
                {
                    Source = EpubNavigationSource.NavDocument,
                    SourcePath = result.NavDocumentPath,
                    Label = label,
                    TargetHref = href,
                    TargetArchivePath = target.ArchivePath,
                    TargetWithFragment = target.ArchivePathWithFragment,
                    Depth = Math.Max(depth, 1)
                });
            }

            result.NavDocumentEntryCount = result.Entries.Count(x => x.Source == EpubNavigationSource.NavDocument);
            result.NavDocumentAnalyzed = true;
        }

        private static async Task AnalyzeNcxAsync(ZipArchive archive, EpubNavigationAnalysisResult result, CancellationToken ct)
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
            XDocument document;

            try
            {
                document = await ReadXmlEntryAsync(ncxEntry, ct);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NCX_UNREADABLE",
                    $"The NCX navigation file could not be parsed. {ex.Message}",
                    result.NcxPath));

                return;
            }

            var navPoints = document
                .Descendants()
                .Where(x => x.Name.LocalName == "navPoint")
                .ToList();

            foreach (var navPoint in navPoints)
            {
                var content = navPoint
                    .Elements()
                    .FirstOrDefault(x => x.Name.LocalName == "content");

                var src = content?.Attribute("src")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(src) || IsExternalHref(src)) continue;

                var label = navPoint
                    .Descendants()
                    .FirstOrDefault(x => x.Name.LocalName == "text")
                    ?.Value
                    ?.Trim();

                if (string.IsNullOrWhiteSpace(label)) label = src;
                var target = ResolveTarget(result.NcxPath, src);

                var depth = navPoint
                    .Ancestors()
                    .Count(x => x.Name.LocalName == "navPoint") + 1;

                result.Entries.Add(new EpubNavigationEntry
                {
                    Source = EpubNavigationSource.Ncx,
                    SourcePath = result.NcxPath,
                    Label = NormalizeLabel(label),
                    TargetHref = src,
                    TargetArchivePath = target.ArchivePath,
                    TargetWithFragment = target.ArchivePathWithFragment,
                    Depth = depth
                });
            }

            result.NcxEntryCount = result.Entries.Count(x => x.Source == EpubNavigationSource.Ncx);
            result.NcxAnalyzed = true;
        }

        private static void AnalyzeNavigationCoverage(ZipArchive archive, EpubNavigationAnalysisResult result)
        {
            var spineContentItems = result.SpineItems
                .Where(IsXhtmlSpineItem)
                .ToList();

            var allSpinePaths = result.SpineItems
                .Select(x => x.ArchivePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in result.Entries)
            {
                entry.TargetExists = archive.GetEntry(entry.TargetArchivePath) is not null;
                entry.TargetInSpine = allSpinePaths.Contains(entry.TargetArchivePath);
            }

            result.MissingTargetCount = result.Entries.Count(x => !x.TargetExists);
            result.DuplicateTargetCount = result.Entries
                .GroupBy(x => $"{x.Source}:{x.TargetWithFragment}", StringComparer.OrdinalIgnoreCase)
                .Where(x => x.Count() > 1)
                .Sum(x => x.Count() - 1);

            var navigationTargetPaths = result.Entries
                .Where(x => x.TargetExists)
                .Select(x => x.TargetArchivePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            result.SpineItemsMissingFromNavigation.AddRange(spineContentItems
                    .Where(x => !navigationTargetPaths.Contains(x.ArchivePath))
                    .OrderBy(x => x.Order));
            result.SpineItemsMissingFromNavigationCount = result.SpineItemsMissingFromNavigation.Count;
            result.SpineItemsCoveredByNavigationCount = spineContentItems.Count - result.SpineItemsMissingFromNavigationCount;
            result.NavigationEntriesOutsideSpine.AddRange(result.Entries
                    .Where(x => x.TargetExists && !x.TargetInSpine)
                    .OrderBy(x => x.SourcePath)
                    .ThenBy(x => x.TargetArchivePath, StringComparer.OrdinalIgnoreCase));
            result.NavigationEntriesOutsideSpineCount = result.NavigationEntriesOutsideSpine.Count;

            if (result.MissingTargetCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAVIGATION_TARGETS_MISSING",
                    $"Detected {result.MissingTargetCount} navigation entries pointing to missing files.",
                    result.OpfPath));
            }

            if (result.DuplicateTargetCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "DUPLICATE_NAVIGATION_TARGETS",
                    $"Detected {result.DuplicateTargetCount} duplicate navigation target(s).",
                    result.OpfPath));
            }

            if (result.SpineItemsMissingFromNavigationCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "SPINE_ITEMS_MISSING_FROM_NAVIGATION",
                    $"Detected {result.SpineItemsMissingFromNavigationCount} spine XHTML content document(s) not directly referenced by navigation.",
                    result.OpfPath));
            }

            if (result.NavigationEntriesOutsideSpineCount > 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "NAVIGATION_ENTRIES_OUTSIDE_SPINE",
                    $"Detected {result.NavigationEntriesOutsideSpineCount} navigation entry/entries pointing to files outside the spine.",
                    result.OpfPath));
            }
        }

        private static void CompareDualNavigationSources(EpubNavigationAnalysisResult result)
        {
            if (!result.CanCompareDualNavigation) return;

            var navTargets = BuildNavigationComparisonMap(result.Entries.Where(x => x.Source == EpubNavigationSource.NavDocument));
            var ncxTargets = BuildNavigationComparisonMap(result.Entries.Where(x => x.Source == EpubNavigationSource.Ncx));

            result.DualNavigationCompared = true;
            var sharedTargets = navTargets.Keys
                .Intersect(ncxTargets.Keys, StringComparer.OrdinalIgnoreCase)
                .ToList();

            result.SharedNavigationTargetCount = sharedTargets.Count;
            result.NavOnlyNavigationTargetCount = navTargets.Keys.Except(ncxTargets.Keys, StringComparer.OrdinalIgnoreCase).Count();
            result.NcxOnlyNavigationTargetCount = ncxTargets.Keys.Except(navTargets.Keys, StringComparer.OrdinalIgnoreCase).Count();
            result.SharedNavigationLabelMismatchCount = sharedTargets.Count(target => !navTargets[target].SetEquals(ncxTargets[target]));

            var diagnosticCode = result.NavigationSourcesDiffer 
                ? "DUAL_NAVIGATION_DIFFER"
                : "DUAL_NAVIGATION_MATCH";

            var message =result.NavigationSourcesDiffer
                ? $"EPUB 3 nav and NCX differ: "
                  + $"{result.SharedNavigationTargetCount} shared target(s), "
                  + $"{result.NavOnlyNavigationTargetCount} nav-only target(s), "
                  + $"{result.NcxOnlyNavigationTargetCount} NCX-only target(s), "
                  + $"{result.SharedNavigationLabelMismatchCount} shared target label mismatch(es)."
                : $"EPUB 3 nav and NCX contain "
                  + $"{result.SharedNavigationTargetCount} matching target(s).";

            result.Diagnostics.Add(DiagnosticMessage.Info(diagnosticCode, message, result.NavDocumentPath));
        }
        
        private static ResolvedNavigationTarget ResolveTarget(string sourceArchivePath, string href)
        {
            var fragmentIndex = href.IndexOf('#');
            var pathPart = fragmentIndex >= 0 ? href[..fragmentIndex] : href;
            var fragmentPart = fragmentIndex >= 0 ? href[fragmentIndex..] : string.Empty;
            var sourceDirectory = EpubPathHelper.GetArchiveDirectory(sourceArchivePath);
            var archivePath = string.IsNullOrWhiteSpace(pathPart)
                ? sourceArchivePath
                : EpubPathHelper.CombineArchivePath(sourceDirectory, pathPart);

            return new ResolvedNavigationTarget(
                archivePath,
                $"{archivePath}{fragmentPart}");
        }

        private static bool IsTocNavElement(XElement element)
        {
            if (element.Name.LocalName != "nav")
                return false;

            var typeAttribute = element
                .Attributes()
                .FirstOrDefault(x => x.Name.LocalName == "type");

            var value = typeAttribute?.Value ?? string.Empty;

            return value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(x => string.Equals(x, "toc", StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasProperty(ManifestItemInfo item, string propertyName)
        {
            return item.Properties
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(x => string.Equals(x, propertyName, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsExternalHref(string href)
        {
            return href.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
                   || href.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
                   || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                   || href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsXhtmlSpineItem(EpubSpineItemInfo item)
        {
            return string.Equals(item.MediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase)
                   || item.ArchivePath.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase)
                   || item.ArchivePath.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEpub2(EpubNavigationAnalysisResult result)
        {
            return result.EpubVersion?.StartsWith("2", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool IsEpub3(EpubNavigationAnalysisResult result)
        {
            return result.EpubVersion?.StartsWith("3", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static string NormalizeLabel(string value)
        {
            return string.Join(' ', value.Split( [' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        
        private static Dictionary<string, HashSet<string>> BuildNavigationComparisonMap(IEnumerable<EpubNavigationEntry> entries)
        {
            var targets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.TargetWithFragment)) continue;
                if (!targets.TryGetValue(entry.TargetWithFragment, out var labels))
                {
                    labels = new HashSet<string>(StringComparer.Ordinal);
                    targets.Add(entry.TargetWithFragment, labels);
                }

                labels.Add(NormalizeLabel(entry.Label));
            }

            return targets;
        }

        private sealed record ManifestItemInfo(string Id, string Href, string MediaType, string Properties, string ArchivePath);
        private sealed record ResolvedNavigationTarget(string ArchivePath, string ArchivePathWithFragment);
    }
}
