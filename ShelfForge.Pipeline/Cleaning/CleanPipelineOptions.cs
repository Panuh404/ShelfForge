using ShelfForge.Validation.EpubCheck;

namespace ShelfForge.Pipeline.Cleaning;

public sealed class CleanPipelineOptions
{
    public required string InputPath { get; set; }
    public required string OutputPath { get; set; }
    
    public bool NormalizeCover { get; init; } = true;
    public bool NormalizeCss { get; init; } = true;
    public bool RepairXhtml { get; init; } = true;
    public bool NormalizeNavigation { get; init; } = true;
    public bool ValidateOutput { get; init; } = true;
    
    public string EpubCheckPath { get; init; } = EpubCheckTool.BundledJarPath;
    public string JavaPath { get; init; } = "java";
    public bool FailOnWarnings { get; init; }
    
    public int CoverWidth { get; init; } = 1600;
    public int CoverHeight { get; init; } = 2560;
    public int CoverJpegQuality { get; init; } = 90;

    public string CssHref { get; init; } = "Styles/shelfforge.css";
    public bool InjectCssBefore { get; init; }
    
    public bool AddMissingImageAlt { get; init; } = true;
    public bool RepairBlockquoteInlineContent { get; init; } = true;
    public bool RepairEmptyNavigationAnchors { get; init; } = true;
    public bool RepairDuplicateIds { get; init; } = true;
    public bool RemoveEpubTypeFromEpub2Xhtml { get; init; } = true;
    public bool RepairOpfSvgManifestProperties { get; init; } = true;
    public bool RemoveInvalidOpfRoleRefinements { get; init; } = true;
    public bool RemoveOrphanedOpfMetaRefinements { get; init; } = true;
    public bool RemoveUnsupportedOpfPageProgressionDirection { get; init; } = true;
    public bool ReplaceUnsupportedEpub2Elements { get; init; } = true;
    public bool RemoveUnsupportedEpub2Attributes { get; init; } = true;
    public bool RemoveBrokenStylesheetLinks { get; init; } = true;
    public bool RepairInvalidHrefAttributes { get; init; } = true;
    public bool RepairInvalidXmlIds { get; init; } = true;
    public bool RepairOpfFragmentReferences { get; init; } = true;
    public bool RepairXhtmlFragmentReferences { get; init; } = true;
    public string DefaultImageAltText { get; init; } = string.Empty;

    public bool NormalizeNavigationLabels { get; init; } = true;
    public bool NormalizeNavigationPlayOrder { get; init; } = true;
    public bool EnsureNavigationPointIds { get; init; } = true;
    public bool RemoveDuplicateNavigationTargets { get; init; }
    public bool RemoveMissingNavigationTargets { get; init; }
}