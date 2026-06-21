using System.IO.Compression;

namespace ShelfForge.Epub.Internal
{
    internal static class EpubFileSystem
    {
        public static async Task ExtractToDirectoryAsync(string epubPath, string targetDirectory, CancellationToken ct = default)
        {
            Directory.CreateDirectory(targetDirectory);

            await using var fileStream = File.OpenRead(epubPath);
            using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read, leaveOpen: false);

            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.FullName)) continue;
                if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;

                var archivePath = EpubPathHelper.NormalizeArchivePath(entry.FullName);
                var destinationPath = GetPhysicalPath(targetDirectory, archivePath);
                var destinationDirectory = Path.GetDirectoryName(destinationPath);

                if (!string.IsNullOrWhiteSpace(destinationDirectory))
                    Directory.CreateDirectory(destinationDirectory);

                await using var entryStream = entry.Open();
                await using var outputStream = File.Create(destinationPath);

                await entryStream.CopyToAsync(outputStream, ct);
            }
        }

        public static string GetPhysicalPath(string rootDirectory, string archivePath)
        {
            archivePath = EpubPathHelper.NormalizeArchivePath(archivePath);

            var segments = archivePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var pathParts = new string[segments.Length + 1];
            pathParts[0] = rootDirectory;
            Array.Copy(segments, 0, pathParts, 1, segments.Length);

            var combinedPath = Path.Combine(pathParts);
            var fullRoot = Path
                .GetFullPath(rootDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            var fullPath = Path.GetFullPath(combinedPath);

            if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Unsafe EPUB archive path detected: '{archivePath}'.");
            }

            return fullPath;
        }

    }
}
