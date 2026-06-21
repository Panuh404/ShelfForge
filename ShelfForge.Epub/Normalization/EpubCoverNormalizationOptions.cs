using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverNormalizationOptions
    {
        public int TargetWidth { get; init; } = 1600;
        public int TargetHeight { get; init; } = 2560;
        public int JpegQuality { get; init; } = 90;
    }
}
