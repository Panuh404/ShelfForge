using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssResourceInfo
    {
        public required string ArchivePath { get; init; }
        public long SizeBytes { get; init; }
        public int SelectorCount { get; set; }
        public int ClassSelectorCount { get; set; }
    }
}
