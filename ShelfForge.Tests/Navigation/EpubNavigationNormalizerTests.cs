using System.IO.Compression;
using System.Text;
using ShelfForge.Epub.Navigation;

namespace ShelfForge.Tests.Navigation
{
    public sealed class EpubNavigationNormalizerTests
    {
        [Fact]
        public async Task NormalizeAsync_Epub3NavOnly_ProcessesNavDocument()
        {
            var directory = CreateTemporaryDirectory();
            try
            {
                var inputPath = Path.Combine(directory, "input.epub");
                var outputPath = Path.Combine(directory, "output.epub");

                CreateEpub3(inputPath, includeNcx: false);

                var result = await new EpubNavigationNormalizer()
                    .NormalizeAsync(inputPath, outputPath);

                Assert.True(result.IsSuccessful);
                Assert.True(result.Completed);

                Assert.Equal("3.0", result.EpubVersion);
                Assert.Equal("OEBPS/nav.xhtml", result.NavDocumentPath);
                Assert.Null(result.NcxPath);

                Assert.Equal(1, result.NavDocumentEntryCount);
                Assert.Equal(0, result.NavPointCount);
                Assert.Equal(1, result.NavigationEntryCount);

                Assert.True(result.NavDocumentUpdated);
                Assert.False(result.NcxUpdated);

                Assert.True(File.Exists(outputPath));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task NormalizeAsync_Epub3WithNcx_ProcessesBothNavigationSources()
        {
            var directory = CreateTemporaryDirectory();

            try
            {
                var inputPath = Path.Combine(directory, "input.epub");
                var outputPath = Path.Combine(directory, "output.epub");

                CreateEpub3(inputPath, includeNcx: true);

                var result = await new EpubNavigationNormalizer()
                    .NormalizeAsync(inputPath, outputPath);

                Assert.True(result.IsSuccessful);
                Assert.True(result.Completed);

                Assert.Equal("3.0", result.EpubVersion);
                Assert.Equal("OEBPS/nav.xhtml", result.NavDocumentPath);
                Assert.Equal("OEBPS/toc.ncx", result.NcxPath);

                Assert.Equal(1, result.NavDocumentEntryCount);
                Assert.Equal(1, result.NavPointCount);
                Assert.Equal(2, result.NavigationEntryCount);

                Assert.True(result.NavDocumentUpdated);
                Assert.True(result.NcxUpdated);

                Assert.True(File.Exists(outputPath));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task NormalizeAsync_Epub2_ProcessesNcxOnly()
        {
            var directory = CreateTemporaryDirectory();

            try
            {
                var inputPath = Path.Combine(directory, "input.epub");
                var outputPath = Path.Combine(directory, "output.epub");

                CreateEpub2(inputPath);

                var result = await new EpubNavigationNormalizer()
                    .NormalizeAsync(inputPath, outputPath);

                Assert.True(result.IsSuccessful);
                Assert.True(result.Completed);

                Assert.Equal("2.0", result.EpubVersion);
                Assert.Null(result.NavDocumentPath);
                Assert.Equal("OEBPS/toc.ncx", result.NcxPath);

                Assert.Equal(0, result.NavDocumentEntryCount);
                Assert.Equal(1, result.NavPointCount);
                Assert.Equal(1, result.NavigationEntryCount);

                Assert.False(result.NavDocumentUpdated);
                Assert.True(result.NcxUpdated);

                Assert.True(File.Exists(outputPath));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private static string CreateTemporaryDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), "ShelfForge.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void CreateEpub3(string path, bool includeNcx)
        {
            var manifestNcx = includeNcx
                ? """
                  <item id="ncx"
                        href="toc.ncx"
                        media-type="application/x-dtbncx+xml"/>
                  """
                : string.Empty;

            var spineToc = includeNcx
                ? """ toc="ncx" """
                : string.Empty;

            var opf = $"""
                       <?xml version="1.0" encoding="UTF-8"?>
                       <package xmlns="http://www.idpf.org/2007/opf"
                                version="3.0"
                                unique-identifier="book-id">
                         <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                           <dc:identifier id="book-id">urn:uuid:shelfforge-test</dc:identifier>
                           <dc:title>ShelfForge Test</dc:title>
                           <dc:language>en</dc:language>
                         </metadata>

                         <manifest>
                           <item id="nav"
                                 href="nav.xhtml"
                                 media-type="application/xhtml+xml"
                                 properties="nav"/>

                           <item id="chapter1"
                                 href="chapter1.xhtml"
                                 media-type="application/xhtml+xml"/>

                           {manifestNcx}
                         </manifest>

                         <spine{spineToc}>
                           <itemref idref="chapter1"/>
                         </spine>
                       </package>
                       """;

            var nav = """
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
                                <a href="chapter1.xhtml">  Chapter   1  </a>
                              </li>
                            </ol>
                          </nav>
                        </body>
                      </html>
                      """;

            CreateArchive(path, opf, nav, includeNcx ? CreateNcx() : null);
        }

        private static void CreateEpub2(string path)
        {
            var opf = """
                      <?xml version="1.0" encoding="UTF-8"?>
                      <package xmlns="http://www.idpf.org/2007/opf"
                               version="2.0"
                               unique-identifier="book-id">
                        <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                          <dc:identifier id="book-id">urn:uuid:shelfforge-test</dc:identifier>
                          <dc:title>ShelfForge Test</dc:title>
                          <dc:language>en</dc:language>
                        </metadata>

                        <manifest>
                          <item id="ncx"
                                href="toc.ncx"
                                media-type="application/x-dtbncx+xml"/>

                          <item id="chapter1"
                                href="chapter1.xhtml"
                                media-type="application/xhtml+xml"/>
                        </manifest>

                        <spine toc="ncx">
                          <itemref idref="chapter1"/>
                        </spine>
                      </package>
                      """;

            CreateArchive(path, opf, nav: null, ncx: CreateNcx());
        }

        private static string CreateNcx()
        {
            return """
                   <?xml version="1.0" encoding="UTF-8"?>
                   <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/"
                        version="2005-1">
                     <head>
                       <meta name="dtb:uid"
                             content="urn:uuid:shelfforge-test"/>
                     </head>

                     <docTitle>
                       <text>ShelfForge Test</text>
                     </docTitle>

                     <navMap>
                       <navPoint id="navpoint-0001"
                                 playOrder="1">
                         <navLabel>
                           <text>  Chapter   1  </text>
                         </navLabel>
                         <content src="chapter1.xhtml"/>
                       </navPoint>
                     </navMap>
                   </ncx>
                   """;
        }

        private static void CreateArchive(string path, string opf, string? nav, string? ncx)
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
                opf);

            WriteEntry(
                archive,
                "OEBPS/chapter1.xhtml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml">
                  <head>
                    <title>Chapter 1</title>
                  </head>
                  <body>
                    <h1 id="chapter-1">Chapter 1</h1>
                    <p>Test content.</p>
                  </body>
                </html>
                """);

            if (nav is not null)
            {
                WriteEntry(
                    archive,
                    "OEBPS/nav.xhtml",
                    nav);
            }

            if (ncx is not null)
            {
                WriteEntry(
                    archive,
                    "OEBPS/toc.ncx",
                    ncx);
            }
        }

        private static void WriteEntry(ZipArchive archive, string path, string content, CompressionLevel compressionLevel = CompressionLevel.Optimal)
        {
            var entry = archive.CreateEntry(path, compressionLevel);
            using var stream = entry.Open();
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(content);
        }
    }
}