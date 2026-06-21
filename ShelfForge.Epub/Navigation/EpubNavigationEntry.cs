using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubNavigationEntry
    {
        public EpubNavigationSource Source { get; init; }
        public required string SourcePath { get; init; }
        public required string Label { get; init; }
        public required string TargetHref { get; init; }
        public required string TargetArchivePath { get; init; }
        public required string TargetWithFragment { get; init; }
        public int Depth { get; init; }
        public bool TargetExists { get; set; }
        public bool TargetInSpine { get; set; }
    }
}
