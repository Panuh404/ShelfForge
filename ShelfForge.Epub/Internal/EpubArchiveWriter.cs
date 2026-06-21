using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;

namespace ShelfForge.Epub.Internal
{
    internal static class EpubArchiveWriter
    {
        private const string RequiredMimeType = "application/epub+zip";

        public static void RebuildFromDirectory(string sourceDirectory, string outputEpubPath, string? opfArchivePath = null)
        {
            var outputDirectory = Path.GetDirectoryName(outputEpubPath);

            if (!string.IsNullOrWhiteSpace(outputDirectory)) Directory.CreateDirectory(outputDirectory);
            if (File.Exists(outputEpubPath)) File.Delete(outputEpubPath);

            using var fileStream = File.Create(outputEpubPath);
            using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create);

            AddMimeTypeEntry(archive);

            var files = Directory
                .EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories)
                .OrderBy(file => GetEntryPriority(sourceDirectory, file, opfArchivePath))
                .ThenBy(file => GetArchivePath(sourceDirectory, file), StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var file in files)
            {
                var archivePath = GetArchivePath(sourceDirectory, file);
                if (string.Equals(archivePath, "mimetype", StringComparison.Ordinal)) continue;
                archive.CreateEntryFromFile(file, archivePath, CompressionLevel.Optimal);
            }
        }

        private static void AddMimeTypeEntry(ZipArchive archive)
        {
            var entry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using var stream = entry.Open();
            var bytes = Encoding.ASCII.GetBytes(RequiredMimeType);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static int GetEntryPriority(string sourceDirectory, string filePath, string? opfArchivePath) 
        {
            var archivePath = GetArchivePath(sourceDirectory, filePath);
            if (string.Equals(archivePath, "mimetype", StringComparison.Ordinal)) return 0;
            if (string.Equals(archivePath, "META-INF/container.xml", StringComparison.OrdinalIgnoreCase)) return 1;
            if (!string.IsNullOrWhiteSpace(opfArchivePath) 
                && string.Equals(archivePath, opfArchivePath, StringComparison.OrdinalIgnoreCase))
                return 2;

            return 3;
        }

        private static string GetArchivePath(string sourceDirectory, string filePath)
        {
            return Path
                .GetRelativePath(sourceDirectory, filePath)
                .Replace('\\', '/');
        }
    }
}
