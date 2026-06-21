using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubSpineItemInfo
    {
        public required string IdRef { get; init; }
        public required string ArchivePath { get; init; }
        public required string MediaType { get; init; }
        public int Order { get; init; }
        public bool Linear { get; init; } = true;
    }
}
