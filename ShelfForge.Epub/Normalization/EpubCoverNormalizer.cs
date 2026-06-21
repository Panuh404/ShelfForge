using ImageMagick;
using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Internal;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverNormalizer
    {
        private const string ContainerArchivePath = "META-INF/container.xml";
        private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly XNamespace OpfNamespace = "http://www.idpf.org/2007/opf";

        public async Task<EpubCoverNormalizationResult> NormalizeAsync(string inputEpubPath, string outputEpubPath, 
            EpubCoverNormalizationOptions? options = null, CancellationToken ct = default)
        {
            options ??= new EpubCoverNormalizationOptions();
            var result = new EpubCoverNormalizationResult
            {
                InputPath = inputEpubPath,
                OutputPath = outputEpubPath
            };

            var workDirectory = CreateTemporaryWorkDirectory();

            try
            {
                ValidateInput(inputEpubPath, outputEpubPath, options, result);

                if (result.HasErrors)
                    return result;

                await EpubFileSystem.ExtractToDirectoryAsync(inputEpubPath, workDirectory, ct);
                var opfPath = await ReadOpfPathAsync(workDirectory, result, ct);

                if (string.IsNullOrWhiteSpace(opfPath)) return result;

                result.OpfPath = opfPath;
                var opfPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, opfPath);
                var opfDocument = await LoadXmlAsync(opfPhysicalPath, ct);

                var coverItem = FindCoverManifestItem(opfDocument, result);
                if (coverItem is null)
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "COVER_NOT_FOUND",
                        "Could not find a cover image to normalize.",
                        opfPath));

                    result.ErrorMessage = "Cover not found.";
                    return result;
                }

                var coverHref = coverItem.Attribute("href")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(coverHref))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "COVER_HREF_MISSING",
                        "The detected cover manifest item does not have an href.",
                        opfPath));

                    result.ErrorMessage = "Cover href missing.";
                    return result;
                }

                var opfDirectory = EpubPathHelper.GetArchiveDirectory(opfPath);
                var coverArchivePath = EpubPathHelper.CombineArchivePath(opfDirectory, coverHref);
                result.CoverArchivePath = coverArchivePath;
                var coverPhysicalPath = EpubFileSystem.GetPhysicalPath(workDirectory, coverArchivePath);

                if (!File.Exists(coverPhysicalPath))
                {
                    result.Diagnostics.Add(DiagnosticMessage.Error(
                        "COVER_FILE_MISSING",
                        $"The declared cover file '{coverArchivePath}' does not exist.",
                        coverArchivePath));

                    result.ErrorMessage = "Cover file missing.";
                    return result;
                }

                NormalizeCoverImage(coverPhysicalPath, options, result);
                if (result.HasErrors) return result;
                EnsureCoverDeclaration(opfDocument, coverItem, result);
                await SaveXmlAsync(opfDocument, opfPhysicalPath, ct);

                EpubArchiveWriter.RebuildFromDirectory(workDirectory, outputEpubPath, opfPath);

                result.Completed = true;
                result.Diagnostics.Add(DiagnosticMessage.Info(
                    "COVER_NORMALIZED",
                    $"Cover normalized to {options.TargetWidth}x{options.TargetHeight}.",
                    coverArchivePath));

                return result;
            }
            catch (OperationCanceledException)
            {
                result.Diagnostics.Add(DiagnosticMessage.Warning(
                    "COVER_NORMALIZATION_CANCELLED",
                    "Cover normalization was cancelled.",
                    inputEpubPath));

                result.ErrorMessage = "Cover normalization cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "COVER_NORMALIZATION_FAILED",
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

        private static void ValidateInput(string inputEpubPath, string outputEpubPath,
            EpubCoverNormalizationOptions options, EpubCoverNormalizationResult result)
        {
            if (string.IsNullOrWhiteSpace(inputEpubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_PATH_EMPTY",
                    "Input EPUB path is empty."));

                result.ErrorMessage = "Input path is empty.";
            }

            if (string.IsNullOrWhiteSpace(outputEpubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "OUTPUT_PATH_EMPTY",
                    "Output EPUB path is empty."));

                result.ErrorMessage = "Output path is empty.";
            }

            if (!File.Exists(inputEpubPath))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_FILE_NOT_FOUND",
                    "Input EPUB file does not exist.",
                    inputEpubPath));

                result.ErrorMessage = "Input file not found.";
            }

            if (Path.GetFullPath(inputEpubPath)
                .Equals(Path.GetFullPath(outputEpubPath), StringComparison.OrdinalIgnoreCase))
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INPUT_OUTPUT_SAME_PATH",
                    "Input and output paths must be different. ShelfForge does not modify EPUBs in place.",
                    inputEpubPath));

                result.ErrorMessage = "Input and output paths are the same.";
            }

            if (options.TargetWidth <= 0 || options.TargetHeight <= 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INVALID_COVER_SIZE",
                    "Target cover width and height must be greater than zero."));

                result.ErrorMessage = "Invalid cover size.";
            }

            if (options.JpegQuality is < 1 or > 100)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "INVALID_JPEG_QUALITY",
                    "JPEG quality must be between 1 and 100."));

                result.ErrorMessage = "Invalid JPEG quality.";
            }
        }

        private static async Task<string?> ReadOpfPathAsync(string workDirectory, EpubCoverNormalizationResult result, CancellationToken ct)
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

        private static XElement? FindCoverManifestItem(XDocument opfDocument, EpubCoverNormalizationResult result)
        {
            var manifestItems = opfDocument
                .Descendants()
                .Where(x => x.Name == OpfNamespace + "item" || x.Name.LocalName == "item")
                .ToList();

            if (manifestItems.Count == 0)
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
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

            if (epub3Cover is not null) return epub3Cover;
            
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

            var fallbackCover = manifestItems
                .Where(IsImageManifestItem)
                .FirstOrDefault(item =>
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
            if (string.IsNullOrWhiteSpace(mediaType)) return false;
            return mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        }

        private static void NormalizeCoverImage(string coverPhysicalPath, EpubCoverNormalizationOptions options, EpubCoverNormalizationResult result)
        {
            var extension = Path.GetExtension(coverPhysicalPath).ToLowerInvariant();
            if (extension is not ".jpg" and not ".jpeg" and not ".png")
            {
                result.Diagnostics.Add(DiagnosticMessage.Error(
                    "UNSUPPORTED_COVER_FORMAT",
                    "The first version of cover normalization only supports JPG and PNG covers.",
                    coverPhysicalPath));

                result.ErrorMessage = "Unsupported cover format.";
                return;
            }

            using var image = new MagickImage(coverPhysicalPath);

            result.OriginalWidth = image.Width;
            result.OriginalHeight = image.Height;

            image.AutoOrient();
            image.Resize(new MagickGeometry((uint)options.TargetWidth, (uint)options.TargetHeight)
            {
                FillArea = true
            });
            image.Crop((uint)options.TargetWidth, (uint)options.TargetHeight, Gravity.Center);

            image.ResetPage();
            image.Strip();

            if (extension is ".jpg" or ".jpeg")
            {
                image.Format = MagickFormat.Jpeg;
                image.Quality = (uint)options.JpegQuality;
            }
            else if (extension == ".png")
            {
                image.Format = MagickFormat.Png;
            }

            image.Write(coverPhysicalPath);

            result.NewWidth = image.Width;
            result.NewHeight = image.Height;
        }

        private static void EnsureCoverDeclaration(XDocument opfDocument, XElement coverItem, EpubCoverNormalizationResult result)
        {
            var package = opfDocument.Root;
            if (package is null) return;

            var version = package.Attribute("version")?.Value?.Trim();
            if (version?.StartsWith("3", StringComparison.OrdinalIgnoreCase) == true)
            {
                EnsureEpub3CoverImageProperty(coverItem);
                return;
            }

            if (version?.StartsWith("2", StringComparison.OrdinalIgnoreCase) == true)
            {
                EnsureEpub2CoverMeta(opfDocument, coverItem);
                return;
            }

            result.Diagnostics.Add(DiagnosticMessage.Warning(
                "OPF_VERSION_UNKNOWN",
                "Could not determine whether the EPUB uses OPF 2 or OPF 3, so cover declaration was not modified.",
                result.OpfPath));
        }

        private static void EnsureEpub3CoverImageProperty(XElement coverItem)
        {
            var propertiesValue = coverItem.Attribute("properties")?.Value ?? string.Empty;

            var properties = propertiesValue
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            if (!properties.Any(x => string.Equals(x, "cover-image", StringComparison.OrdinalIgnoreCase)))
                properties.Add("cover-image");

            coverItem.SetAttributeValue("properties", string.Join(' ', properties));
        }

        private static void EnsureEpub2CoverMeta(XDocument opfDocument, XElement coverItem)
        {
            var package = opfDocument.Root;
            if (package is null) return;
            var packageNamespace = package.Name.Namespace;

            var metadata = package
                .Elements()
                .FirstOrDefault(x => x.Name.LocalName == "metadata");

            if (metadata is null) return;
            
            var coverId = coverItem.Attribute("id")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(coverId))
            {
                coverId = "cover";
                coverItem.SetAttributeValue("id", coverId);
            }

            var coverMeta = metadata
                .Elements()
                .FirstOrDefault(x =>
                    x.Name.LocalName == "meta"
                    && string.Equals(x.Attribute("name")?.Value, "cover", StringComparison.OrdinalIgnoreCase));

            if (coverMeta is null)
            {
                metadata.Add(new XElement(
                    packageNamespace + "meta",
                    new XAttribute("name", "cover"),
                    new XAttribute("content", coverId)));

                return;
            }

            coverMeta.SetAttributeValue("content", coverId);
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
            var directory = Path.Combine(
                Path.GetTempPath(),
                "ShelfForge",
                Guid.NewGuid().ToString("N"));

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
