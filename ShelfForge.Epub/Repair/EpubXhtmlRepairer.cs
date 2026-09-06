using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System.Xml.Linq;
using System.Xml;

namespace ShelfForge.Epub.Repair
{
    public sealed class EpubXhtmlRepairer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private const string EpubNamespaceUri = "http://www.idpf.org/2007/ops";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly HashSet<string> BlockquoteAllowedBlockElements =
        [
            "address", "blockquote", "del", "div", "dl", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "ins", "noscript", "ol", "p", "pre", "script", "table", "ul", "svg" 
        ];

        public async Task<EpubXhtmlRepairResult> RepairAsync(string inputEpubPath, string outputEpubPath,  EpubXhtmlRepairOptions? options = null, 
            CancellationToken ct = default)
        {
            options ??= new EpubXhtmlRepairOptions();
            var result = new EpubXhtmlRepairResult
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
                var xhtmlPaths = ReadXhtmlManifestItems(opfDocument, opfPath);
                var spineXhtmlPaths = ReadSpineXhtmlItems(opfDocument, opfPath);
                var coverImageArchivePath = FindCoverImageArchivePath(opfDocument, opfPath);
                xhtmlPaths = IncludeArchiveXhtmlFiles(workDirectory, xhtmlPaths);

                result.XhtmlResourceCount = xhtmlPaths.Count;
                var opfChanged = await RepairOpfAsync(workDirectory, opfDocument, opfPath, xhtmlPaths, options, result, ct);
                if (opfChanged)
                {
                    await SaveXmlAsync(opfDocument, opfPhysicalPath, ct);
                }

                var idMappingsByArchivePath = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var xhtmlPath in xhtmlPaths)
                {
                    ct.ThrowIfCancellationRequested();
                    var updated = await RepairXhtmlAsync(
                        workDirectory,
                        xhtmlPath,
                        options,
                        result,
                        IsEpub2(result),
                        idMappingsByArchivePath,
                        spineXhtmlPaths,
                        coverImageArchivePath,
                        ct);
                    if (updated) result.UpdatedXhtmlCount++;
                }

                if (options.RepairXhtmlFragmentReferences)
                {
                    var xhtmlFragmentChanged = await RepairXhtmlFragmentReferencesAsync(workDirectory, xhtmlPaths, idMappingsByArchivePath, result, ct);
                    if (xhtmlFragmentChanged) result.UpdatedXhtmlCount++;
                }

                if (options.RepairOpfFragmentReferences)
                {
                    var opfFragmentChanged = await RepairOpfFragmentReferencesAsync(workDirectory, opfDocument, opfPath, idMappingsByArchivePath, result, ct);
                    if (opfFragmentChanged)
                    {
                        await SaveXmlAsync(opfDocument, opfPhysicalPath, ct);
                    }
                }

                EpubArchiveWriter.RebuildFromDirectory(workDirectory, outputEpubPath, opfPath);

