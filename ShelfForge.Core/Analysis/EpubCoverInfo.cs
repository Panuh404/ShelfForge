using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Core.Analysis
{
    public sealed class EpubCoverInfo
    {
        public string? Id { get; set; }
        public string? Href { get; set; }
        public string? ArchivePath { get; set; }
        public string? MediaType { get; set; }
        public uint? Width { get; set; }
        public uint? Height { get; set; }
        public bool Exists { get; set; }
        public bool IsReadableImage { get; set; }
    }
}
