namespace ShelfForge.Validation.EpubCheck
{
    public sealed class EpubCheckOptions
    {
        public string EpubCheckPath { get; init; } = EpubCheckTool.BundledJarPath;
        public string JavaPath { get; init; } = "java";
        public bool FailOnWarnings { get; init; }
    }
}