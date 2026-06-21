namespace ShelfForge.Epub.Internal
{
    internal static class EpubPathHelper
    {
        public static string NormalizeArchivePath(string path)
        {
            return path
                .Replace('\\', '/')
                .TrimStart('/');
        }

        public static string CombineArchivePath(string baseDirectory, string relativePath)
        {
            baseDirectory = NormalizeArchivePath(baseDirectory);
            relativePath = NormalizeArchivePath(relativePath);

            if (string.IsNullOrWhiteSpace(baseDirectory)) return relativePath;
            if (string.IsNullOrWhiteSpace(relativePath)) return baseDirectory;

            return NormalizeArchivePath($"{baseDirectory}/{relativePath}");
        }

        public static string GetArchiveDirectory(string archivePath)
        {
            archivePath = NormalizeArchivePath(archivePath);
            var lastSlashIndex = archivePath.LastIndexOf('/');
            if (lastSlashIndex < 0) return string.Empty;
            return archivePath[..lastSlashIndex];
        }
    }
}