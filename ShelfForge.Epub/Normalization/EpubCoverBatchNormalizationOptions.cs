using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverBatchNormalizationOptions
    {
        public EpubCoverNormalizationOptions CoverOptions { get; init; } = new();
        public bool Recursive { get; init; } = true;
        public bool Overwrite { get; init; }
        public bool PreserveDirectoryStructure { get; init; } = true;
    }
}
