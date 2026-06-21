using System;
using System.Collections.Generic;
using System.Text;

namespace ShelfForge.Epub.Css
{
    internal static class ShelfForgeStandardStylesheet
    {
        public const string Content = """
                                      /*
                                       * ShelfForge Standard EPUB Stylesheet
                                       *
                                       * This stylesheet is intentionally conservative.
                                       * It is appended after existing EPUB stylesheets and does not remove original classes.
                                       */

                                      html {
                                          margin: 0;
                                          padding: 0;
                                      }

                                      body {
                                          margin: 0 5%;
                                          padding: 0;
                                          line-height: 1.45;
                                          text-align: justify;
                                          widows: 2;
                                          orphans: 2;
                                      }

                                      p {
                                          margin: 0;
                                          text-indent: 1em;
                                      }

                                      p:first-child,
                                      h1 + p,
                                      h2 + p,
                                      h3 + p,
                                      h4 + p,
                                      h5 + p,
                                      h6 + p {
                                          text-indent: 0;
                                      }

                                      h1,
                                      h2,
                                      h3,
                                      h4,
                                      h5,
                                      h6 {
                                          text-align: center;
                                          line-height: 1.25;
                                          margin: 2em 0 1em;
                                          text-indent: 0;
                                          font-weight: bold;
                                      }

                                      h1 {
                                          font-size: 1.6em;
                                      }

                                      h2 {
                                          font-size: 1.35em;
                                      }

                                      h3 {
                                          font-size: 1.2em;
                                      }

                                      blockquote {
                                          margin: 1em 2em;
                                      }

                                      img,
                                      svg {
                                          max-width: 100%;
                                          height: auto;
                                      }

                                      a {
                                          text-decoration: none;
                                      }

                                      .italic {
                                          font-style: italic;
                                      }

                                      .bold {
                                          font-weight: bold;
                                      }

                                      .underline {
                                          text-decoration: underline;
                                      }

                                      .mbppagebreak {
                                          page-break-before: always;
                                          break-before: page;
                                      }
                                      """;
    }
}
