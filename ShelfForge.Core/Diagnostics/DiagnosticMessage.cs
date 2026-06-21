using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Core.Diagnostics
{
    public sealed class DiagnosticMessage
    {
        public required DiagnosticSeverity Severity { get; init; }
        public required string Code { get; init; }
        public required string Message { get; init; }
        public string? Location { get; init; }

        public static DiagnosticMessage Info(string code, string message, string? location = null)
        {
            return new DiagnosticMessage
            {
                Severity = DiagnosticSeverity.Info,
                Code = code,
                Message = message,
                Location = location
            };
        }

        public static DiagnosticMessage Warning(string code, string message, string? location = null)
        {
            return new DiagnosticMessage
            {
                Severity = DiagnosticSeverity.Warning,
                Code = code,
                Message = message,
                Location = location
            };
        }

        public static DiagnosticMessage Error(string code, string message, string? location = null)
        {
            return new DiagnosticMessage
            {
                Severity = DiagnosticSeverity.Error,
                Code = code,
                Message = message,
                Location = location
            };
        }

        public override string ToString()
        {
            if (string.IsNullOrWhiteSpace(Location))
                return $"[{Severity}] {Code}: {Message}";

            return $"[{Severity}] {Code}: {Message} ({Location})";
        }
    }
}
