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
        public string DefaultImageAltText { get; init; } = string.Empty;
    }
}
