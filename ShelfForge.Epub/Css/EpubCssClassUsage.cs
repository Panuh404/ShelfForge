using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssClassUsage
    {
        public required string ClassName { get; init; }
        public int XhtmlReferenceCount { get; set; }
        public int CssSelectorCount { get; set; }
        public EpubCssClassKind Kind { get; set; } = EpubCssClassKind.Unknown;
        public string? DeclarationPreview { get; set; }
        public bool IsCalibreClass => ClassName.Contains("calibre", StringComparison.OrdinalIgnoreCase);
        public bool IsDefinedInCss => CssSelectorCount > 0;
        public bool IsUsedInXhtml => XhtmlReferenceCount > 0;
    }
}
