using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Validation.EpubCheck
{
    public sealed class EpubCheckMessage
    {
        public string Severity { get; init; } = "INFO";
        public string? Code { get; init; }
        public string Message { get; init; } = string.Empty;
        public List<EpubCheckLocation> Locations { get; } = [];
        public string DisplayLocation => Locations.FirstOrDefault()?.ToString() ?? string.Empty;

        public bool IsError =>
            Severity.Equals("FATAL", StringComparison.OrdinalIgnoreCase)
            || Severity.Equals("ERROR", StringComparison.OrdinalIgnoreCase)
            || Severity.Equals("USAGE", StringComparison.OrdinalIgnoreCase);

        public bool IsWarning => Severity.Equals("WARNING", StringComparison.OrdinalIgnoreCase);
    }
}
