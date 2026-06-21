using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Validation.EpubCheck
{
    public sealed class EpubCheckLocation
    {
        public string? Path { get; init; }
        public int? Line { get; init; }
        public int? Column { get; init; }

        public override string ToString()
        {
            if (string.IsNullOrWhiteSpace(Path)) return string.Empty;
            if (Line is null or <= 0) return Path;
            if (Column is null or <= 0) return $"{Path}:{Line}";
            return $"{Path}:{Line}:{Column}";
        }
    }
}