                result.Completed = true;
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "XHTML_REPAIRED",
                    $"Repaired {result.UpdatedXhtmlCount} XHTML document(s).",
                    opfPath));

                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "XHTML_REPAIR_CANCELLED",
                    "XHTML repair was cancelled.",
                    inputEpubPath));

                result.ErrorMessage = "XHTML repair cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "XHTML_REPAIR_FAILED",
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

        private static void ValidateInput(string inputEpubPath, string outputEpubPath, EpubXhtmlRepairResult result)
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
                    "Input and output paths must be different. ShelfForge does not repair EPUBs in place.",
                    inputEpubPath));

                result.ErrorMessage = "Input and output paths are the same.";
            }
        }

        private static async Task<string?> ReadOpfPathAsync(string workDirectory, EpubXhtmlRepairResult result, CancellationToken ct)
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

        private static List<string> ReadXhtmlManifestItems(XDocument opfDocument, string opfPath)
        {
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);
            return opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "item")
                .Where(IsXhtmlManifestItem)
                .Select(x =>
                {
                    var href = x.Attribute("href")?.Value?.Trim() ?? string.Empty;
                    return EpubPathHelper.CombineArchivePath(opfDirectory, href);
                })
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool IsXhtmlManifestItem(XElement item)
        {
            var href = item.Attribute("href")?.Value ?? string.Empty;
            var mediaType = item.Attribute("media-type")?.Value ?? string.Empty;

            return string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase)
                   || href.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase)
                   || href.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<bool> RepairXhtmlAsync(string workDirectory, string xhtmlArchivePath, EpubXhtmlRepairOptions options, EpubXhtmlRepairResult result,
            bool isEpub2, Dictionary<string, Dictionary<string, string>> idMappingsByArchivePath, HashSet<string> spineXhtmlPaths,
            string? coverImageArchivePath, CancellationToken ct)
        {
            var xhtmlPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, xhtmlArchivePath);
            if (!File.Exists(xhtmlPhysicalPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "XHTML_FILE_MISSING",
                    $"The XHTML file '{xhtmlArchivePath}' was declared but does not exist.",
                    xhtmlArchivePath));

                return false;
            }
            XDocument document;

            try
            {
                document = await LoadXmlAsync(xhtmlPhysicalPath, ct);
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "XHTML_FILE_UNREADABLE",
                    $"The XHTML file '{xhtmlArchivePath}' could not be parsed. {ex.Message}",
                    xhtmlArchivePath));

                return false;
            }

            result.ParsedXhtmlCount++;
            var changed = false;
            if (options.AddMissingImageAlt) changed |= AddMissingImageAltAttributes(document, options, result);
            if (options.RepairBlockquoteInlineContent) changed |= RepairBlockquotes(document, result);
            if (options.RepairEmptyNavigationAnchors) changed |= RepairEmptyNavigationAnchors(document, result);
            if (options.RepairInvalidXmlIds) changed |= RepairInvalidXmlIds(document, xhtmlArchivePath, idMappingsByArchivePath, result);
            if (options.RepairDuplicateIds) changed |= RepairDuplicateIds(document, result);
            if (isEpub2 && options.RemoveEpubTypeFromEpub2Xhtml) changed |= RemoveEpubTypeAttributes(document, result);
            if (isEpub2 && options.ReplaceUnsupportedEpub2Elements) changed |= ReplaceUnsupportedEpub2Elements(document, result);
            if (isEpub2 && options.RemoveUnsupportedEpub2Attributes) changed |= RemoveUnsupportedEpub2Attributes(document, result);
            if (isEpub2) changed |= RepairNonSpineNavigationLinks(document, xhtmlArchivePath, spineXhtmlPaths, result);
            if (isEpub2) changed |= RepairBrokenImageSources(workDirectory, xhtmlArchivePath, document, coverImageArchivePath, result);
            if (options.RemoveBrokenStylesheetLinks) changed |= RemoveBrokenStylesheetLinks(workDirectory, xhtmlArchivePath, document, result);
            if (options.RepairInvalidHrefAttributes) changed |= RepairInvalidHrefAttributes(document, result);
            if (!changed) return false;

            await SaveXmlAsync(document, xhtmlPhysicalPath, ct);
            return true;
        }

        #region OPF Repair

        private static async Task<bool> RepairOpfAsync(string workDirectory, XDocument opfDocument, string opfPath, List<string> xhtmlPaths,
            EpubXhtmlRepairOptions options, EpubXhtmlRepairResult result, CancellationToken ct)
        {
            var changed = false;

            if (options.RepairOpfSvgManifestProperties && IsEpub3(result))
                changed |= await RepairSvgManifestPropertiesAsync(workDirectory, opfDocument, opfPath, xhtmlPaths, result, ct);

            if (options.RemoveInvalidOpfRoleRefinements && IsEpub3(result))
                changed |= RemoveInvalidRoleRefinements(opfDocument, result);

            if (options.RemoveOrphanedOpfMetaRefinements && IsEpub3(result))
                changed |= RemoveOrphanedMetaRefinements(opfDocument, result);

            if (options.RemoveUnsupportedOpfPageProgressionDirection)
                changed |= RemoveUnsupportedPageProgressionDirection(opfDocument, result);

            return changed;
        }

        #endregion

        #region Fragment Repair

        private static async Task<bool> RepairXhtmlFragmentReferencesAsync(string workDirectory, List<string> xhtmlPaths, Dictionary<string, 
            Dictionary<string, string>> idMappingsByArchivePath, EpubXhtmlRepairResult result, CancellationToken ct)
        {
            var anyChanged = false;

            foreach (var xhtmlPath in xhtmlPaths)
            {
                ct.ThrowIfCancellationRequested();
                
                var physicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, xhtmlPath);
                if (!File.Exists(physicalPath)) continue;

                XDocument document;

                try
                {
                    document = await LoadXmlAsync(physicalPath, ct);
                }
                catch
                {
                    continue;
                }

                var changed = await RepairXhtmlFragmentReferencesInDocumentAsync(workDirectory, xhtmlPath, document, idMappingsByArchivePath, result, ct);
                if (!changed) continue;

                await SaveXmlAsync(document, physicalPath, ct); 
                anyChanged = true;
            }

            return anyChanged;
        }

        private static async Task<bool> RepairXhtmlFragmentReferencesInDocumentAsync(string workDirectory, string sourceXhtmlPath, XDocument document,
            Dictionary<string, Dictionary<string, string>> idMappingsByArchivePath, EpubXhtmlRepairResult result, CancellationToken ct)
        {
            var changed = false;
            var sourceDirectory = EpubPathHelper.GetArchiveDirectory(sourceXhtmlPath);

            var hrefAttributes = document.Root is null
                ? []
                : document.Root
                    .DescendantsAndSelf()
                    .SelectMany(x => x.Attributes())
                    .Where(x => x.Name.LocalName == "href")
                    .Where(x => x.Value.Contains('#', StringComparison.Ordinal))
                    .Where(x => !IsExternalHref(x.Value))
                    .ToList();

            foreach (var hrefAttribute in hrefAttributes)
            {
                var href = hrefAttribute.Value.Trim();
                var hashIndex = href.IndexOf('#');
                if (hashIndex < 0) continue;

                var pathPart = href[..hashIndex];
                var fragment = href[(hashIndex + 1)..];

                if (string.IsNullOrWhiteSpace(fragment)) continue;

                var targetArchivePath = string.IsNullOrWhiteSpace(pathPart)
                    ? EpubPathHelper.NormalizeArchivePath(sourceXhtmlPath)
                    : EpubPathHelper.CombineArchivePath(
                        sourceDirectory,
                        pathPart);

                if (idMappingsByArchivePath.TryGetValue(targetArchivePath, out var mappings)
                    && mappings.TryGetValue(fragment, out var mappedFragment))
                {
                    hrefAttribute.Value = string.IsNullOrWhiteSpace(pathPart)
                        ? $"#{mappedFragment}"
                        : $"{pathPart}#{mappedFragment}";

                    result.XhtmlFragmentReferenceFixedCount++;
                    changed = true;
                    continue;
                }

                var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, targetArchivePath);

                if (!File.Exists(targetPhysicalPath))
                    continue;

                XDocument targetDocument;

                try
                {
                    targetDocument = await LoadXmlAsync(targetPhysicalPath, ct);
                }
                catch
                {
                    continue;
                }

                var existingIds = targetDocument.Root is null
                    ? new HashSet<string>(StringComparer.Ordinal)
                    : targetDocument.Root
                        .DescendantsAndSelf()
                        .Select(x => x.Attribute("id")?.Value)
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x!)
                        .ToHashSet(StringComparer.Ordinal);

                if (existingIds.Contains(fragment)) continue;
                if (string.IsNullOrWhiteSpace(pathPart)) hrefAttribute.Remove();
                else hrefAttribute.Value = pathPart;

                result.XhtmlFragmentReferenceFixedCount++;
                changed = true;
            }

            return changed;
        }

        #endregion

        #region OPF Fragment Repair

        private static async Task<bool> RepairOpfFragmentReferencesAsync(string workDirectory, XDocument opfDocument, string opfPath, 
            Dictionary<string, Dictionary<string, string>> idMappingsByArchivePath, EpubXhtmlRepairResult result, CancellationToken ct)
        {
            var changed = false;
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);

            var hrefAttributes = opfDocument
                .Descendants()
                .SelectMany(x => x.Attributes())
                .Where(x => x.Name.LocalName == "href")
                .Where(x => x.Value.Contains('#', StringComparison.Ordinal))
                .ToList();

            foreach (var hrefAttribute in hrefAttributes)
            {
                var href = hrefAttribute.Value.Trim();
                var hashIndex = href.IndexOf('#');
                if (hashIndex < 0) continue;

                var pathPart = href[..hashIndex];
                var fragment = href[(hashIndex + 1)..];

                if (string.IsNullOrWhiteSpace(pathPart) || string.IsNullOrWhiteSpace(fragment))
                    continue;

                var targetArchivePath = EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(opfDirectory, pathPart));

                if (idMappingsByArchivePath.TryGetValue(targetArchivePath, out var mappings)
                    && mappings.TryGetValue(fragment, out var mappedFragment))
                {
                    hrefAttribute.Value = $"{pathPart}#{mappedFragment}";
                    result.OpfFragmentReferenceFixedCount++;
                    changed = true;
                    continue;
                }

                var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, targetArchivePath);
                if (!File.Exists(targetPhysicalPath)) continue;
                XDocument targetDocument;

                try
                {
                    targetDocument = await LoadXmlAsync(targetPhysicalPath, ct);
                }
                catch
                {
                    continue;
                }

                var existingIds = targetDocument.Root is null
                    ? new HashSet<string>(StringComparer.Ordinal)
                    : targetDocument.Root
                        .DescendantsAndSelf()
                        .Select(x => x.Attribute("id")?.Value)
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x!)
                        .ToHashSet(StringComparer.Ordinal);

                if (existingIds.Contains(fragment))
                    continue;

                hrefAttribute.Value = pathPart;
                result.OpfFragmentReferenceFixedCount++;
                changed = true;
            }

            return changed;
        }

        #endregion

        #region OPF Content Repair

        private static async Task<bool> RepairSvgManifestPropertiesAsync(string workDirectory, XDocument opfDocument, string opfPath,
            List<string> xhtmlPaths, EpubXhtmlRepairResult result, CancellationToken ct)
        {
            var changed = false;
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);

            var manifestItems = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "item")
                .ToList();

            foreach (var item in manifestItems)
            {
                var href = item.Attribute("href")?.Value?.Trim();

                if (string.IsNullOrWhiteSpace(href)) 
                    continue;

                var archivePath = EpubPathHelper.CombineArchivePath(opfDirectory, href);
                if (!xhtmlPaths.Contains(archivePath, StringComparer.OrdinalIgnoreCase)) 
                    continue;

                var physicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, archivePath);

                if (!File.Exists(physicalPath))
                    continue;

                XDocument xhtmlDocument;
                try
                {
                    xhtmlDocument = await LoadXmlAsync(physicalPath, ct);
                }
                catch
                {
                    continue;
                }

                var hasSvg = xhtmlDocument
                    .Descendants()
                    .Any(x => x.Name.LocalName == "svg");

                if (!hasSvg)
                    continue;

                if (EnsureManifestProperty(item, "svg"))
                {
                    result.OpfSvgPropertyFixedCount++;
                    changed = true;
                }
            }

            return changed;
        }

        #endregion

        #region XHTML Content Repair

        private static bool AddMissingImageAltAttributes(XDocument document, EpubXhtmlRepairOptions options, EpubXhtmlRepairResult result)
        {
            var changed = false;
            var images = document
                .Descendants()
                .Where(x => x.Name.LocalName == "img")
                .ToList();

            foreach (var image in images)
            {
                if (image.Attribute("alt") is not null) continue;
                image.SetAttributeValue("alt", options.DefaultImageAltText);
                result.MissingAltFixedCount++;
                changed = true;
            }

            return changed;
        }

        private static bool RepairBlockquotes(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;
            var blockquotes = document
                .Descendants()
                .Where(x => x.Name.LocalName == "blockquote")
                .ToList();

            foreach (var blockquote in blockquotes)
            {
                if (RepairSingleBlockquote(blockquote))
                {
                    result.BlockquoteFixedCount++;
                    changed = true;
                }
            }

            return changed;
        }

        private static bool RepairSingleBlockquote(XElement blockquote)
        {
            var originalNodes = blockquote
                .Nodes()
                .ToList();

            if (originalNodes.Count == 0)
            {
                blockquote.Add(new XElement(blockquote.Name.Namespace + "p"));
                return true;
            }

            var newNodes = new List<object>();
            var inlineBuffer = new List<XNode>();
            var changed = false;

            foreach (var node in originalNodes)
            {
                if (IsAllowedBlockquoteNode(node))
                {
                    FlushInlineBuffer(blockquote, inlineBuffer, newNodes);
                    newNodes.Add(CloneNode(node));
                    continue;
                }

                if (IsIgnorableWhitespace(node) && inlineBuffer.Count == 0)
                    continue;

                inlineBuffer.Add(CloneNode(node));
                changed = true;
            }

            FlushInlineBuffer(blockquote, inlineBuffer, newNodes);

            if (!changed) return false;
            blockquote.ReplaceNodes(newNodes);
            return true;
        }

        private static bool RepairEmptyNavigationAnchors(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var anchors = document
                .Descendants()
                .Where(x => x.Name.LocalName == "a")
                .Where(IsInsideNavigationElement)
                .Where(x => !string.IsNullOrWhiteSpace(x.Attribute("href")?.Value))
                .Where(x => string.IsNullOrWhiteSpace(x.Value))
                .ToList();

            foreach (var anchor in anchors)
            {
                var href = anchor.Attribute("href")?.Value ?? string.Empty;
                var label = BuildLabelFromHref(href);

                anchor.RemoveNodes();
                anchor.Add(label);

                result.EmptyNavigationAnchorFixedCount++;
                changed = true;
            }

            return changed;
        }

        private static void FlushInlineBuffer(XElement blockquote, List<XNode> inlineBuffer, List<object> newNodes)
        {
            if (inlineBuffer.Count == 0) return;
            var hasMeaningfulContent = inlineBuffer.Any(x => x is not XText text || !string.IsNullOrWhiteSpace(text.Value));
            if (hasMeaningfulContent)
            {
                newNodes.Add(new XElement(blockquote.Name.Namespace + "p", inlineBuffer));
            }
            inlineBuffer.Clear();
        }

        #endregion

        #region OPF Metadata Repair

        private static bool EnsureManifestProperty(XElement item, string property)
        {
            var propertiesAttribute = item.Attribute("properties");
            if (propertiesAttribute is null)
            {
                item.SetAttributeValue("properties", property);
                return true;
            }

            var properties = propertiesAttribute.Value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            if (properties.Any(x => string.Equals(x, property, StringComparison.OrdinalIgnoreCase)))
                return false;

            properties.Add(property);
            propertiesAttribute.Value = string.Join(' ', properties);
            return true;
        }

        private static bool RemoveInvalidRoleRefinements(XDocument opfDocument, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var idTargets = opfDocument
                .Descendants()
                .Where(x => x.Attribute("id") is not null)
                .ToDictionary(
                    x => x.Attribute("id")!.Value,
                    x => x,
                    StringComparer.Ordinal);

            var invalidRoleMeta = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "meta")
                .Where(x => string.Equals(x.Attribute("property")?.Value, "role", StringComparison.OrdinalIgnoreCase))
                .Where(x =>
                {
                    var refines = x.Attribute("refines")?.Value?.Trim();

                    if (string.IsNullOrWhiteSpace(refines) || !refines.StartsWith('#'))
                        return true;

                    var targetId = refines[1..];

                    if (!idTargets.TryGetValue(targetId, out var target))
                        return true;

                    return target.Name.LocalName is not ("creator" or "contributor" or "publisher");
                })
                .ToList();

            foreach (var meta in invalidRoleMeta)
            {
                meta.Remove();
                result.InvalidOpfRoleRefinementRemovedCount++;
                changed = true;
            }

            return changed;
        }

        private static bool RemoveUnsupportedPageProgressionDirection(XDocument opfDocument, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var attributes = opfDocument
                .Descendants()
                .SelectMany(x => x.Attributes())
                .Where(x => x.Name.LocalName == "page-progression-direction")
                .ToList();

            foreach (var attribute in attributes)
            {
                attribute.Remove();
                result.OpfPageProgressionDirectionRemovedCount++;
                changed = true;
            }

            return changed;
        }

        private static bool RemoveOrphanedMetaRefinements(XDocument opfDocument, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var idTargets = opfDocument
                .Descendants()
                .Where(x => x.Attribute("id") is not null)
                .Select(x => x.Attribute("id")!.Value)
                .ToHashSet(StringComparer.Ordinal);

            var orphanedMeta = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "meta")
                .Where(x =>
                {
                    var refines = x.Attribute("refines")?.Value?.Trim();

                    if (string.IsNullOrWhiteSpace(refines) || !refines.StartsWith('#'))
                        return false;

                    var targetId = refines[1..];

                    return !idTargets.Contains(targetId);
                })
                .ToList();

            foreach (var meta in orphanedMeta)
            {
                meta.Remove();
                result.OrphanedOpfMetaRefinementRemovedCount++;
                changed = true;
            }

            return changed;
        }

        #endregion

        #region ID Repair

        private static bool RepairInvalidXmlIds(XDocument document, string xhtmlArchivePath, Dictionary<string, Dictionary<string, string>> idMappingsByArchivePath, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var elements = document.Root is null
                ? []
                : document.Root
                    .DescendantsAndSelf()
                    .ToList();

            var usedIds = elements
                .Select(x => x.Attribute("id")?.Value)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Where(IsValidXmlId)
                .ToHashSet(StringComparer.Ordinal);

            var pathMappings = new Dictionary<string, string>(StringComparer.Ordinal);

            var elementsWithIds = elements
                .Where(x => x.Attribute("id") is not null)
                .ToList();

            foreach (var element in elementsWithIds)
            {
                var idAttribute = element.Attribute("id");
                if (idAttribute is null) continue;

                var oldId = idAttribute.Value;
                if (IsValidXmlId(oldId)) continue;

                var newId = BuildValidXmlId(oldId, usedIds);
                idAttribute.Value = newId;

                pathMappings.TryAdd(oldId, newId);

                result.InvalidXmlIdFixedCount++;
                changed = true;
            }

            if (pathMappings.Count == 0)
                return changed;

            idMappingsByArchivePath[EpubPathHelper.NormalizeArchivePath(xhtmlArchivePath)] = pathMappings;

            var hrefAttributes = elements
                .SelectMany(x => x.Attributes())
                .Where(x => x.Name.LocalName == "href")
                .ToList();

            foreach (var hrefAttribute in hrefAttributes)
            {
                var href = hrefAttribute.Value;
                var hashIndex = href.IndexOf('#');
                if (hashIndex < 0) continue;

                var fragment = href[(hashIndex + 1)..];

                if (!pathMappings.TryGetValue(fragment, out var newFragment))
                    continue;

                hrefAttribute.Value = $"{href[..(hashIndex + 1)]}{newFragment}";
                changed = true;
            }

            return changed;
        }

        private static bool RepairDuplicateIds(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var usedIds = new HashSet<string>(StringComparer.Ordinal);

            var elementsWithIds = document.Root is null
                ? []
                : document.Root
                    .DescendantsAndSelf()
                    .Where(x => x.Attribute("id") is not null)
                    .ToList();

            foreach (var element in elementsWithIds)
            {
                var idAttribute = element.Attribute("id");
                if (idAttribute is null) continue;

                var id = idAttribute.Value;
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (usedIds.Add(id)) continue;

                var newId = BuildUniqueId(id, usedIds);
                idAttribute.Value = newId;

                result.DuplicateIdFixedCount++;
                changed = true;
            }

            return changed;
        }

        private static string BuildUniqueId(string baseId, HashSet<string> usedIds)
        {
            for (var index = 2; index < 10000; index++)
            {
                var candidate = $"{baseId}-{index}";
                if (usedIds.Add(candidate)) return candidate;
            }

            var fallback = $"{baseId}-{Guid.NewGuid():N}";
            usedIds.Add(fallback);
            return fallback;
        }

        #endregion

        #region EPUB 2 XHTML Repair

        private static bool RemoveEpubTypeAttributes(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var attributes = document
                .Descendants()
                .SelectMany(x => x.Attributes())
                .Where(x =>
                    x.Name.LocalName == "type"
                    && IsEpubNamespace(x.Name.NamespaceName))
                .ToList();

            foreach (var attribute in attributes)
            {
                attribute.Remove();
                result.EpubTypeAttributeRemovedCount++;
                changed = true;
            }

            return changed;
        }

        private static bool ReplaceUnsupportedEpub2Elements(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var unsupportedElementNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "article",
                "aside",
                "figcaption",
                "figure",
                "footer",
                "header",
                "main",
                "nav",
                "section"
            };

            var fallbackNamespace = document.Root?.Name.Namespace ?? XNamespace.Get("http://www.w3.org/1999/xhtml");

            var elements = document.Root is null
                ? []
                : document.Root
                    .DescendantsAndSelf()
                    .Where(x => unsupportedElementNames.Contains(x.Name.LocalName))
                    .OrderByDescending(x => x.Ancestors().Count())
                    .ToList();

            foreach (var element in elements)
            {
                var replacementNamespace = string.IsNullOrWhiteSpace(element.Name.NamespaceName)
                    ? fallbackNamespace
                    : element.Name.Namespace;

                var replacement = new XElement(
                    replacementNamespace + "div",
                    element.Attributes().Where(IsAllowedReplacementDivAttribute),
                    element.Nodes());

                element.ReplaceWith(replacement);
                result.UnsupportedEpub2ElementReplacedCount++;
                changed = true;
            }

            return changed;
        }

        #endregion

        #region Navigation Repair

        private static bool RepairNonSpineNavigationLinks(XDocument document, string xhtmlArchivePath, HashSet<string> spineXhtmlPaths, EpubXhtmlRepairResult result)
        {
            var changed = false;
            var currentDirectory = EpubPathHelper.GetArchiveDirectory(xhtmlArchivePath);

            var anchors = document
                .Descendants()
                .Where(x => x.Name.LocalName == "a")
                .Where(x => x.Attribute("href") is not null)
                .ToList();

            foreach (var anchor in anchors)
            {
                var href = anchor.Attribute("href")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(href))
                    continue;

                if (IsExternalHref(href))
                    continue;

                var targetArchivePath = EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(currentDirectory, href));
                if (spineXhtmlPaths.Contains(targetArchivePath))
                    continue;

                if (!IsXhtmlPath(targetArchivePath))
                    continue;

                anchor.Attribute("href")?.Remove();
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "NON_SPINE_REFERENCE_REMOVED",
                    $"Removed navigation link to non-spine resource '{href}'.",
                    xhtmlArchivePath));
                changed = true;
            }

            return changed;
        }

        #endregion

        #region Link Repair

        private static bool RepairBrokenImageSources(string workDirectory, string xhtmlArchivePath, XDocument document, string? coverImageArchivePath,
            EpubXhtmlRepairResult result)
        {
            var changed = false;
            var xhtmlDirectory = EpubPathHelper.GetArchiveDirectory(xhtmlArchivePath);

            var images = document
                .Descendants()
                .Where(x => x.Name.LocalName == "img")
                .ToList();

            foreach (var image in images)
            {
                var src = image.Attribute("src")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(src))
                    continue;

                if (IsExternalHref(src))
                    continue;

                var targetArchivePath = EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(xhtmlDirectory, src));
                var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, targetArchivePath);

                if (File.Exists(targetPhysicalPath))
                    continue;

                string? replacement = null;

                if (!string.IsNullOrWhiteSpace(coverImageArchivePath))
                {
                    var coverPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, coverImageArchivePath);
                    if (File.Exists(coverPhysicalPath))
                    {
                        replacement = EpubPathHelper.GetRelativeArchivePath(xhtmlDirectory, coverImageArchivePath);
                    }
                }

                if (string.IsNullOrWhiteSpace(replacement))
                {
                    var targetFileName = Path.GetFileName(src);
                    var match = Directory
                        .EnumerateFiles(workDirectory, targetFileName, SearchOption.AllDirectories)
                        .FirstOrDefault();

                    if (!string.IsNullOrWhiteSpace(match))
                    {
                        var relativePath = Path.GetRelativePath(workDirectory, match).Replace('\\', '/');
                        replacement = EpubPathHelper.GetRelativeArchivePath(xhtmlDirectory, EpubPathHelper.NormalizeArchivePath(relativePath));
                    }
                }

                if (string.IsNullOrWhiteSpace(replacement))
                {
                    image.Attribute("src")?.Remove();
                    result.Diagnostics.Add(DiagnosticMessage.Warning(
                        "BROKEN_IMAGE_SOURCE_REMOVED",
                        $"Removed broken image source '{src}'.",
                        xhtmlArchivePath));
                    changed = true;
                    continue;
                }

                if (!string.Equals(src, replacement, StringComparison.Ordinal))
                {
                    image.SetAttributeValue("src", replacement);
                    result.Diagnostics.Add(DiagnosticMessage.Info(
                        "BROKEN_IMAGE_SOURCE_REPAIRED",
                        $"Repaired broken image source '{src}' to '{replacement}'.",
                        xhtmlArchivePath));
                    changed = true;
                }
            }

            return changed;
        }

        #endregion

        #region Stylesheet Repair

        private static bool RemoveUnsupportedEpub2Attributes(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var attributes = document
                .Descendants()
                .SelectMany(x => x.Attributes())
                .Where(IsUnsupportedEpub2Attribute)
                .ToList();

            foreach (var attribute in attributes)
            {
                attribute.Remove();
                result.UnsupportedEpub2AttributeRemovedCount++;
                changed = true;
            }

            return changed;
        }

        private static bool IsUnsupportedEpub2Attribute(XAttribute attribute)
        {
            if (attribute.IsNamespaceDeclaration) 
                return false;

            if (!string.IsNullOrWhiteSpace(attribute.Name.NamespaceName))
                return false;

            if (attribute.Name.LocalName.StartsWith("data-", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(attribute.Name.LocalName, "hidden", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(attribute.Name.LocalName, "value", StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private static bool RemoveBrokenStylesheetLinks(string workDirectory, string xhtmlArchivePath, XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;
            var xhtmlDirectory = EpubPathHelper.GetArchiveDirectory(xhtmlArchivePath);

            var links = document
                .Descendants()
                .Where(x => x.Name.LocalName == "link")
                .Where(x =>
                    (x.Attribute("rel")?.Value ?? string.Empty)
                    .Contains("stylesheet", StringComparison.OrdinalIgnoreCase))
                .Where(x => !IsExternalHref(x.Attribute("href")?.Value ?? string.Empty))
                .ToList();

            foreach (var link in links)
            {
                var href = link.Attribute("href")?.Value?.Trim();

                if (string.IsNullOrWhiteSpace(href))
                {
                    link.Remove();
                    result.BrokenStylesheetLinkRemovedCount++;
                    changed = true;
                    continue;
                }

                var targetArchivePath = EpubPathHelper.CombineArchivePath(xhtmlDirectory, href);
                var targetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, targetArchivePath);
                
                if (File.Exists(targetPhysicalPath)) continue;

                link.Remove();
                result.BrokenStylesheetLinkRemovedCount++;
                changed = true;
            }

            return changed;
        }

        private static bool RepairInvalidHrefAttributes(XDocument document, EpubXhtmlRepairResult result)
        {
            var changed = false;

            var hrefAttributes = document
                .Descendants()
                .SelectMany(x => x.Attributes())
                .Where(x => x.Name.LocalName == "href")
                .ToList();

            foreach (var attribute in hrefAttributes)
            {
                var href = attribute.Value;
                if (IsValidHref(href)) continue;
                var fixedHref = TryFixHref(href);

                if (fixedHref is not null && IsValidHref(fixedHref))
                {
                    attribute.Value = fixedHref;
                }
                else
                {
                    attribute.Remove();
                }

                result.InvalidHrefFixedCount++;
                changed = true;
            }

            return changed;
        }

        #endregion

        #region Archive Scanning

        private static List<string> IncludeArchiveXhtmlFiles(string workDirectory, List<string> xhtmlPaths)
        {
            var results = new HashSet<string>(xhtmlPaths, StringComparer.OrdinalIgnoreCase);

            var files = Directory
                .EnumerateFiles(workDirectory, "*.*", SearchOption.AllDirectories)
                .Where(x =>
                    x.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase)
                    || x.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var file in files)
            {
                var relativePath = Path.GetRelativePath(workDirectory, file).Replace('\\', '/');
                results.Add(EpubPathHelper.NormalizeArchivePath(relativePath));
            }

            return results
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        #endregion

        #region OPF Interpretation

        private static HashSet<string> ReadSpineXhtmlItems(XDocument opfDocument, string opfPath)
        {
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);

            var manifestById = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "item")
                .Select(item => new ManifestItemInfo(
                    Id: item.Attribute("id")?.Value?.Trim() ?? string.Empty,
                    Href: item.Attribute("href")?.Value?.Trim() ?? string.Empty,
                    MediaType: item.Attribute("media-type")?.Value?.Trim() ?? string.Empty,
                    Properties: item.Attribute("properties")?.Value?.Trim() ?? string.Empty))
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .ToDictionary(x => x.Id, x => x, StringComparer.Ordinal);

            return opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "itemref")
                .Select(x => x.Attribute("idref")?.Value?.Trim())
                .OfType<string>()
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(idref => manifestById.TryGetValue(idref, out var item)
                    ? EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(opfDirectory, item.Href))
                    : null)
                .OfType<string>()
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Where(IsXhtmlPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        
        private static string? FindCoverImageArchivePath(XDocument opfDocument, string opfPath)
        {
            var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);
            var manifestItems = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "item")
                .Select(item => new ManifestItemInfo(
                    Id: item.Attribute("id")?.Value?.Trim() ?? string.Empty,
                    Href: item.Attribute("href")?.Value?.Trim() ?? string.Empty,
                    MediaType: item.Attribute("media-type")?.Value?.Trim() ?? string.Empty,
                    Properties: item.Attribute("properties")?.Value?.Trim() ?? string.Empty))
                .ToList();

            var coverByProperty = manifestItems.FirstOrDefault(item =>
                item.Properties.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(x => string.Equals(x, "cover-image", StringComparison.OrdinalIgnoreCase)));

            if (!string.IsNullOrWhiteSpace(coverByProperty?.Href))
                return EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(opfDirectory, coverByProperty.Href));

            var coverId = opfDocument
                .Descendants()
                .Where(x => x.Name.LocalName == "meta")
                .FirstOrDefault(meta => string.Equals(meta.Attribute("name")?.Value, "cover", StringComparison.OrdinalIgnoreCase))
                ?.Attribute("content")
                ?.Value
                ?.Trim();

            if (!string.IsNullOrWhiteSpace(coverId))
            {
                var coverItem = manifestItems.FirstOrDefault(item => string.Equals(item.Id, coverId, StringComparison.Ordinal));
                if (!string.IsNullOrWhiteSpace(coverItem?.Href))
                    return EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(opfDirectory, coverItem.Href));
            }

            var fallbackCover = manifestItems.FirstOrDefault(item =>
                item.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                && (item.Href.Contains("cover", StringComparison.OrdinalIgnoreCase) || item.Id.Contains("cover", StringComparison.OrdinalIgnoreCase)));

            return string.IsNullOrWhiteSpace(fallbackCover?.Href)
                ? null
                : EpubPathHelper.NormalizeArchivePath(EpubPathHelper.CombineArchivePath(opfDirectory, fallbackCover.Href));
        }

        #endregion

        #region Classification Helpers

        private static bool IsEpub2(EpubXhtmlRepairResult result)
        {
            return result.EpubVersion?.StartsWith("2", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool IsEpub3(EpubXhtmlRepairResult result)
        {
            return result.EpubVersion?.StartsWith("3", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static bool IsXhtmlPath(string archivePath)
        {
            return archivePath.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase)
                   || archivePath.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEpubNamespace(string namespaceName)
        {
            return string.Equals(namespaceName, EpubNamespaceUri, StringComparison.OrdinalIgnoreCase)
                   || namespaceName.Contains("idpf", StringComparison.OrdinalIgnoreCase)
                   || namespaceName.Contains("ops", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAllowedBlockquoteNode(XNode node)
        {
            if (node is not XElement element) return false;
            return BlockquoteAllowedBlockElements.Contains(element.Name.LocalName);
        }

        private static bool IsIgnorableWhitespace(XNode node)
        {
            return node is XText text && string.IsNullOrWhiteSpace(text.Value);
        }

        private static bool IsInsideNavigationElement(XElement element)
        {
            return element.Ancestors().Any(x => x.Name.LocalName == "nav");
        }

        private static bool IsValidHref(string href)
        {
            if (string.IsNullOrWhiteSpace(href)) return false;
            if (href.Any(char.IsControl)) return false;
            if (href.Any(x => x is '<' or '>' or '"')) return false;
            if (href.Any(char.IsWhiteSpace)) return false;

            return Uri.TryCreate(href, UriKind.RelativeOrAbsolute, out _);
        }

        private static bool IsValidXmlId(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;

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

        private static string BuildValidXmlId(string originalId, HashSet<string> usedIds)
        {
            var sanitized = new string(originalId
                    .Trim()
                    .Select(x => IsSafeXmlIdCharacter(x) ? x : '_')
                    .ToArray());

            if (string.IsNullOrWhiteSpace(sanitized))
                sanitized = "sf_id";

            if (!IsValidXmlId(sanitized))
                sanitized = $"sf_{sanitized.Trim('_')}";

            if (string.IsNullOrWhiteSpace(sanitized) || !IsValidXmlId(sanitized))
                sanitized = "sf_id";

            var candidate = sanitized;
            var index = 2;

            while (usedIds.Contains(candidate) || !IsValidXmlId(candidate))
            {
                candidate = $"{sanitized}_{index}";
                index++;
            }

            usedIds.Add(candidate);
            return candidate;
        }

        private static bool IsSafeXmlIdCharacter(char value)
        {
            return char.IsLetterOrDigit(value)
                   || value is '_' or '-' or '.';
        }

        #endregion

        #region XML and IO Helpers

        private static bool IsAllowedReplacementDivAttribute(XAttribute attribute)
        {
            if (attribute.IsNamespaceDeclaration)
                return true;

            if (attribute.Name.NamespaceName == "http://www.w3.org/XML/1998/namespace")
                return true;

            if (!string.IsNullOrWhiteSpace(attribute.Name.NamespaceName))
                return false;

            if (attribute.Name.LocalName.StartsWith("data-", StringComparison.OrdinalIgnoreCase))
                return false;

            return attribute.Name.LocalName is
                "class" or
                "dir" or
                "id" or
                "lang" or
                "style" or
                "title";
        }

        private static string? TryFixHref(string href)
        {
            href = href
                .Trim()
                .Replace('\\', '/');

            if (string.IsNullOrWhiteSpace(href)) return null;
            if (href.Any(x => x is '<' or '>' or '"')) return null;
            href = string.Join("%20", href.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
            return href;
        }

        private static bool IsExternalHref(string href)
        {
            if (string.IsNullOrWhiteSpace(href))
                return false;

            return href.Contains(':', StringComparison.Ordinal);
        }

        private static string BuildLabelFromHref(string href)
        {
            var fragmentIndex = href.IndexOf('#');
            var pathPart = fragmentIndex >= 0 ? href[..fragmentIndex] : href;
            var fileName = Path.GetFileNameWithoutExtension(pathPart);

            if (string.IsNullOrWhiteSpace(fileName)) return "Untitled";
            return NormalizeLabel(fileName.Replace('_', ' ').Replace('-', ' '));
        }

        private static string NormalizeLabel(string value)
        {
            return string.Join(' ', value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        private static XNode CloneNode(XNode node)
        {
            return node switch
            {
                XElement element => new XElement(element),
                XCData cdata => new XCData(cdata.Value),
                XText text => new XText(text.Value),
                XComment comment => new XComment(comment.Value),
                XProcessingInstruction pi => new XProcessingInstruction(pi.Target, pi.Data),
                XDocumentType documentType => new XDocumentType(
                    documentType.Name,
                    documentType.PublicId,
                    documentType.SystemId,
                    documentType.InternalSubset),
                _ => new XText(node.ToString())
            };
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

        private sealed record ManifestItemInfo(string Id, string Href, string MediaType, string Properties);

        #endregion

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
                // Temporary cleanup failure should not fail the repair result.
            }
        }
    }
}
