namespace ShelfForge.Validation.EpubCheck;

public static class EpubCheckTool
{
    public const string Version = "5.3.0";

    public static string BundledDirectoryPath => Path.Combine(AppContext.BaseDirectory, "Tools", "EPUBCheck");
    public static string BundledJarPath => Path.Combine(BundledDirectoryPath, "epubcheck.jar");
}