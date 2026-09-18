using System.IO.Compression;
using System.Text;
using ShelfForge.Epub.Navigation;

namespace ShelfForge.Tests.Navigation
{
    public sealed class EpubNavigationAnalyzerTests
    {
        [Fact]
        public async Task AnalyzeAsync_NonXhtmlSpineTarget_IsNotReportedOutsideSpine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ShelfForge.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);

            try
            {
                var epubPath = Path.Combine(directory, "svg-spine.epub");

                CreateEpub(epubPath);

                var result = await new EpubNavigationAnalyzer().AnalyzeAsync(epubPath);

                Assert.True(result.Completed);
                Assert.False(result.HasErrors);

                Assert.Equal(1, result.SpineItemCount);
                Assert.Equal(0, result.SpineContentDocumentCount);

                var entry = Assert.Single(result.Entries);

                Assert.True(entry.TargetExists);
                Assert.True(entry.TargetInSpine);

                Assert.Equal(0, result.NavigationEntriesOutsideSpineCount);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task AnalyzeAsync_DualNavigation_ReportsTargetAndLabelDifferences()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ShelfForge.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);

            try
            {
                var epubPath = Path.Combine(directory, "dual-navigation.epub");
                CreateDualNavigationEpub(epubPath);

                var result = await new EpubNavigationAnalyzer().AnalyzeAsync(epubPath);

                Assert.True(result.Completed);
                Assert.False(result.HasErrors);

                Assert.True(result.NavDocumentAnalyzed);
                Assert.True(result.NcxAnalyzed);
                Assert.True(result.DualNavigationCompared);

                Assert.Equal(1, result.SharedNavigationTargetCount);
                Assert.Equal(1, result.NavOnlyNavigationTargetCount);
                Assert.Equal(1, result.NcxOnlyNavigationTargetCount);
                Assert.Equal(1, result.SharedNavigationLabelMismatchCount);

                Assert.Equal(3, result.DualNavigationDifferenceCount);

                Assert.True(result.NavigationSourcesDiffer);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        
        private static void CreateEpub(string path)
        {
            using var stream = File.Create(path);

            using var archive = new ZipArchive(
                stream,
                ZipArchiveMode.Create);

            WriteEntry(
                archive,
                "mimetype",
                "application/epub+zip",
                CompressionLevel.NoCompression);

            WriteEntry(
                archive,
                "META-INF/container.xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <container version="1.0"
                           xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                  <rootfiles>
                    <rootfile full-path="OEBPS/content.opf"
                              media-type="application/oebps-package+xml"/>
                  </rootfiles>
                </container>
                """);

            WriteEntry(
                archive,
                "OEBPS/content.opf",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <package xmlns="http://www.idpf.org/2007/opf"
                         version="3.0"
                         unique-identifier="book-id">

                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                    <dc:identifier id="book-id">urn:uuid:test</dc:identifier>
                    <dc:title>SVG Spine Test</dc:title>
                    <dc:language>en</dc:language>
                  </metadata>

                  <manifest>
                    <item id="nav"
                          href="nav.xhtml"
                          media-type="application/xhtml+xml"
                          properties="nav"/>

                    <item id="page"
                          href="page.svg"
                          media-type="image/svg+xml"/>
                  </manifest>

                  <spine>
                    <itemref idref="page"/>
                  </spine>
                </package>
                """);

            WriteEntry(
                archive,
                "OEBPS/nav.xhtml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml"
                      xmlns:epub="http://www.idpf.org/2007/ops">
                  <head>
                    <title>Navigation</title>
                  </head>
                  <body>
                    <nav epub:type="toc">
                      <ol>
                        <li>
                          <a href="page.svg">Page</a>
                        </li>
                      </ol>
                    </nav>
                  </body>
                </html>
                """);

            WriteEntry(
                archive,
                "OEBPS/page.svg",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <svg xmlns="http://www.w3.org/2000/svg"
                     width="100"
                     height="100">
                  <rect width="100"
                        height="100"/>
                </svg>
                """);
        }

        private static void WriteEntry(ZipArchive archive, string path, string content,
            CompressionLevel compressionLevel = CompressionLevel.Optimal)
        {
            var entry = archive.CreateEntry(path, compressionLevel);
            using var stream = entry.Open();
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(content);
        }
        
        private static void CreateDualNavigationEpub(string path)
        {
            using var stream = File.Create(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

            WriteEntry(
                archive,
                "mimetype",
                "application/epub+zip",
                CompressionLevel.NoCompression);

            WriteEntry(
                archive,
                "META-INF/container.xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <container version="1.0"
                           xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                  <rootfiles>
                    <rootfile full-path="OEBPS/content.opf"
                              media-type="application/oebps-package+xml"/>
                  </rootfiles>
                </container>
                """);

            WriteEntry(
                archive,
                "OEBPS/content.opf",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <package xmlns="http://www.idpf.org/2007/opf"
                         version="3.0"
                         unique-identifier="book-id">

                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                    <dc:identifier id="book-id">urn:uuid:dual-nav-test</dc:identifier>
                    <dc:title>Dual Navigation Test</dc:title>
                    <dc:language>en</dc:language>
                  </metadata>

                  <manifest>
                    <item id="nav"
                          href="nav.xhtml"
                          media-type="application/xhtml+xml"
                          properties="nav"/>

                    <item id="ncx"
                          href="toc.ncx"
                          media-type="application/x-dtbncx+xml"/>

                    <item id="chapter1"
                          href="chapter1.xhtml"
                          media-type="application/xhtml+xml"/>

                    <item id="chapter2"
                          href="chapter2.xhtml"
                          media-type="application/xhtml+xml"/>

                    <item id="chapter3"
                          href="chapter3.xhtml"
                          media-type="application/xhtml+xml"/>
                  </manifest>

                  <spine toc="ncx">
                    <itemref idref="chapter1"/>
                    <itemref idref="chapter2"/>
                    <itemref idref="chapter3"/>
                  </spine>
                </package>
                """);

            WriteEntry(
                archive,
                "OEBPS/nav.xhtml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml"
                      xmlns:epub="http://www.idpf.org/2007/ops">
                  <head>
                    <title>Navigation</title>
                  </head>
                  <body>
                    <nav epub:type="toc">
                      <ol>
                        <li>
                          <a href="chapter1.xhtml">Chapter 1</a>
                        </li>
                        <li>
                          <a href="chapter1.xhtml">Chapter One</a>
                        </li>
                        <li>
                          <a href="chapter2.xhtml">Chapter Two</a>
                        </li>
                      </ol>
                    </nav>
                  </body>
                </html>
                """);

            WriteEntry(
                archive,
                "OEBPS/toc.ncx",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/"
                     version="2005-1">

                  <head>
                    <meta name="dtb:uid"
                          content="urn:uuid:dual-nav-test"/>
                  </head>

                  <docTitle>
                    <text>Dual Navigation Test</text>
                  </docTitle>

                  <navMap>
                    <navPoint id="navpoint-1"
                              playOrder="1">
                      <navLabel>
                        <text>Chapter 1</text>
                      </navLabel>
                      <content src="chapter1.xhtml"/>
                    </navPoint>

                    <navPoint id="navpoint-2"
                              playOrder="2">
                      <navLabel>
                        <text>Chapter Three</text>
                      </navLabel>
                      <content src="chapter3.xhtml"/>
                    </navPoint>
                  </navMap>
                </ncx>
                """);

            foreach (var chapter in new[]
            {
                "chapter1.xhtml",
                "chapter2.xhtml",
                "chapter3.xhtml"
            })
            {
                WriteEntry(
                    archive,
                    $"OEBPS/{chapter}",
                    """
                    <?xml version="1.0" encoding="UTF-8"?>
                    <html xmlns="http://www.w3.org/1999/xhtml">
                      <head>
                        <title>Chapter</title>
                      </head>
                      <body>
                        <p>Test.</p>
                      </body>
                    </html>
                    """);
            }
        }
    }
}