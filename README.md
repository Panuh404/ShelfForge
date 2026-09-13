# ShelfForge

ShelfForge is a .NET-based EPUB manager and normalization utility focused on cleaning, validating, repairing, and standardizing ebook libraries.

The project is currently in early development. The first goal is to build a safe CLI pipeline for analyzing EPUB files, validating them with EPUBCheck, normalizing covers, repairing common EPUB/XHTML issues, and progressively standardizing metadata, CSS, navigation, chapter structure, and internal EPUB layout.

## Goals

* Analyze EPUB structure, metadata, content, CSS, and navigation.
* Validate EPUB files using EPUBCheck.
* Normalize cover images to a consistent size.
* Normalize EPUB styling with a conservative ShelfForge stylesheet.
* Repair common XHTML validity problems.
* Batch-process EPUB libraries safely.
* Preserve original files by writing normalized copies.
* Build toward a full desktop EPUB manager.

## Current Features

* EPUB structure analysis.
* EPUB content analysis.
* CSS inspection.
* Cover detection.
* Cover dimension inspection.
* EPUBCheck validation wrapper.
* Single EPUB cover normalization.
* Batch cover normalization.
* Batch cover normalization JSON report.
* Conservative CSS normalization.
* Basic XHTML repair.
* Navigation inspection.

## Planned Features

* Navigation normalization.
* Metadata normalization.
* Filename suggestions.
* Standard EPUB folder structure.
* Chapter structure normalization.
* Advanced XHTML repair.
* Batch CSS/content normalization.
* JSON/CSV reports for all batch operations.
* SQLite library database.
* Desktop UI.

## Safety Rule

ShelfForge does not modify original EPUB files in place.

The intended workflow is:

```text
Analyze original
Validate original
Normalize cover/style into copy
Repair XHTML if needed
Validate output
Review report
```

## Example Commands

```bash
dotnet run --project ShelfForge.Cli -- analyze "D:\Books"

dotnet run --project ShelfForge.Cli -- analyze-content "D:\Books"

dotnet run --project ShelfForge.Cli -- inspect-css "D:\Books\Book.epub"

dotnet run --project ShelfForge.Cli -- validate "D:\Books\Book.epub"

dotnet run --project ShelfForge.Cli -- normalize-cover "D:\Books\Book.epub" "D:\Books\Clean\Book.epub"

dotnet run --project ShelfForge.Cli -- normalize-cover-batch "D:\Books\Input" "D:\Books\Output" --report "D:\Books\Reports\cover-normalization.json"

dotnet run --project ShelfForge.Cli -- normalize-css "D:\Books\Book.epub" "D:\Books\Clean\Book - CSS.epub"

dotnet run --project ShelfForge.Cli -- repair-xhtml "D:\Books\Clean\Book - CSS.epub" "D:\Books\Clean\Book - repaired.epub"
```

## Current Cleanup Pipeline

For one EPUB:

```bash
dotnet run --project ShelfForge.Cli -- analyze "D:\Books\Input\Book.epub"

dotnet run --project ShelfForge.Cli -- analyze-content "D:\Books\Input\Book.epub"

dotnet run --project ShelfForge.Cli -- inspect-css "D:\Books\Input\Book.epub"

dotnet run --project ShelfForge.Cli -- normalize-cover "D:\Books\Input\Book.epub" "D:\Books\Output\Book - cover.epub"

dotnet run --project ShelfForge.Cli -- normalize-css "D:\Books\Output\Book - cover.epub" "D:\Books\Output\Book - cover-css.epub"

dotnet run --project ShelfForge.Cli -- repair-xhtml "D:\Books\Output\Book - cover-css.epub" "D:\Books\Output\Book - repaired.epub"

dotnet run --project ShelfForge.Cli -- validate "D:\Books\Output\Book - repaired.epub"
```

## Project Structure

```text
ShelfForge.Core
  Shared diagnostics and common models.

ShelfForge.Epub
  EPUB analysis, content analysis, CSS inspection, cover normalization, CSS normalization, XHTML repair, archive helpers, and future navigation/content normalization.

ShelfForge.Validation
  EPUBCheck integration, bundled runtime, and validation models.

ShelfForge.Cli
  Command-line interface.

ShelfForge.Tests
  Unit and regression tests.
  
ShelfForge.ThirdParty
  Vendored third-party runtime dependencies, including EPUBCheck.
```

## Status

Early development. APIs and commands may change while the core pipeline is being built.
