# ShelfForge

ShelfForge is a .NET-based EPUB manager and normalization utility focused on cleaning, validating, repairing, and standardizing ebook libraries.

The project is currently in early development. The first goal is to build a safe CLI pipeline for analyzing EPUB files, validating them with EPUBCheck, normalizing covers, and later standardizing metadata, CSS, navigation, and chapter structure.

## Goals

* Analyze EPUB structure and metadata.
* Validate EPUB files using EPUBCheck.
* Normalize cover images to a consistent size.
* Batch-process EPUB libraries safely.
* Preserve original files by writing normalized copies.
* Build toward a full desktop EPUB manager.

## Current Features

* EPUB analysis.
* Cover detection.
* Cover dimension inspection.
* EPUBCheck validation wrapper.
* Single EPUB cover normalization.
* Batch cover normalization.

## Planned Features

* Batch JSON/CSV reports.
* Metadata normalization.
* Filename suggestions.
* Standard EPUB folder structure.
* CSS normalization.
* Navigation normalization.
* Chapter structure normalization.
* SQLite library database.
* Desktop UI.

## Safety Rule

ShelfForge does not modify original EPUB files in place.

The intended workflow is:

```text
Analyze original
Validate original
Normalize copy
Validate output
Review report
```

## Example Commands

```bash
dotnet run --project ShelfForge.Cli -- analyze "D:\Books"

dotnet run --project ShelfForge.Cli -- validate "D:\Books\Book.epub" --epubcheck "C:\Tools\epubcheck\epubcheck.jar"

dotnet run --project ShelfForge.Cli -- normalize-cover "D:\Books\Book.epub" "D:\Books\Clean\Book.epub"

dotnet run --project ShelfForge.Cli -- normalize-cover-batch "D:\Books\Input" "D:\Books\Output"
```

## Project Structure

```text
ShelfForge.Core
  Shared diagnostics and common models.

ShelfForge.Epub
  EPUB analysis, cover normalization, archive helpers, and future content normalization.

ShelfForge.Validation
  EPUBCheck integration and validation models.

ShelfForge.Cli
  Command-line interface.

ShelfForge.Tests
  Unit and regression tests.
```

## Status

Early development. APIs and commands may change while the core pipeline is being built.
