using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Repair
{
    public sealed class EpubXhtmlRepairOptions
    {
        public bool AddMissingImageAlt { get; init; } = true;
        public bool RepairBlockquoteInlineContent { get; init; } = true;
        public bool RepairEmptyNavigationAnchors { get; init; } = true;
        public bool RepairDuplicateIds { get; init; } = true;
        public bool RemoveEpubTypeFromEpub2Xhtml { get; init; } = true;
        public bool RepairOpfSvgManifestProperties { get; init; } = true;
        public bool RemoveInvalidOpfRoleRefinements { get; init; } = true;
        public bool RemoveUnsupportedOpfPageProgressionDirection { get; init; } = true;
        public bool RemoveOrphanedOpfMetaRefinements { get; init; } = true;
        public bool ReplaceUnsupportedEpub2Elements { get; init; } = true;
        public bool RemoveUnsupportedEpub2Attributes { get; init; } = true;
        public bool RemoveBrokenStylesheetLinks { get; init; } = true;
        public bool RepairInvalidHrefAttributes { get; init; } = true;
        public bool RepairInvalidXmlIds { get; init; } = true;
        public bool RepairOpfFragmentReferences { get; init; } = true;
        public bool RepairXhtmlFragmentReferences { get; init; } = true;
        public string DefaultImageAltText { get; init; } = string.Empty;
    }
}
