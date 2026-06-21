using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Navigation
{
    public sealed class EpubNavigationNormalizationOptions
    {
        public bool NormalizeLabels { get; init; } = true;
        public bool NormalizePlayOrder { get; init; } = true;
        public bool EnsureNavPointIds { get; init; } = true;
        public bool RemoveDuplicateTargets { get; init; }
        public bool RemoveMissingTargets { get; init; }
    }
}
