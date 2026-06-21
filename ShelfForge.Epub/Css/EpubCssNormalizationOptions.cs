using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Css
{
    public sealed class EpubCssNormalizationOptions
    {
        public string StylesheetHref { get; init; } = "Styles/shelfforge.css";
        public bool PreserveExistingStylesheets { get; init; } = true;
        public bool InjectAfterExistingStylesheets { get; init; } = true;
    }
}
