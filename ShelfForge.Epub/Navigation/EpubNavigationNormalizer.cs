using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System.Xml;
using System.Xml.Linq;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubNavigationNormalizer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";

        public async Task<EpubNavigationNormalizationResult> NormalizeAsync(string inputEpubPath,
                                                                            string outputEpubPath, 
                                                                            EpubNavigationNormalizationOptions? options = null,
                                                                            CancellationToken ct = default)
        {
            options ??= new EpubNavigationNormalizationOptions();
            var result = new EpubNavigationNormalizationResult
            {
                InputPath = inputEpubPath,
                OutputPath = outputEpubPath
            };

            var workDirectory = CreateTemporaryWorkDirectory();

            try
            {
                ValidateInput(inputEpubPath, outputEpubPath, result);
                if (result.HasErrors) return result;

                await EpubFileSystem.ExtractToDirectoryAsync(inputEpubPath, workDirectory, ct);
                var opfPath = await ReadOpfPathAsync(workDirectory, result, ct);
                if (string.IsNullOrWhiteSpace(opfPath)) return result;
                result.OpfPath = opfPath;

                var opfPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, opfPath);
                var opfDocument = await LoadXmlAsync(opfPhysicalPath, ct);

                result.EpubVersion = opfDocument.Root?.Attribute("version")?.Value?.Trim();

                var manifestItems = ReadManifestItems(opfDocument, opfPath);
                var navDocumentPath = FindNavDocumentPath(manifestItems);
                var ncxPath = FindNcxPath(opfDocument, manifestItems);

                result.NavDocumentPath = navDocumentPath;
                result.NcxPath = ncxPath;

                var useNavDocument = IsEpub3(result.EpubVersion) || (!IsEpub2(result.EpubVersion) && !string.IsNullOrWhiteSpace(navDocumentPath));
                var ncxFallbackProcessed = false;
                if (useNavDocument)
                {
                    if (string.IsNullOrWhiteSpace(navDocumentPath))
                    {
                        result.Diagnostics.Add(DiagnosticMessage.Error(
                            "NAV_DOCUMENT_NOT_FOUND",
                            "No EPUB 3 navigation document was found.",
                            opfPath));
                        result.ErrorMessage = "Navigation document not found.";
                        return result;
                    }

                    var navPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, navDocumentPath);
                    if (!File.Exists(navPhysicalPath))
                    {
                        result.Diagnostics.Add(DiagnosticMessage.Error(
                            "NAV_DOCUMENT_FILE_NOT_FOUND",
                            $"The navigation document '{navDocumentPath}' was declared but does not exist.",
                            navDocumentPath));
                        result.ErrorMessage = "Navigation document file not found.";
                        return result;
                    }

                    var navDocument = await LoadXmlAsync(navPhysicalPath, ct);
                    NormalizeNavDocument(workDirectory, navDocument, navDocumentPath, options, result);

                    if (result.HasErrors) return result;
                    if (result.NavDocumentUpdated)
                    {
                        await SaveXmlAsync(navDocument, navPhysicalPath, ct);
                    }
                    if (IsEpub3(result.EpubVersion) && !string.IsNullOrWhiteSpace(ncxPath))
                    {
                        var ncxPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, ncxPath);
                        if (!File.Exists(ncxPhysicalPath))
                        {
                            result.Diagnostics.Add(DiagnosticMessage.Warning(
                                "NCX_FILE_NOT_FOUND",
                                $"The legacy NCX fallback '{ncxPath}' was declared but does not exist.",
                                ncxPath));
                        }
                        else
                        {
                            var ncxDocument = await LoadXmlAsync(ncxPhysicalPath, ct);
                            ncxFallbackProcessed = true;
                            NormalizeNcx(workDirectory, ncxDocument, ncxPath, options, result);

                            if (result.HasErrors) return result;
                            if (result.NcxUpdated)
                            {
                                await SaveXmlAsync(ncxDocument, ncxPhysicalPath, ct);
                            }
                        }
                    }
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(ncxPath))
                    {
                        result.Diagnostics.Add(DiagnosticMessage.Error(
                            "NCX_NOT_FOUND",
                            "No EPUB 2 NCX navigation document was found.",
                            opfPath));
                        result.ErrorMessage = "NCX not found.";
                        return result;
                    }

                    var ncxPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, ncxPath);
                    if (!File.Exists(ncxPhysicalPath))
                    {
                        result.Diagnostics.Add(DiagnosticMessage.Error(
                            "NCX_FILE_NOT_FOUND",
                            $"The NCX file '{ncxPath}' was declared but does not exist.",
                            ncxPath));
                        result.ErrorMessage = "NCX file not found.";
                        return result;
                    }

                    var ncxDocument = await LoadXmlAsync(ncxPhysicalPath, ct);
                    NormalizeNcx(workDirectory, ncxDocument, ncxPath, options, result);

                    if (result.HasErrors) return result;
                    if (result.NcxUpdated)
                    {
                        await SaveXmlAsync(ncxDocument, ncxPhysicalPath, ct);
                    }
                }

                EpubArchiveWriter.RebuildFromDirectory(workDirectory, outputEpubPath, opfPath);

                result.Completed = true;
                var normalizedPath = useNavDocument ? result.NavDocumentPath : result.NcxPath;
                var normalizedSources =
                    useNavDocument
                        ? ncxFallbackProcessed ? "EPUB 3 nav document and NCX fallback" : "EPUB 3 nav document"
                        : "NCX";

                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "NAVIGATION_NORMALIZED",
                    $"Normalized {normalizedSources} with {result.NavigationEntryCount} total entry/entries.",
                    normalizedPath));

                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NAVIGATION_NORMALIZATION_CANCELLED",
                    "Navigation normalization was cancelled.",
                    inputEpubPath));
                result.ErrorMessage = "Navigation normalization cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "NAVIGATION_NORMALIZATION_FAILED",
                    ex.Message,
                    inputEpubPath));
                result.ErrorMessage = ex.Message;
                return result;
            }
            finally
            {
                TryDeleteDirectory(workDirectory);
            }
        }

        private static void ValidateInput(string inputEpubPath, string outputEpubPath, EpubNavigationNormalizationResult result)
        {
            if (string.IsNullOrWhiteSpace(inputEpubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_PATH_EMPTY",
                    "Input EPUB path is empty."));

                result.ErrorMessage = "Input path is empty.";
                return;
            }

            if (string.IsNullOrWhiteSpace(outputEpubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OUTPUT_PATH_EMPTY",
                    "Output EPUB path is empty."));

                result.ErrorMessage = "Output path is empty.";
                return;
            }

            if (!File.Exists(inputEpubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_FILE_NOT_FOUND",
                    "Input EPUB file does not exist.",
                    inputEpubPath));

                result.ErrorMessage = "Input file not found.";
                return;
            }

            if (Path.GetFullPath(inputEpubPath)
                .Equals(Path.GetFullPath(outputEpubPath), StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_OUTPUT_SAME_PATH",
                    "Input and output paths must be different. ShelfForge does not normalize EPUBs in place.",
                    inputEpubPath));

                result.ErrorMessage = "Input and output paths are the same.";
            }
        }

        private static async Task<string?> ReadOpfPathAsync(string workDirectory, EpubNavigationNormalizationResult result, CancellationToken ct)
        {
            var containerPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, ContainerArchivePath);

            if (!File.Exists(containerPhysicalPath))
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
                containerDocument = await LoadXmlAsync(containerPhysicalPath, ct);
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

        private static string? FindNavDocumentPath(List<ManifestItemInfo> manifestItems)
        {
            var navItem = manifestItems.FirstOrDefault(x =>
                HasProperty(x, "nav")
                || x.Href.EndsWith("nav.xhtml", StringComparison.OrdinalIgnoreCase)
                || x.Href.EndsWith("nav.html", StringComparison.OrdinalIgnoreCase));

            return navItem?.ArchivePath;
        }

        private static string? FindNcxPath(XDocument opfDocument, List<ManifestItemInfo> manifestItems)
        {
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

            return ncxItem?.ArchivePath;
        }

        private static void NormalizeNcx(string workDirectory,
                                         XDocument ncxDocument, 
                                         string ncxPath, 
                                         EpubNavigationNormalizationOptions options, 
                                         EpubNavigationNormalizationResult result)
        {
            var navMap = ncxDocument
                .Descendants()
                .FirstOrDefault(x => x.Name.LocalName == "navMap");

            if (navMap is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "NCX_NAVMAP_MISSING",
                    "The NCX document does not contain a navMap element.",
                    ncxPath));

                result.ErrorMessage = "NCX navMap missing.";
                return;
            }

            var navPoints = navMap
                .Descendants()
                .Where(x => x.Name.LocalName == "navPoint")
                .ToList();

            result.NavPointCount = navPoints.Count;

            NormalizeTargetsAndLabels(workDirectory, ncxPath, options, result, navPoints); 
            if (options.EnsureNavPointIds)
            {
                EnsureUniqueNavPointIds(navMap, result); 
            }

            if (options.NormalizePlayOrder)
            {
                var currentNavPoints = navMap
                    .Descendants()
                    .Where(x => x.Name.LocalName == "navPoint")
                    .ToList();

                if (NormalizePlayOrder(currentNavPoints, result))
                    result.NcxUpdated = true;
            }
        }
        
        private static void NormalizeNavDocument(string workDirectory,
                                                 XDocument navDocument,
                                                 string navDocumentPath,
                                                 EpubNavigationNormalizationOptions options,
                                                 EpubNavigationNormalizationResult result)
        {
            var tocNav = navDocument
                .Descendants()
                .FirstOrDefault(IsTocNavElement);

            if (tocNav is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "NAV_TOC_MISSING",
                    "The EPUB 3 navigation document does not contain a TOC nav element.",
                    navDocumentPath));
                result.ErrorMessage = "Navigation TOC missing.";
                return;
            }

            var links = tocNav
                .Descendants()
                .Where(x => x.Name.LocalName == "a")
                .ToList();

            result.NavDocumentEntryCount = links.Count;
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var link in links)
            {
                if (link.Document is null) continue;

                var hrefAttribute = link.Attribute("href");
                if (hrefAttribute is null || string.IsNullOrWhiteSpace(hrefAttribute.Value))
                {
                    result.MissingTargetCount++;
                    if (options.RemoveMissingTargets)
                    {
                        RemoveNavDocumentTarget(link);
                        result.MissingTargetsRemovedCount++;
                        result.NavDocumentUpdated = true;
                    }
                    continue;
                }

                var originalHref = hrefAttribute.Value;
                var normalizedHref = NormalizeHref(originalHref);

                if (!string.Equals(originalHref, normalizedHref, StringComparison.Ordinal))
                {
                    hrefAttribute.Value = normalizedHref;
                    result.ContentSrcNormalizedCount++;
                    result.NavDocumentUpdated = true;
                }

                if (options.NormalizeLabels)
                {
                    NormalizeNavDocumentLabel(link, normalizedHref, result);
                }

                if (IsExternalHref(normalizedHref)) continue;

                var repairedHref = RepairNavigationFragment(
                    workDirectory,
                    navDocumentPath,
                    normalizedHref,
                    result,
                    "NAV_FRAGMENT_REPAIRED",
                    "NAV_FRAGMENT_REMOVED",
                    "navigation");

                if (!string.Equals(repairedHref, normalizedHref, StringComparison.Ordinal))
                {
                    hrefAttribute.Value = repairedHref;
                    result.FragmentReferencesFixedCount++;
                    result.NavDocumentUpdated = true;
                    normalizedHref = repairedHref;
                }

                var target = ResolveTarget(navDocumentPath, normalizedHref);
                var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, target.ArchivePath);

                if (!File.Exists(targetPhysicalPath))
                {
                    result.MissingTargetCount++;
                    if (options.RemoveMissingTargets)
                    {
                        RemoveNavDocumentTarget(link);
                        result.MissingTargetsRemovedCount++;
                        result.NavDocumentUpdated = true;
                    }
                    continue;
                }

                if (!seenTargets.Add(target.ArchivePathWithFragment))
                {
                    result.DuplicateTargetCount++;
                    if (options.RemoveDuplicateTargets)
                    {
                        RemoveNavDocumentTarget(link);
                        result.DuplicateTargetsRemovedCount++;
                        result.NavDocumentUpdated = true;
                    }
                }
            }
        }
        
        private static void NormalizeNavDocumentLabel(XElement link, string href, EpubNavigationNormalizationResult result)
        {
            var originalLabel = link.Value;
            var normalizedLabel = NormalizeLabel(originalLabel);

            if (string.IsNullOrWhiteSpace(normalizedLabel)) normalizedLabel = BuildLabelFromHref(href);
            if (string.Equals(originalLabel, normalizedLabel, StringComparison.Ordinal)) return;

            // Do not flatten valid inline markup such as:
            // <a><span>Chapter</span> One</a>
            if (link.Elements().Any()) return;

            link.Value = normalizedLabel;
            result.LabelsNormalizedCount++;
            result.NavDocumentUpdated = true;
        }

        private static void RemoveNavDocumentTarget(XElement link)
        {
            var listItem = link.Ancestors().FirstOrDefault(x => x.Name.LocalName == "li");
            if (listItem is null)
            {
                link.Remove();
                return;
            }

            var hasNestedList = listItem.Elements().Any(x => x.Name.LocalName == "ol" || x.Name.LocalName == "ul");
            if (!hasNestedList)
            {
                listItem.Remove();
                return;
            }

            var replacement = new XElement(link.Name.Namespace + "span");
            foreach (var attribute in link.Attributes())
            {
                if (attribute.Name.LocalName == "href") continue;
                replacement.Add(new XAttribute(attribute));
            }

            replacement.Add(link.Nodes());
            link.ReplaceWith(replacement);
        }
        
        private static void NormalizeTargetsAndLabels(string workDirectory, 
                                                      string ncxPath, 
                                                      EpubNavigationNormalizationOptions options,
                                                      EpubNavigationNormalizationResult result, 
                                                      List<XElement> navPoints)
        {
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var navPoint in navPoints)
            {
                if (navPoint.Document is null)
                    continue;

                var content = GetDirectChild(navPoint, "content");
                var srcAttribute = content?.Attribute("src");

                if (srcAttribute is null || string.IsNullOrWhiteSpace(srcAttribute.Value))
                {
                    result.MissingTargetCount++;

                    if (options.RemoveMissingTargets)
                    {
                        navPoint.Remove();
                        result.MissingTargetsRemovedCount++;
                        result.NcxUpdated = true;
                    }

                    continue;
                }

                var originalSrc = srcAttribute.Value;
                var normalizedSrc = NormalizeHref(originalSrc);
                
                if (!string.Equals(originalSrc, normalizedSrc, StringComparison.Ordinal))
                {
                    srcAttribute.Value = normalizedSrc;
                    result.ContentSrcNormalizedCount++;
                    result.NcxUpdated = true;
                }

                var fragmentFixedSrc = RepairNavigationFragment(
                    workDirectory,
                    ncxPath,
                     normalizedSrc,
                    result,
                    "NCX_FRAGMENT_REPAIRED",
                    "NCX_FRAGMENT_REMOVED",
                    "NCX");
                
                if (!string.Equals(fragmentFixedSrc, normalizedSrc, StringComparison.Ordinal))
                {
                    srcAttribute.Value = fragmentFixedSrc;
                    result.FragmentReferencesFixedCount++;
                    result.NcxUpdated = true;
                    normalizedSrc = fragmentFixedSrc;
                }

                if (IsExternalHref(normalizedSrc)) continue;
                var target = ResolveTarget(ncxPath, normalizedSrc);

                var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, target.ArchivePath);
                if (!File.Exists(targetPhysicalPath))
                {
                    result.MissingTargetCount++;
                    if (options.RemoveMissingTargets)
                    {
                        navPoint.Remove();
                        result.MissingTargetsRemovedCount++;
                        result.NcxUpdated = true;
                    }
                    continue;
                }

                var targetKey = target.ArchivePathWithFragment;
                if (!seenTargets.Add(targetKey))
                {
                    result.DuplicateTargetCount++;
                    if (options.RemoveDuplicateTargets)
                    {
                        navPoint.Remove();
                        result.DuplicateTargetsRemovedCount++;
                        result.NcxUpdated = true;
                        continue;
                    }
                }

                if (options.NormalizeLabels)
                {
                    NormalizeNavPointLabel(navPoint, normalizedSrc, result);
                }
            }
        }

        private static void NormalizeNavPointLabel(XElement navPoint, string src, EpubNavigationNormalizationResult result)
        {
            var navLabel = GetDirectChild(navPoint, "navLabel");
            if (navLabel is null)
            {
                navLabel = new XElement(navPoint.Name.Namespace + "navLabel");
                var content = GetDirectChild(navPoint, "content");

                if (content is not null) content.AddBeforeSelf(navLabel);
                else navPoint.AddFirst(navLabel);
                
                result.NcxUpdated = true;
            }

            var text = GetDirectChild(navLabel, "text");
            if (text is null)
            {
                text = new XElement(navPoint.Name.Namespace + "text", BuildLabelFromHref(src));
                navLabel.Add(text);
                result.LabelsNormalizedCount++;
                result.NcxUpdated = true;
                return;
            }

            var originalLabel = text.Value;
            var normalizedLabel = NormalizeLabel(originalLabel);

            if (string.IsNullOrWhiteSpace(normalizedLabel)) normalizedLabel = BuildLabelFromHref(src);
            if (!string.Equals(originalLabel, normalizedLabel, StringComparison.Ordinal))
            {
                text.Value = normalizedLabel;
                result.LabelsNormalizedCount++;
                result.NcxUpdated = true;
            }
        }

        private static void EnsureUniqueNavPointIds(XElement navMap, EpubNavigationNormalizationResult result)
        {
            var navPoints = navMap
                .Descendants()
                .Where(x => x.Name.LocalName == "navPoint")
                .ToList();

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < navPoints.Count; index++)
            {
                var navPoint = navPoints[index];
                var idAttribute = navPoint.Attribute("id");
                var id = idAttribute?.Value?.Trim();

                if (string.IsNullOrWhiteSpace(id))
                {
                    navPoint.SetAttributeValue("id", BuildNavPointId(index + 1, seenIds));
                    result.MissingIdFixedCount++;
                    result.NcxUpdated = true;
                    continue;
                }

                if (!seenIds.Add(id))
                {
                    navPoint.SetAttributeValue("id", BuildNavPointId(index + 1, seenIds));
                    result.DuplicateIdFixedCount++;
                    result.NcxUpdated = true;
                }
            }
        }

        private static bool NormalizePlayOrder(List<XElement> navPoints, EpubNavigationNormalizationResult result)
        {
            var changed = false;
            var nextPlayOrder = 1;

            var playOrderByTarget = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var navPoint in navPoints)
            {
                var content = GetDirectChild(navPoint, "content");
                var src = NormalizeHref(content?.Attribute("src")?.Value ?? string.Empty);

                int playOrder;

                if (!string.IsNullOrWhiteSpace(src))
                {
                    if (!playOrderByTarget.TryGetValue(src, out playOrder))
                    {
                        playOrder = nextPlayOrder;
                        playOrderByTarget.Add(src, playOrder);
                        nextPlayOrder++;
                    }
                }
                else
                {
                    playOrder = nextPlayOrder;
                    nextPlayOrder++;
                }

                var existingAttribute = navPoint.Attribute("playOrder");
                var existingValue = existingAttribute?.Value;

                if (existingValue == playOrder.ToString())
                    continue;

                navPoint.SetAttributeValue("playOrder", playOrder.ToString());
                result.PlayOrderUpdatedCount++;
                changed = true;
            }

            return changed;
        }

        private static string BuildNavPointId(int index, HashSet<string> seenIds)
        {
            for (var attempt = index; attempt < index + 10000; attempt++)
            {
                var candidate = $"navpoint-{attempt:0000}";
                if (seenIds.Add(candidate)) return candidate;
            }

            var fallback = $"navpoint-{Guid.NewGuid():N}";
            seenIds.Add(fallback);
            return fallback;
        }

        private static XElement? GetDirectChild(XElement element, string localName)
        {
            return element
                .Elements()
                .FirstOrDefault(x => x.Name.LocalName == localName);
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

            return new ResolvedNavigationTarget(archivePath, $"{archivePath}{fragmentPart}");
        }

        private static bool IsExternalHref(string href)
        {
            return href.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
                   || href.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
                   || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                   || href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeHref(string href)
        {
            return href.Trim().Replace('\\', '/');
        }

        private static string RepairNavigationFragment(string workDirectory,
                                                       string sourceArchivePath,
                                                       string href,
                                                       EpubNavigationNormalizationResult result,
                                                       string repairedDiagnosticCode,
                                                       string removedDiagnosticCode,
                                                       string sourceName)
        {
            var fragmentIndex = href.IndexOf('#');
            if (fragmentIndex < 0) return href;

            var pathPart = href[..fragmentIndex];
            var fragment = href[(fragmentIndex + 1)..];

            if (string.IsNullOrWhiteSpace(fragment)) return pathPart;
            if (IsExternalHref(pathPart)) return href;

            var sourceDirectory = EpubPathHelper.GetArchiveDirectory(sourceArchivePath);
            var targetArchivePath = string.IsNullOrWhiteSpace(pathPart)
                    ? sourceArchivePath
                    : EpubPathHelper.CombineArchivePath(sourceDirectory, pathPart);

            var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, targetArchivePath);
            if (!File.Exists(targetPhysicalPath)) return href;

            XDocument targetDocument;
            try
            {
                targetDocument = XDocument.Load(targetPhysicalPath);
            }
            catch
            {
                return href;
            }

            var existingIds = targetDocument.Root is null
                ? []
                : targetDocument.Root
                    .DescendantsAndSelf()
                    .Select(x => x.Attribute("id")?.Value)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToHashSet(StringComparer.Ordinal);

            if (existingIds.Contains(fragment)) return href;

            var sanitizedFragment = BuildValidXmlFragmentId(fragment, existingIds);
            if (sanitizedFragment is not null)
            {
                var repaired = string.IsNullOrWhiteSpace(pathPart) ? $"#{sanitizedFragment}" : $"{pathPart}#{sanitizedFragment}";
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    repairedDiagnosticCode,
                    $"Repaired {sourceName} fragment reference '{fragment}' to '{sanitizedFragment}'.",
                    sourceArchivePath));
                return repaired;
            }

            result.Diagnostics.Add(DiagnosticMessage.Warning(
                removedDiagnosticCode,
                $"Removed missing {sourceName} fragment '{fragment}'.",
                sourceArchivePath));

            return pathPart;
        }
        
        private static string? BuildValidXmlFragmentId(string originalFragment, HashSet<string> existingIds)
        {
            if (string.IsNullOrWhiteSpace(originalFragment))
                return null;

            if (IsValidXmlId(originalFragment) && existingIds.Contains(originalFragment))
                return originalFragment;

            var sanitized = new string(originalFragment
                .Trim()
                .Select(x => IsSafeXmlIdCharacter(x) ? x : '_')
                .ToArray());

            if (string.IsNullOrWhiteSpace(sanitized))
                sanitized = "sf_id";

            if (!IsValidXmlId(sanitized))
                sanitized = $"sf_{sanitized.Trim('_')}";

            if (string.IsNullOrWhiteSpace(sanitized) || !IsValidXmlId(sanitized))
                sanitized = "sf_id";

            return existingIds.Contains(sanitized) ? sanitized : null;
        }

        private static bool IsValidXmlId(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            try
            {
                XmlConvert.VerifyNCName(value);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSafeXmlIdCharacter(char value)
        {
            return char.IsLetterOrDigit(value)
                   || value is '_' or '-' or '.';
        }

        private static string NormalizeLabel(string value)
        {
            return string.Join(' ', value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        private static string BuildLabelFromHref(string href)
        {
            var fragmentIndex = href.IndexOf('#');
            var pathPart = fragmentIndex >= 0 ? href[..fragmentIndex] : href;
            var fileName = Path.GetFileNameWithoutExtension(pathPart);

            if (string.IsNullOrWhiteSpace(fileName)) return "Untitled";
            return NormalizeLabel(fileName.Replace('_', ' ').Replace('-', ' '));
        }

        private static async Task<XDocument> LoadXmlAsync(string path, CancellationToken ct)
        {
            await using var stream = File.OpenRead(path);
            using var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream, ct);
            memoryStream.Position = 0;
            return XDocument.Load(memoryStream);
        }

        private static async Task SaveXmlAsync(XDocument document, string path, CancellationToken ct) 
        {
            await using var stream = File.Create(path);
            await document.SaveAsync(stream, SaveOptions.None, ct);
        }

        private static string CreateTemporaryWorkDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ShelfForge", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void TryDeleteDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            catch
            {
                // Temporary cleanup failure should not fail the normalization result.
            }
        }

        private sealed record ManifestItemInfo(string Id, string Href, string MediaType, string Properties, string ArchivePath);
        private sealed record ResolvedNavigationTarget(string ArchivePath, string ArchivePathWithFragment);
        
        #region Helpers
        
        private static bool IsTocNavElement(XElement element)
        {
            if (element.Name.LocalName != "nav") return false;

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

        private static bool IsEpub2(string? version) => version?.StartsWith("2", StringComparison.OrdinalIgnoreCase) == true;
        private static bool IsEpub3(string? version) => version?.StartsWith("3", StringComparison.OrdinalIgnoreCase) == true;
        
        #endregion
    }
}
