namespace ShelfForge.Epub.Internal
{
    internal static class EpubPathHelper
    {
        public static string NormalizeArchivePath(string path)
        {
            var normalized = path
                .Replace('\\', '/')
                .Trim()
                .TrimStart('/');

            if (string.IsNullOrWhiteSpace(normalized))
                return string.Empty;

            var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var stack = new List<string>();

            foreach (var part in parts)
            {
                if (part == ".") continue;
                if (part == "..")
                {
                    if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                    continue;
                }

                stack.Add(part);
            }

            return string.Join('/', stack);
        }

        public static string CombineArchivePath(string baseDirectory, string relativePath)
        {
            baseDirectory = NormalizeArchivePath(baseDirectory);
            relativePath = relativePath
                .Replace('\\', '/')
                .Trim()
                .TrimStart('/');

            if (string.IsNullOrWhiteSpace(baseDirectory)) return NormalizeArchivePath(relativePath);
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

        public static string GetRelativeArchivePath(string fromArchiveDirectory, string toArchivePath)
        {
            fromArchiveDirectory = NormalizeArchivePath(fromArchiveDirectory);
            toArchivePath = NormalizeArchivePath(toArchivePath);

            var fromParts = string.IsNullOrWhiteSpace(fromArchiveDirectory)
                ? []
                : fromArchiveDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries);

            var toParts = toArchivePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var commonLength = 0;

            while (commonLength < fromParts.Length
                   && commonLength < toParts.Length
                   && string.Equals(
                       fromParts[commonLength],
                       toParts[commonLength],
                       StringComparison.OrdinalIgnoreCase))
            {
                commonLength++;
            }

            var upLevels = fromParts.Length - commonLength;

            var relativeParts = Enumerable
                .Repeat("..", upLevels)
                .Concat(toParts.Skip(commonLength))
                .ToArray();

            if (relativeParts.Length == 0) return Path.GetFileName(toArchivePath);
            return string.Join('/', relativeParts);
        }
    }
}