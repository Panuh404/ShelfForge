using ShelfForge.Core.Diagnostics;
using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Repair
{
    public sealed class EpubXhtmlRepairResult
    {
        public required string InputPath { get; init; }
        public required string OutputPath { get; init; }
        public bool Completed { get; set; }
        public string? ErrorMessage { get; set; }
        public string? OpfPath { get; set; }
        public string? EpubVersion { get; set; }
        public int DuplicateIdFixedCount { get; set; }
        public int EpubTypeAttributeRemovedCount { get; set; }
        public int OpfSvgPropertyFixedCount { get; set; }
        public int InvalidOpfRoleRefinementRemovedCount { get; set; }
        public int OpfPageProgressionDirectionRemovedCount { get; set; }
        public int OrphanedOpfMetaRefinementRemovedCount { get; set; }
        public int UnsupportedEpub2ElementReplacedCount { get; set; }
        public int UnsupportedEpub2AttributeRemovedCount { get; set; }
        public int OpfFragmentReferenceFixedCount { get; set; }
        public int XhtmlFragmentReferenceFixedCount { get; set; }
        public int InvalidXmlIdFixedCount { get; set; }
        public int BrokenStylesheetLinkRemovedCount { get; set; }
        public int InvalidHrefFixedCount { get; set; }
        public int XhtmlResourceCount { get; set; }
        public int ParsedXhtmlCount { get; set; }
        public int UpdatedXhtmlCount { get; set; }
        public int MissingAltFixedCount { get; set; }
        public int BlockquoteFixedCount { get; set; }
        public int EmptyNavigationAnchorFixedCount { get; set; }
        public List<DiagnosticMessage> Diagnostics { get; } = [];
        public bool HasErrors => Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error);
        public bool IsSuccessful => Completed && !HasErrors;
    }
}
