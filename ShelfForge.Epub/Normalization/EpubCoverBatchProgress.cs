using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Normalization
{
    public sealed class EpubCoverBatchProgress
    {
        public int CurrentIndex { get; init; }
        public int TotalCount { get; init; }
        public string? CurrentInputPath { get; init; }
        public string? CurrentOutputPath { get; init; }
        public double Percent => TotalCount <= 0 ? 0 : CurrentIndex * 100.0 / TotalCount;
    }
}
