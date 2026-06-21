using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Validation.EpubCheck
{
    public sealed class EpubCheckOptions
    {
        public string EpubCheckPath { get; init; } = "epubcheck";
        public string JavaPath { get; init; } = "java";
        public bool FailOnWarnings { get; init; }
    }
}