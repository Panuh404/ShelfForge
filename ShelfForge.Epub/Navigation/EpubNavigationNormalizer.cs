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

        public async Task<EpubNavigationNormalizationResult> NormalizeAsync(string inputEpubPath, string outputEpubPath, 
            EpubNavigationNormalizationOptions? options = null, CancellationToken ct = default)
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
                if (string.IsNullOrWhiteSpace(opfPath))return result;

                result.OpfPath = opfPath;
                var opfPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, opfPath); 
                var opfDocument = await LoadXmlAsync(opfPhysicalPath, ct);

                result.EpubVersion = opfDocument.Root?.Attribute("version")?.Value?.Trim();
                var ncxPath = FindNcxPath(opfDocument, opfPath);

                if (string.IsNullOrWhiteSpace(ncxPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "NCX_NOT_FOUND",
                        "No toc.ncx navigation document was found. This first normalizer version only supports EPUB 2 NCX normalization.",
                        opfPath));

                    result.ErrorMessage = "NCX not found.";
                    return result;
                }

                result.NcxPath = ncxPath;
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

                if (result.NcxUpdated)
                {
                    await SaveXmlAsync(ncxDocument, ncxPhysicalPath, ct);
                }

                EpubArchiveWriter.RebuildFromDirectory(workDirectory, outputEpubPath, opfPath);

                result.Completed = true;
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "NAVIGATION_NORMALIZED",
                    $"Normalized NCX navigation with {result.NavPointCount} navPoint element(s).",
                    ncxPath));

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

        private static string? FindNcxPath(XDocument opfDocument, string opfPath)
        {
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);

            var manifestItems = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "item")
                .Select(item => new ManifestItemInfo(
                    Id: item.Attribute("id")?.Value?.Trim() ?? string.Empty,
                    Href: item.Attribute("href")?.Value?.Trim() ?? string.Empty,
                    MediaType: item.Attribute("media-type")?.Value?.Trim() ?? string.Empty))
                .ToList();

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

            if (ncxItem is null || string.IsNullOrWhiteSpace(ncxItem.Href)) return null;
            return EpubPathHelper.CombineArchivePath(opfDirectory, ncxItem.Href);
        }

        private static void NormalizeNcx(string workDirectory, XDocument ncxDocument, string ncxPath, 
            EpubNavigationNormalizationOptions options, EpubNavigationNormalizationResult result)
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

        private static void NormalizeTargetsAndLabels(string workDirectory, string ncxPath, EpubNavigationNormalizationOptions options,
            EpubNavigationNormalizationResult result, List<XElement> navPoints)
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

                var fragmentFixedSrc = RepairNcxContentFragment(workDirectory, ncxPath, normalizedSrc, result);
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

        private static string RepairNcxContentFragment(string workDirectory, string ncxPath, string src, EpubNavigationNormalizationResult result)
        {
            var fragmentIndex = src.IndexOf('#');
            if (fragmentIndex < 0)
                return src;

            var pathPart = src[..fragmentIndex];
            var fragment = src[(fragmentIndex + 1)..];

            if (string.IsNullOrWhiteSpace(fragment))
                return pathPart;

            if (IsExternalHref(pathPart))
                return src;

            var sourceDirectory = EpubPathHelper.GetArchiveDirectory(ncxPath);
            var targetArchivePath = string.IsNullOrWhiteSpace(pathPart)
                ? ncxPath
                : EpubPathHelper.CombineArchivePath(sourceDirectory, pathPart);

            var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, targetArchivePath);
            if (!File.Exists(targetPhysicalPath))
                return src;

            XDocument targetDocument;

            try
            {
                targetDocument = XDocument.Load(targetPhysicalPath);
            }
            catch
            {
                return src;
            }

            var existingIds = targetDocument.Root is null
                ? []
                : targetDocument.Root
                    .DescendantsAndSelf()
                .Select(x => x.Attribute("id")?.Value)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .ToHashSet(StringComparer.Ordinal);

            if (existingIds.Contains(fragment))
                return src;

            var sanitizedFragment = BuildValidXmlFragmentId(fragment, existingIds);

            if (sanitizedFragment is not null)
            {
                var repaired = string.IsNullOrWhiteSpace(pathPart)
                    ? $"#{sanitizedFragment}"
                    : $"{pathPart}#{sanitizedFragment}";

                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "NCX_FRAGMENT_REPAIRED",
                    $"Repaired NCX fragment reference '{fragment}' to '{sanitizedFragment}'.",
                    ncxPath));

                return repaired;
            }

            var stripped = pathPart;
            result.Diagnostics.Add(DiagnosticMessage.Warning(
                "NCX_FRAGMENT_REMOVED",
                $"Removed missing NCX fragment '{fragment}'.",
                ncxPath));

            return stripped;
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

        private sealed record ManifestItemInfo(string Id, string Href, string MediaType);
        private sealed record ResolvedNavigationTarget(string ArchivePath, string ArchivePathWithFragment); 
    }
}
