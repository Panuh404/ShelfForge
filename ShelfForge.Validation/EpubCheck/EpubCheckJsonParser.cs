using System.Text.Json;

namespace ShelfForge.Validation.EpubCheck
{
    internal static class EpubCheckJsonParser
    {
        public static void ApplyJsonReport(EpubCheckResult result, string jsonReportPath)
        {
            if (!File.Exists(jsonReportPath)) return;

            using var stream = File.OpenRead(jsonReportPath);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;

            if (TryGetProperty(root, "checker", out var checker))
            {
                result.DeclaredErrorCount =
                    ReadInt(checker, "nFatal", "fatal", "fatalCount")
                    + ReadInt(checker, "nError", "errors", "errorCount");

                result.DeclaredWarningCount =
                    ReadInt(checker, "nWarning", "warnings", "warningCount");
            }

            if (!TryGetProperty(root, "messages", out var messages) || messages.ValueKind != JsonValueKind.Array)
                return;

            foreach (var messageElement in messages.EnumerateArray())
            {
                var message = new EpubCheckMessage
                {
                    Severity = ReadString(messageElement, "severity", "type") ?? "INFO",
                    Code = ReadString(messageElement, "ID", "id", "code", "messageId"),
                    Message = ReadString(messageElement, "message", "text", "description") ?? string.Empty
                };

                if (TryGetProperty(messageElement, "locations", out var locations) && locations.ValueKind == JsonValueKind.Array)
                {
                    foreach (var locationElement in locations.EnumerateArray()) 
                        message.Locations.Add(ReadLocation(locationElement));
                }
                else if (TryGetProperty(messageElement, "location", out var location) && location.ValueKind == JsonValueKind.Object)
                {
                    message.Locations.Add(ReadLocation(location));
                }
                else
                {
                    var path = ReadString(messageElement, "path", "file", "resource");
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        message.Locations.Add(new EpubCheckLocation
                        {
                            Path = path,
                            Line = ReadNullableInt(messageElement, "line", "lineNumber"),
                            Column = ReadNullableInt(messageElement, "column", "columnNumber")
                        });
                    }
                }

                result.Messages.Add(message);
            }
        }

        private static EpubCheckLocation ReadLocation(JsonElement element)
        {
            return new EpubCheckLocation
            {
                Path = ReadString(element, "path", "file", "resource", "uri"),
                Line = ReadNullableInt(element, "line", "lineNumber"),
                Column = ReadNullableInt(element, "column", "columnNumber")
            };
        }

        private static string? ReadString(JsonElement element, params string[] names)
        {
            foreach (var name in names)
            {
                if (!TryGetProperty(element, name, out var property)) continue;
                if (property.ValueKind == JsonValueKind.String) return property.GetString();
                if (property.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) return property.ToString();
            }
            return null;
        }

        private static int ReadInt(JsonElement element, params string[] names)
        {
            return ReadNullableInt(element, names) ?? 0;
        }

        private static int? ReadNullableInt(JsonElement element, params string[] names)
        {
            foreach (var name in names)
            {
                if (!TryGetProperty(element, name, out var property)) continue;
                if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out var number)) return number;
                if (property.ValueKind == JsonValueKind.String && int.TryParse(property.GetString(), out number)) return number;
            }
            return null;
        }

        private static bool TryGetProperty(JsonElement element, string name, out JsonElement property)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                property = default;
                return false;
            }

            foreach (var current in element.EnumerateObject())
            {
                if (string.Equals(current.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    property = current.Value;
                    return true;
                }
            }

            property = default;
            return false;
        }
    }
}
