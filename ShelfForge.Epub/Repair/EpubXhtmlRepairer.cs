using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;

namespace ShelfForge.Epub.Repair
{
    public sealed class EpubXhtmlRepairer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly HashSet<string> BlockquoteAllowedBlockElements =
        [
            "address", "blockquote", "del", "div", "dl", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "ins", "noscript", "ol", "p", "pre", "script", "table", "ul", "svg" 
        ];

        public async Task<EpubXhtmlRepairResult> RepairAsync(string inputEpubPath, string outputEpubPath,  EpubXhtmlRepairOptions? options = null, CancellationToken ct = default)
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
                var xhtmlPaths = ReadXhtmlManifestItems(opfDocument, opfPath);
                
                result.XhtmlResourceCount = xhtmlPaths.Count;
                foreach (var xhtmlPath in xhtmlPaths)
                {
                    ct.ThrowIfCancellationRequested();
                    var updated = await RepairXhtmlAsync(workDirectory, xhtmlPath, options, result, ct);
                    if (updated) result.UpdatedXhtmlCount++;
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

        private static async Task<bool> RepairXhtmlAsync(string workDirectory, string xhtmlArchivePath, EpubXhtmlRepairOptions options,
            EpubXhtmlRepairResult result, CancellationToken ct)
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
            if (!changed) return false;

            await SaveXmlAsync(document, xhtmlPhysicalPath, ct);
            return true;
        }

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
