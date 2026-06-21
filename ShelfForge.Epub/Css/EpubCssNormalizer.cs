using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssNormalizer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";

        public async Task<EpubCssNormalizationResult> NormalizeAsync(string inputEpubPath, string outputEpubPath, EpubCssNormalizationOptions? options = null, CancellationToken ct = default)
        {
            options ??= new EpubCssNormalizationOptions();
            var result = new EpubCssNormalizationResult
            {
                InputPath = inputEpubPath,
                OutputPath = outputEpubPath
            };

            var workDirectory = CreateTemporaryWorkDirectory();

            try
            {
                ValidateInput(inputEpubPath, outputEpubPath, options, result);
                if (result.HasErrors) return result;

                await EpubFileSystem.ExtractToDirectoryAsync(inputEpubPath, workDirectory, ct);
                
                var opfPath = await ReadOpfPathAsync(workDirectory, result, ct);
                if (string.IsNullOrWhiteSpace(opfPath)) return result;

                result.OpfPath = opfPath;

                var opfPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, opfPath);
                var opfDocument = await LoadXmlAsync(opfPhysicalPath, ct);
                var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);
                var stylesheetArchivePath = EpubPathHelper.CombineArchivePath(opfDirectory, options.StylesheetHref);

                result.StylesheetArchivePath = stylesheetArchivePath;
                await WriteStandardStylesheetAsync(workDirectory, stylesheetArchivePath, ct);
                EnsureStylesheetManifestItem(opfDocument, options.StylesheetHref, result);
                await SaveXmlAsync(opfDocument, opfPhysicalPath, ct);

                var xhtmlItems = ReadXhtmlManifestItems(opfDocument, opfPath);
                result.XhtmlResourceCount = xhtmlItems.Count;

                foreach (var xhtmlPath in xhtmlItems)
                {
                    ct.ThrowIfCancellationRequested();
                    var updated = await InjectStylesheetLinkAsync(workDirectory, xhtmlPath, stylesheetArchivePath, options, result, ct);
                    if (updated) result.UpdatedXhtmlCount++;
                }

                EpubArchiveWriter.RebuildFromDirectory(workDirectory, outputEpubPath, opfPath);
                result.Completed = true;
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "CSS_NORMALIZED",
                    $"ShelfForge stylesheet injected into {result.UpdatedXhtmlCount} XHTML document(s).",
                    stylesheetArchivePath));

                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "CSS_NORMALIZATION_CANCELLED",
                    "CSS normalization was cancelled.",
                    inputEpubPath));

                result.ErrorMessage = "CSS normalization cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "CSS_NORMALIZATION_FAILED",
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

        private static void ValidateInput(string inputEpubPath, string outputEpubPath, EpubCssNormalizationOptions options, EpubCssNormalizationResult result)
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
                    "Input and output paths must be different. ShelfForge does not modify EPUBs in place.",
                    inputEpubPath));

                result.ErrorMessage = "Input and output paths are the same.";
                return;
            }

            if (string.IsNullOrWhiteSpace(options.StylesheetHref))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "STYLESHEET_HREF_EMPTY",
                    "Stylesheet href cannot be empty."));

                result.ErrorMessage = "Stylesheet href is empty.";
            }
        }

        private static async Task<string?> ReadOpfPathAsync(string workDirectory, EpubCssNormalizationResult result, CancellationToken ct)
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

        private static void EnsureStylesheetManifestItem(XDocument opfDocument, string stylesheetHref, EpubCssNormalizationResult result)
        {
            var package = opfDocument.Root;
            if (package is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OPF_EMPTY",
                    "The OPF package document is empty.",
                    result.OpfPath));

                result.ErrorMessage = "OPF empty.";
                return;
            }

            var manifest = package
                .Elements()
                .FirstOrDefault(x => x.Name.LocalName == "manifest");

            if (manifest is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "MANIFEST_MISSING",
                    "The OPF package document does not contain a manifest.",
                    result.OpfPath));

                result.ErrorMessage = "Manifest missing.";
                return;
            }

            var existingItem = manifest
                .Elements()
                .FirstOrDefault(x =>
                    x.Name.LocalName == "item"
                    && string.Equals(x.Attribute("href")?.Value, stylesheetHref, StringComparison.OrdinalIgnoreCase));

            if (existingItem is not null)
                return;

            var id = BuildUniqueManifestId(manifest, "shelfforge-css");

            manifest.Add(new XElement(
                manifest.Name.Namespace + "item",
                new XAttribute("id", id),
                new XAttribute("href", stylesheetHref),
                new XAttribute("media-type", "text/css")));

            result.ManifestUpdated = true;
        }

        private static string BuildUniqueManifestId(XElement manifest, string baseId)
        {
            var existingIds = manifest
                .Elements()
                .Where(x => x.Name.LocalName == "item")
                .Select(x => x.Attribute("id")?.Value)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToHashSet(StringComparer.Ordinal);

            if (!existingIds.Contains(baseId)) return baseId;
            
            for (var index = 2; index < 1000; index++)
            {
                var candidate = $"{baseId}-{index}";
                if (!existingIds.Contains(candidate)) return candidate;
            }

            return $"{baseId}-{Guid.NewGuid():N}";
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

        private static async Task<bool> InjectStylesheetLinkAsync(string workDirectory, string xhtmlArchivePath, string stylesheetArchivePath,
            EpubCssNormalizationOptions options, EpubCssNormalizationResult result, CancellationToken ct)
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

            var head = document
                .Descendants()
                .FirstOrDefault(x => x.Name.LocalName == "head");

            if (head is null)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "XHTML_HEAD_MISSING",
                    $"The XHTML file '{xhtmlArchivePath}' does not contain a head element.",
                    xhtmlArchivePath));

                return false;
            }

            var xhtmlDirectory = EpubPathHelper.GetArchiveDirectory(xhtmlArchivePath);
            var relativeHref = EpubPathHelper.GetRelativeArchivePath(xhtmlDirectory, stylesheetArchivePath);
            var alreadyLinked = head
                .Elements()
                .Any(x =>
                    x.Name.LocalName == "link"
                    && string.Equals(x.Attribute("href")?.Value, relativeHref, StringComparison.OrdinalIgnoreCase));

            if (alreadyLinked)
            {
                result.AlreadyLinkedXhtmlCount++;
                return false;
            }

            var link = new XElement(
                head.Name.Namespace + "link",
                new XAttribute("rel", "stylesheet"),
                new XAttribute("type", "text/css"),
                new XAttribute("href", relativeHref));

            if (options.InjectAfterExistingStylesheets)
            {
                var lastStylesheet = head
                    .Elements()
                    .LastOrDefault(x =>
                        x.Name.LocalName == "link"
                        && (x.Attribute("rel")?.Value ?? string.Empty)
                            .Contains("stylesheet", StringComparison.OrdinalIgnoreCase));

                if (lastStylesheet is not null) lastStylesheet.AddAfterSelf(link);
                else head.Add(link);
            }
            else
            {
                head.AddFirst(link);
            }

            await SaveXmlAsync(document, xhtmlPhysicalPath, ct);
            return true;
        }

        private static async Task WriteStandardStylesheetAsync(string workDirectory, string stylesheetArchivePath, CancellationToken ct)
        {
            var stylesheetPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, stylesheetArchivePath);
            var stylesheetDirectory = Path.GetDirectoryName(stylesheetPhysicalPath);
            if (!string.IsNullOrWhiteSpace(stylesheetDirectory)) Directory.CreateDirectory(stylesheetDirectory);
            await File.WriteAllTextAsync(stylesheetPhysicalPath, ShelfForgeStandardStylesheet.Content, ct);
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
    }
}
