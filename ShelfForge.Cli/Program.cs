using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Analysis;
using ShelfForge.Epub.Content;
using ShelfForge.Epub.Css;
using ShelfForge.Epub.Navigation;
using ShelfForge.Epub.Normalization;
using ShelfForge.Epub.Repair;
using ShelfForge.Validation.EpubCheck;
using Spectre.Console;
using System.Text.Json;

if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

var command = args[0].Trim().ToLowerInvariant();
return command switch
{
    "analyze" => await AnalyzeCommandAsync(args),
    "analyze-content" => await AnalyzeContentCommandAsync(args),
    "inspect-css" => await InspectCssCommandAsync(args),
    "inspect-navigation" => await InspectNavigationCommandAsync(args),
    "clean" => await CleanCommandAsync(args),
    "clean-batch" => await CleanBatchCommandAsync(args),
    "normalize-navigation" => await NormalizeNavigationCommandAsync(args),
    "normalize-css" => await NormalizeCssCommandAsync(args),
    "repair-xhtml" => await RepairXhtmlCommandAsync(args),
    "validate" => await ValidateCommandAsync(args),
    "normalize-cover" => await NormalizeCoverCommandAsync(args),
    "normalize-cover-batch" => await NormalizeCoverBatchCommandAsync(args),
    _ => PrintUnknownCommand(command)
};

#region Commands

static async Task<int> AnalyzeCommandAsync(string[] args)
{
    if (args.Length < 2)
    {
        AnsiConsole.MarkupLine("[red]Missing path.[/]");
        PrintUsage();
        return 1;
    }

    var path = args[1];
    if (File.Exists(path))
    {
        var analyzer = new EpubAnalyzer();
        var result = await analyzer.AnalyzeAsync(path);

        PrintSingleResult(result);
        return result.HasErrors ? 2 : 0;
    }

    if (Directory.Exists(path))
    {
        return await AnalyzeDirectoryAsync(path);
    }

    AnsiConsole.MarkupLineInterpolated($"[red]Path not found:[/] {path}");
    return 1;
}

static async Task<int> AnalyzeDirectoryAsync(string directoryPath)
{
    var files = Directory
        .EnumerateFiles(directoryPath, "*.epub", SearchOption.AllDirectories)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (files.Count == 0)
    {
        AnsiConsole.MarkupLine("[yellow]No EPUB files found.[/]");
        return 0;
    }

    var analyzer = new EpubAnalyzer();
    var results = new List<EpubAnalysisResult>();

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Analyzing EPUB files", maxValue: files.Count);

            foreach (var file in files)
            {
                var result = await analyzer.AnalyzeAsync(file);
                results.Add(result);
                task.Increment(1);
            }
        });

    PrintDirectorySummary(results);
    return results.Any(x => x.HasErrors) ? 2 : 0;
}

static async Task<int> AnalyzeContentCommandAsync(string[] args)
{
    if (args.Length < 2)
    {
        AnsiConsole.MarkupLine("[red]Missing path.[/]");
        PrintUsage();
        return 1;
    }

    var path = args[1];

    if (File.Exists(path))
    {
        var analyzer = new EpubContentAnalyzer();
        var result = await analyzer.AnalyzeAsync(path);

        PrintSingleContentAnalysisResult(result);
        return result.HasErrors ? 2 : 0;
    }

    if (Directory.Exists(path)) return await AnalyzeContentDirectoryAsync(path);
    AnsiConsole.MarkupLineInterpolated($"[red]Path not found:[/] {path}");
    return 1;
}

static async Task<int> AnalyzeContentDirectoryAsync(string directoryPath)
{
    var files = Directory
        .EnumerateFiles(directoryPath, "*.epub", SearchOption.AllDirectories)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (files.Count == 0)
    {
        AnsiConsole.MarkupLine("[yellow]No EPUB files found.[/]");
        return 0;
    }

    var analyzer = new EpubContentAnalyzer();
    var results = new List<EpubContentAnalysisResult>();

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Analyzing EPUB content", maxValue: files.Count);

            foreach (var file in files)
            {
                var result = await analyzer.AnalyzeAsync(file);
                results.Add(result);
                task.Increment(1);
            }
        });

    PrintContentAnalysisDirectorySummary(results);
    return results.Any(x => x.HasErrors) ? 2 : 0;
}

static async Task<int> InspectCssCommandAsync(string[] args)
{
    if (args.Length < 2)
    {
        AnsiConsole.MarkupLine("[red]Missing path.[/]");
        PrintUsage();
        return 1;
    }

    var path = args[1];

    if (File.Exists(path))
    {
        var analyzer = new EpubCssAnalyzer();
        var result = await analyzer.AnalyzeAsync(path);

        PrintSingleCssAnalysisResult(result);
        return result.HasErrors ? 2 : 0;
    }

    if (Directory.Exists(path)) return await InspectCssDirectoryAsync(path);
    AnsiConsole.MarkupLineInterpolated($"[red]Path not found:[/] {path}");
    return 1;
}

static async Task<int> InspectCssDirectoryAsync(string directoryPath)
{
    var files = Directory
        .EnumerateFiles(directoryPath, "*.epub", SearchOption.AllDirectories)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (files.Count == 0)
    {
        AnsiConsole.MarkupLine("[yellow]No EPUB files found.[/]");
        return 0;
    }

    var analyzer = new EpubCssAnalyzer();
    var results = new List<EpubCssAnalysisResult>();

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Inspecting EPUB CSS", maxValue: files.Count);

            foreach (var file in files)
            {
                var result = await analyzer.AnalyzeAsync(file);
                results.Add(result);
                task.Increment(1);
            }
        });

    PrintCssDirectorySummary(results);
    return results.Any(x => x.HasErrors) ? 2 : 0;
}

static async Task<int> InspectNavigationCommandAsync(string[] args)
{
    if (args.Length < 2)
    {
        AnsiConsole.MarkupLine("[red]Missing path.[/]");
        PrintUsage();
        return 1;
    }

    var path = args[1];

    if (File.Exists(path))
    {
        var analyzer = new EpubNavigationAnalyzer();
        var result = await analyzer.AnalyzeAsync(path);

        PrintSingleNavigationAnalysisResult(result);
        return result.HasErrors ? 2 : 0;
    }

    if (Directory.Exists(path)) return await InspectNavigationDirectoryAsync(path);

    AnsiConsole.MarkupLineInterpolated($"[red]Path not found:[/] {path}");
    return 1;
}

static async Task<int> InspectNavigationDirectoryAsync(string directoryPath)
{
    var files = Directory
        .EnumerateFiles(directoryPath, "*.epub", SearchOption.AllDirectories)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (files.Count == 0)
    {
        AnsiConsole.MarkupLine("[yellow]No EPUB files found.[/]");
        return 0;
    }

    var analyzer = new EpubNavigationAnalyzer();
    var results = new List<EpubNavigationAnalysisResult>();

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Inspecting EPUB navigation", maxValue: files.Count);

            foreach (var file in files)
            {
                var result = await analyzer.AnalyzeAsync(file);
                results.Add(result);
                task.Increment(1);
            }
        });

    PrintNavigationDirectorySummary(results);
    return results.Any(x => x.HasErrors) ? 2 : 0;
}

static async Task<int> CleanCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output path.[/]");
        PrintUsage();
        return 1;
    }

    var inputPath = args[1];
    var outputPath = args[2];

    var result = await RunCleanPipelineAsync(inputPath, outputPath, args);

    PrintCleanPipelineResult(result);

    if (result.ValidationMessages.Count > 0)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Validation Messages[/]");

        var messagesTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Severity")
            .AddColumn("Code")
            .AddColumn("Location")
            .AddColumn("Message");

        foreach (var message in result.ValidationMessages)
        {
            messagesTable.AddRow(
                Escape(message.Severity),
                Escape(message.Code),
                Escape(message.Location),
                Escape(message.Message));
        }

        AnsiConsole.Write(messagesTable);
    }

    if (!result.Completed) return 2;
    return result.Successful ? 0 : 2;
}

static async Task<CleanPipelineResult> RunCleanPipelineAsync(string inputPath, string outputPath, string[] args)
{
    var result = new CleanPipelineResult
    {
        InputPath = inputPath,
        OutputPath = outputPath
    };

    if (string.IsNullOrWhiteSpace(inputPath))
    {
        result.ErrorMessage = "Input path is empty.";
        result.Steps.Add(CleanPipelineStepResult.Failed(
            "input",
            inputPath,
            outputPath,
            "Input path is empty."));

        return result;
    }

    if (string.IsNullOrWhiteSpace(outputPath))
    {
        result.ErrorMessage = "Output path is empty.";
        result.Steps.Add(CleanPipelineStepResult.Failed(
            "output",
            inputPath,
            outputPath,
            "Output path is empty."));

        return result;
    }

    if (!File.Exists(inputPath))
    {
        result.ErrorMessage = "Input EPUB file does not exist.";
        result.Steps.Add(CleanPipelineStepResult.Failed(
            "input",
            inputPath,
            outputPath,
            "Input EPUB file does not exist."));

        return result;
    }

    if (Path.GetFullPath(inputPath)
        .Equals(Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
    {
        result.ErrorMessage = "Input and output paths must be different.";
        result.Steps.Add(CleanPipelineStepResult.Failed(
            "safety",
            inputPath,
            outputPath,
            "Input and output paths must be different. ShelfForge does not modify EPUBs in place."));

        return result;
    }

    var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(outputPath));

    if (!string.IsNullOrWhiteSpace(outputDirectory)) Directory.CreateDirectory(outputDirectory);

    var validateOutput = !HasFlag(args, "--no-validate");
    var epubCheckPath = GetStringOption(args, "--epubcheck", "epubcheck");
    var javaPath = GetStringOption(args, "--java", "java");
    var tempDirectory = Path.Combine(Path.GetTempPath(), "ShelfForge", "Clean", Guid.NewGuid().ToString("N"));

    Directory.CreateDirectory(tempDirectory);

    try
    {
        var currentPath = inputPath;

        if (!HasFlag(args, "--skip-cover"))
        {
            var nextPath = Path.Combine(tempDirectory, "001-cover.epub");

            var coverResult = await new EpubCoverNormalizer()
                .NormalizeAsync(
                    currentPath,
                    nextPath,
                    new EpubCoverNormalizationOptions
                    {
                        TargetWidth = GetIntOption(args, "--width", 1600),
                        TargetHeight = GetIntOption(args, "--height", 2560),
                        JpegQuality = GetIntOption(args, "--quality", 90)
                    });

            result.Steps.Add(new CleanPipelineStepResult
            {
                Name = "normalize-cover",
                InputPath = currentPath,
                OutputPath = nextPath,
                Completed = coverResult.Completed,
                Successful = coverResult.IsSuccessful,
                Details = coverResult.CoverArchivePath,
                ErrorMessage = coverResult.ErrorMessage
            });

            if (!coverResult.IsSuccessful)
            {
                result.ErrorMessage = "Cover normalization failed.";
                return result;
            }

            currentPath = nextPath;
        }

        if (!HasFlag(args, "--skip-css"))
        {
            var nextPath = Path.Combine(tempDirectory, "002-css.epub");

            var cssResult = await new EpubCssNormalizer()
                .NormalizeAsync(
                    currentPath,
                    nextPath,
                    new EpubCssNormalizationOptions
                    {
                        StylesheetHref = GetStringOption(args, "--css-href", "Styles/shelfforge.css"),
                        PreserveExistingStylesheets = true,
                        InjectAfterExistingStylesheets = !HasFlag(args, "--inject-css-before")
                    });

            result.Steps.Add(new CleanPipelineStepResult
            {
                Name = "normalize-css",
                InputPath = currentPath,
                OutputPath = nextPath,
                Completed = cssResult.Completed,
                Successful = cssResult.IsSuccessful,
                Details = cssResult.StylesheetArchivePath,
                ErrorMessage = cssResult.ErrorMessage
            });

            if (!cssResult.IsSuccessful)
            {
                result.ErrorMessage = "CSS normalization failed.";
                return result;
            }

            currentPath = nextPath;
        }

        if (!HasFlag(args, "--skip-repair"))
        {
            var nextPath = Path.Combine(tempDirectory, "003-repaired.epub");

            var repairResult = await new EpubXhtmlRepairer()
                .RepairAsync(
                    currentPath,
                    nextPath,
                    new EpubXhtmlRepairOptions
                    {
                        AddMissingImageAlt = !HasFlag(args, "--no-alt"),
                        RepairBlockquoteInlineContent = !HasFlag(args, "--no-blockquote"),
                        RepairEmptyNavigationAnchors = !HasFlag(args, "--no-nav-anchors"),
                        RepairDuplicateIds = !HasFlag(args, "--no-duplicate-ids"),
                        RemoveEpubTypeFromEpub2Xhtml = !HasFlag(args, "--keep-epub-type"),
                        RepairOpfSvgManifestProperties = !HasFlag(args, "--no-svg-property"),
                        RemoveInvalidOpfRoleRefinements = !HasFlag(args, "--keep-invalid-role-refines"),
                        RemoveOrphanedOpfMetaRefinements = !HasFlag(args, "--keep-orphaned-refines"),
                        RemoveUnsupportedOpfPageProgressionDirection = !HasFlag(args, "--keep-page-progression"),
                        ReplaceUnsupportedEpub2Elements = !HasFlag(args, "--keep-epub2-elements"),
                        RemoveUnsupportedEpub2Attributes = !HasFlag(args, "--keep-epub2-attributes"),
                        RemoveBrokenStylesheetLinks = !HasFlag(args, "--keep-broken-stylesheets"),
                        RepairInvalidHrefAttributes = !HasFlag(args, "--keep-invalid-hrefs"),
                        RepairInvalidXmlIds = !HasFlag(args, "--keep-invalid-ids"),
                        RepairOpfFragmentReferences = !HasFlag(args, "--keep-opf-fragments"),
                        RepairXhtmlFragmentReferences = !HasFlag(args, "--keep-xhtml-fragments"),
                        DefaultImageAltText = GetStringOption(args, "--default-alt", string.Empty)
                    });

            result.Steps.Add(new CleanPipelineStepResult
            {
                Name = "repair-xhtml",
                InputPath = currentPath,
                OutputPath = nextPath,
                Completed = repairResult.Completed,
                Successful = repairResult.IsSuccessful,
                Details = $"alt={repairResult.MissingAltFixedCount}, " +
                          $"blockquotes={repairResult.BlockquoteFixedCount}, " +
                          $"navAnchors={repairResult.EmptyNavigationAnchorFixedCount}, " +
                          $"duplicateIds={repairResult.DuplicateIdFixedCount}, " +
                          $"invalidIds={repairResult.InvalidXmlIdFixedCount}, " +
                          $"opfFragments={repairResult.OpfFragmentReferenceFixedCount}, " +
                          $"xhtmlFragments={repairResult.XhtmlFragmentReferenceFixedCount}, " +
                          $"epubTypeRemoved={repairResult.EpubTypeAttributeRemovedCount}, " +
                          $"svgProps={repairResult.OpfSvgPropertyFixedCount}, " +
                          $"roleRefinesRemoved={repairResult.InvalidOpfRoleRefinementRemovedCount}, " +
                          $"orphanRefinesRemoved={repairResult.OrphanedOpfMetaRefinementRemovedCount}, " +
                          $"epub2Elements={repairResult.UnsupportedEpub2ElementReplacedCount}, " +
                          $"epub2Attrs={repairResult.UnsupportedEpub2AttributeRemovedCount}, " +
                          $"brokenCss={repairResult.BrokenStylesheetLinkRemovedCount}, " +
                          $"hrefsFixed={repairResult.InvalidHrefFixedCount}",
                ErrorMessage = repairResult.ErrorMessage
            });

            if (!repairResult.IsSuccessful)
            {
                result.ErrorMessage = "XHTML repair failed.";
                return result;
            }

            currentPath = nextPath;
        }

        if (!HasFlag(args, "--skip-navigation"))
        {
            var nextPath = Path.Combine(tempDirectory, "004-navigation.epub");

            var navigationResult = await new EpubNavigationNormalizer()
                .NormalizeAsync(
                    currentPath,
                    nextPath,
                    new EpubNavigationNormalizationOptions
                    {
                        NormalizeLabels = !HasFlag(args, "--keep-labels"),
                        NormalizePlayOrder = !HasFlag(args, "--keep-play-order"),
                        EnsureNavPointIds = !HasFlag(args, "--keep-ids"),
                        RemoveDuplicateTargets = HasFlag(args, "--remove-duplicates"),
                        RemoveMissingTargets = HasFlag(args, "--remove-missing-targets")
                    });

            result.Steps.Add(new CleanPipelineStepResult
            {
                Name = "normalize-navigation",
                InputPath = currentPath,
                OutputPath = nextPath,
                Completed = navigationResult.Completed,
                Successful = navigationResult.IsSuccessful,
                Details = $"navPoints={navigationResult.NavPointCount}, updated={navigationResult.NcxUpdated}",
                ErrorMessage = navigationResult.ErrorMessage
            });

            if (!navigationResult.IsSuccessful)
            {
                result.ErrorMessage = "Navigation normalization failed.";
                return result;
            }

            currentPath = nextPath;
        }

        File.Copy(currentPath, outputPath, overwrite: true);
        result.OutputWritten = true;

        if (validateOutput)
        {
            var validationResult = await new EpubCheckRunner()
                .ValidateAsync(
                    outputPath,
                    new EpubCheckOptions
                    {
                        EpubCheckPath = epubCheckPath,
                        JavaPath = javaPath,
                        FailOnWarnings = HasFlag(args, "--fail-on-warnings")
                    });

            result.ValidationCompleted = validationResult.Completed;
            result.ValidationValid = validationResult.IsValid;
            result.ValidationErrorCount = validationResult.ErrorCount;
            result.ValidationWarningCount = validationResult.WarningCount;
            result.ValidationMessages.AddRange(validationResult.Messages.Select(ToCleanValidationMessage));

            result.Steps.Add(new CleanPipelineStepResult
            {
                Name = "validate",
                InputPath = outputPath,
                OutputPath = outputPath,
                Completed = validationResult.Completed,
                Successful = validationResult.IsValid,
                Details = $"errors={validationResult.ErrorCount}, warnings={validationResult.WarningCount}",
                ErrorMessage = validationResult.ErrorMessage
            });

            if (!validationResult.IsValid)
            {
                result.ErrorMessage = "Output validation failed.";
                return result;
            }
        }
        else
        {
            result.Steps.Add(new CleanPipelineStepResult
            {
                Name = "validate",
                InputPath = outputPath,
                OutputPath = outputPath,
                Completed = false,
                Successful = true,
                Details = "Skipped by --no-validate"
            });
        }

        result.Completed = true;
        result.Successful = result.Steps.All(x => x.Successful);

        return result;
    }
    catch (Exception ex)
    {
        result.ErrorMessage = ex.Message;

        result.Steps.Add(CleanPipelineStepResult.Failed(
            "clean",
            inputPath,
            outputPath,
            ex.Message));

        return result;
    }
    finally
    {
        TryDeleteDirectory(tempDirectory);
    }
}

static async Task<int> CleanBatchCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output directory.[/]");
        PrintUsage();
        return 1;
    }

    var inputDirectory = args[1];
    var outputDirectory = args[2];

    if (!Directory.Exists(inputDirectory))
    {
        AnsiConsole.MarkupLineInterpolated($"[red]Input directory not found:[/] {inputDirectory}");
        return 1;
    }

    Directory.CreateDirectory(outputDirectory);

    var recursive = !HasFlag(args, "--no-recursive");
    var flatten = HasFlag(args, "--flat");
    var overwrite = HasFlag(args, "--overwrite");
    var reportPath = GetStringOption(args, "--report", string.Empty);

    var searchOption = recursive
        ? SearchOption.AllDirectories
        : SearchOption.TopDirectoryOnly;

    var files = Directory
        .EnumerateFiles(inputDirectory, "*.epub", searchOption)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (files.Count == 0)
    {
        AnsiConsole.MarkupLine("[yellow]No EPUB files found.[/]");
        return 0;
    }

    var batchResult = new CleanBatchResult
    {
        InputDirectory = inputDirectory,
        OutputDirectory = outputDirectory,
        StartedAt = DateTimeOffset.Now
    };

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Cleaning EPUB files", maxValue: files.Count);

            foreach (var inputPath in files)
            {
                var outputPath = BuildCleanBatchOutputPath(inputDirectory, outputDirectory, inputPath, flatten);
                var fileName = Path.GetFileName(inputPath);
                task.Description = $"Cleaning {fileName}";

                if (File.Exists(outputPath) && !overwrite)
                {
                    batchResult.Items.Add(new CleanBatchItemResult
                    {
                        InputPath = inputPath,
                        OutputPath = outputPath,
                        Status = CleanBatchItemStatus.Skipped,
                        ErrorMessage = "Output file already exists. Use --overwrite to replace it."
                    });

                    task.Increment(1);
                    continue;
                }

                var cleanResult = await RunCleanPipelineAsync(inputPath, outputPath, args); 
                batchResult.Items.Add(new CleanBatchItemResult
                {
                    InputPath = inputPath,
                    OutputPath = outputPath,
                    Status = cleanResult.Successful
                        ? CleanBatchItemStatus.Cleaned
                        : CleanBatchItemStatus.Failed,
                    ErrorMessage = cleanResult.ErrorMessage,
                    ValidationCompleted = cleanResult.ValidationCompleted,
                    ValidationValid = cleanResult.ValidationValid,
                    ValidationErrorCount = cleanResult.ValidationErrorCount,
                    ValidationWarningCount = cleanResult.ValidationWarningCount,
                    Steps = cleanResult.Steps.ToList(),
                    ValidationMessages = cleanResult.ValidationMessages.ToList()
                });

                task.Increment(1);
            }
        });

    batchResult.CompletedAt = DateTimeOffset.Now;
    batchResult.Completed = true;

    PrintCleanBatchResult(batchResult);

    if (!string.IsNullOrWhiteSpace(reportPath))
    {
        await WriteCleanBatchReportAsync(batchResult, reportPath);
        AnsiConsole.MarkupLineInterpolated($"[green]Report written:[/] {reportPath}");
    }

    return batchResult.FailedCount > 0 ? 2 : 0;
}

static async Task<int> NormalizeNavigationCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output path.[/]");
        PrintUsage();
        return 1;
    }

    var inputPath = args[1];
    var outputPath = args[2];

    var options = new EpubNavigationNormalizationOptions
    {
        NormalizeLabels = !HasFlag(args, "--keep-labels"),
        NormalizePlayOrder = !HasFlag(args, "--keep-play-order"),
        EnsureNavPointIds = !HasFlag(args, "--keep-ids"),
        RemoveDuplicateTargets = HasFlag(args, "--remove-duplicates"),
        RemoveMissingTargets = HasFlag(args, "--remove-missing-targets")
    };

    var normalizer = new EpubNavigationNormalizer();
    var result = await normalizer.NormalizeAsync(inputPath, outputPath, options);

    PrintNavigationNormalizationResult(result);
    return result.HasErrors ? 2 : 0;
}

static async Task<int> NormalizeCssCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output path.[/]");
        PrintUsage();
        return 1;
    }

    var inputPath = args[1];
    var outputPath = args[2];

    var options = new EpubCssNormalizationOptions
    {
        StylesheetHref = GetStringOption(args, "--href", "Styles/shelfforge.css"),
        PreserveExistingStylesheets = !HasFlag(args, "--replace"),
        InjectAfterExistingStylesheets = !HasFlag(args, "--inject-before")
    };

    if (!options.PreserveExistingStylesheets)
    {
        AnsiConsole.MarkupLine("[yellow]--replace is not implemented yet. Existing stylesheets will still be preserved.[/]");
    }

    var normalizer = new EpubCssNormalizer();
    var result = await normalizer.NormalizeAsync(inputPath, outputPath, options);

    PrintCssNormalizationResult(result);
    return result.HasErrors ? 2 : 0;
}

static async Task<int> RepairXhtmlCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output path.[/]");
        PrintUsage();
        return 1;
    }

    var inputPath = args[1];
    var outputPath = args[2];

    var options = new EpubXhtmlRepairOptions
    {
        AddMissingImageAlt = !HasFlag(args, "--no-alt"),
        RepairBlockquoteInlineContent = !HasFlag(args, "--no-blockquote"),
        RepairEmptyNavigationAnchors = !HasFlag(args, "--no-nav-anchors"),
        RepairDuplicateIds = !HasFlag(args, "--no-duplicate-ids"),
        RemoveEpubTypeFromEpub2Xhtml = !HasFlag(args, "--keep-epub-type"),
        RepairOpfSvgManifestProperties = !HasFlag(args, "--no-svg-property"),
        RemoveInvalidOpfRoleRefinements = !HasFlag(args, "--keep-invalid-role-refines"),
        RemoveOrphanedOpfMetaRefinements = !HasFlag(args, "--keep-orphaned-refines"),
        RemoveUnsupportedOpfPageProgressionDirection = !HasFlag(args, "--keep-page-progression"),
        ReplaceUnsupportedEpub2Elements = !HasFlag(args, "--keep-epub2-elements"),
        RemoveUnsupportedEpub2Attributes = !HasFlag(args, "--keep-epub2-attributes"),
        RemoveBrokenStylesheetLinks = !HasFlag(args, "--keep-broken-stylesheets"),
        RepairInvalidHrefAttributes = !HasFlag(args, "--keep-invalid-hrefs"),
        RepairInvalidXmlIds = !HasFlag(args, "--keep-invalid-ids"),
        RepairOpfFragmentReferences = !HasFlag(args, "--keep-opf-fragments"),
        RepairXhtmlFragmentReferences = !HasFlag(args, "--keep-xhtml-fragments"),
        DefaultImageAltText = GetStringOption(args, "--default-alt", string.Empty)
    };

    var repairer = new EpubXhtmlRepairer();
    var result = await repairer.RepairAsync(inputPath, outputPath, options);

    PrintXhtmlRepairResult(result);
    return result.HasErrors ? 2 : 0;
}

static async Task<int> ValidateCommandAsync(string[] args)
{
    if (args.Length < 2)
    {
        AnsiConsole.MarkupLine("[red]Missing path.[/]");
        PrintUsage();
        return 1;
    }

    var path = args[1];

    var options = new EpubCheckOptions
    {
        EpubCheckPath = GetStringOption(args, "--epubcheck", "epubcheck"),
        JavaPath = GetStringOption(args, "--java", "java"),
        FailOnWarnings = HasFlag(args, "--fail-on-warnings") || HasFlag(args, "--failonwarnings")
    };

    if (File.Exists(path))
    {
        var runner = new EpubCheckRunner();
        var result = await runner.ValidateAsync(path, options);

        PrintSingleValidationResult(result);

        return result.HasErrors ? 2 : 0;
    }

    if (Directory.Exists(path))
        return await ValidateDirectoryAsync(path, options);

    AnsiConsole.MarkupLineInterpolated($"[red]Path not found:[/] {path}");
    return 1;
}

static async Task<int> ValidateDirectoryAsync(string directoryPath, EpubCheckOptions options)
{
    var files = Directory
        .EnumerateFiles(directoryPath, "*.epub", SearchOption.AllDirectories)
        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (files.Count == 0)
    {
        AnsiConsole.MarkupLine("[yellow]No EPUB files found.[/]");
        return 0;
    }

    var runner = new EpubCheckRunner();
    var results = new List<EpubCheckResult>();

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Validating EPUB files", maxValue: files.Count);

            foreach (var file in files)
            {
                var result = await runner.ValidateAsync(file, options);
                results.Add(result);
                task.Increment(1);
            }
        });

    PrintValidationDirectorySummary(results);

    return results.Any(x => x.HasErrors) ? 2 : 0;
}

static async Task<int> NormalizeCoverCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output path.[/]");
        PrintUsage();
        return 1;
    }

    var inputPath = args[1];
    var outputPath = args[2];

    var options = new EpubCoverNormalizationOptions
    {
        TargetWidth = GetIntOption(args, "--width", 1600),
        TargetHeight = GetIntOption(args, "--height", 2560),
        JpegQuality = GetIntOption(args, "--quality", 90)
    };

    var normalizer = new EpubCoverNormalizer();
    var result = await normalizer.NormalizeAsync(inputPath, outputPath, options);

    PrintCoverNormalizationResult(result);

    return result.HasErrors ? 2 : 0;
}

static async Task<int> NormalizeCoverBatchCommandAsync(string[] args)
{
    if (args.Length < 3)
    {
        AnsiConsole.MarkupLine("[red]Missing input or output directory.[/]");
        PrintUsage();
        return 1;
    }

    var inputDirectory = args[1];
    var outputDirectory = args[2];
    var reportPath = GetStringOption(args, "--report", string.Empty);

    var options = new EpubCoverBatchNormalizationOptions
    {
        CoverOptions = new EpubCoverNormalizationOptions
        {
            TargetWidth = GetIntOption(args, "--width", 1600),
            TargetHeight = GetIntOption(args, "--height", 2560),
            JpegQuality = GetIntOption(args, "--quality", 90)
        },
        Recursive = !HasFlag(args, "--no-recursive"),
        Overwrite = HasFlag(args, "--overwrite"),
        PreserveDirectoryStructure = !HasFlag(args, "--flat")
    };

    var normalizer = new EpubCoverBatchNormalizer();
    EpubCoverBatchNormalizationResult? result = null;

    await AnsiConsole
        .Progress()
        .Columns(
        [
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn()
        ])
        .StartAsync(async context =>
        {
            var task = context.AddTask("Normalizing EPUB covers", maxValue: 100);

            var progress = new Progress<EpubCoverBatchProgress>(value =>
            {
                task.Value = Math.Clamp(value.Percent, 0, 100);

                var fileName = string.IsNullOrWhiteSpace(value.CurrentInputPath)
                    ? string.Empty
                    : Path.GetFileName(value.CurrentInputPath);

                task.Description = $"Normalizing {value.CurrentIndex}/{value.TotalCount}: {fileName}";
            });

            result = await normalizer.NormalizeDirectoryAsync(
                inputDirectory,
                outputDirectory,
                options,
                progress);
        });

    if (result is null)
    {
        AnsiConsole.MarkupLine("[red]Batch normalization did not return a result.[/]");
        return 2;
    }

    PrintCoverBatchNormalizationResult(result);
    if (!string.IsNullOrWhiteSpace(reportPath))
    {
        await EpubCoverBatchReportWriter.WriteJsonAsync(result, reportPath);
        AnsiConsole.MarkupLineInterpolated($"[green]Report written:[/] {reportPath}");
    }

    return result.HasErrors ? 2 : 0;
}

#endregion

#region Print

static void PrintUsage()
{
    AnsiConsole.WriteLine("ShelfForge");
    AnsiConsole.WriteLine();
    AnsiConsole.WriteLine("Usage:");
    AnsiConsole.WriteLine("  shelfforge analyze <file-or-folder>");
    AnsiConsole.WriteLine("  shelfforge analyze-content <file-or-folder>");
    AnsiConsole.WriteLine("  shelfforge inspect-css <file-or-folder>");
    AnsiConsole.WriteLine("  shelfforge inspect-navigation <file-or-folder>");
    AnsiConsole.WriteLine("  shelfforge clean <input.epub> <output.epub> [--epubcheck <path>] [--java <path>] [--no-validate]");
    AnsiConsole.WriteLine("  shelfforge clean-batch <input-folder> <output-folder> [--epubcheck <path>] [--java <path>] [--no-validate] [--overwrite] [--no-recursive] [--flat] [--report <report.json>]");
    AnsiConsole.WriteLine("  shelfforge normalize-navigation <input.epub> <output.epub> [--keep-labels] [--keep-play-order] [--keep-ids] [--remove-duplicates] [--remove-missing-targets]");
    AnsiConsole.WriteLine("  shelfforge repair-xhtml <input.epub> <output.epub> [--no-alt] [--no-blockquote] [--no-nav-anchors] [--keep-epub-type] [--keep-epub2-elements] [--keep-epub2-attributes] [--keep-broken-stylesheets] [--keep-invalid-hrefs] [--default-alt <text>]");
    AnsiConsole.WriteLine("  shelfforge normalize-css <input.epub> <output.epub> [--href Styles/shelfforge.css] [--inject-before]");
    AnsiConsole.WriteLine("  shelfforge validate <file-or-folder> [--epubcheck <path-to-epubcheck.jar-or-command>] [--java <java-command>] [--fail-on-warnings]");
    AnsiConsole.WriteLine("  shelfforge normalize-cover <input.epub> <output.epub> [--width 1600] [--height 2560] [--quality 90]");
    AnsiConsole.WriteLine("  shelfforge normalize-cover-batch <input-folder> <output-folder> [--width 1600] [--height 2560] [--quality 90] [--overwrite] [--no-recursive] [--flat] [--report <report.json>]");
    AnsiConsole.WriteLine();
    AnsiConsole.WriteLine("Examples:");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- analyze \"D:\\Books\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- analyze-content \"D:\\Books\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- inspect-css \"D:\\Books\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- inspect-navigation \"D:\\Books\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- clean \"D:\\Books\\Book.epub\" \"D:\\Books\\Clean\\Book.epub\" --epubcheck \"C:\\Tools\\epubcheck-5.3.0\\epubcheck.jar\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- clean-batch \"D:\\Books\\Input\" \"D:\\Books\\Output\" --epubcheck \"C:\\Tools\\epubcheck-5.3.0\\epubcheck.jar\" --report \"D:\\Books\\Reports\\clean-report.json\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- normalize-navigation \"D:\\Books\\Book.epub\" \"D:\\Books\\Clean\\Book.epub\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- normalize-css \"D:\\Books\\Book.epub\" \"D:\\Books\\Clean\\Book.epub\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- repair-xhtml \"D:\\Books\\Book.epub\" \"D:\\Books\\Clean\\Book.epub\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- validate \"D:\\Books\\Book.epub\" --epubcheck \"C:\\Tools\\epubcheck\\epubcheck.jar\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- normalize-cover \"D:\\Books\\Book.epub\" \"D:\\Books\\Clean\\Book.epub\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- normalize-cover-batch \"D:\\Books\\Input\" \"D:\\Books\\Output\"");
}

static int PrintUnknownCommand(string command)
{
    AnsiConsole.MarkupLineInterpolated($"[red]Unknown command:[/] {command}");
    PrintUsage();
    return 1;
}

static void PrintSingleResult(EpubAnalysisResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge EPUB Analysis[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("File", Escape(result.FilePath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("Healthy", result.IsHealthy ? "[green]Yes[/]" : "[yellow]No[/]");
    table.AddRow("Title", Escape(result.Title));
    table.AddRow("Author", Escape(result.Author));
    table.AddRow("Language", Escape(result.Language));
    table.AddRow("Publisher", Escape(result.Publisher));
    table.AddRow("EPUB Version", Escape(result.EpubVersion));
    table.AddRow("Container", Escape(result.ContainerPath));
    table.AddRow("OPF Path", Escape(result.OpfPath));
    table.AddRow("Cover ID", Escape(result.Cover?.Id));
    table.AddRow("Cover Href", Escape(result.Cover?.Href));
    table.AddRow("Cover Path", Escape(result.Cover?.ArchivePath));
    table.AddRow("Cover Media Type", Escape(result.Cover?.MediaType));
    table.AddRow("Cover Size", FormatCoverSize(result));

    AnsiConsole.Write(table);
    PrintDiagnostics(result.Diagnostics);
}

static void PrintDirectorySummary(List<EpubAnalysisResult> results)
{
    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("Title")
        .AddColumn("Author")
        .AddColumn("Lang")
        .AddColumn("Cover")
        .AddColumn("Warnings")
        .AddColumn("Errors")
        .AddColumn("File");

    foreach (var result in results)
    {
        var status = result.HasErrors
            ? "[red]ERROR[/]"
            : result.HasWarnings
                ? "[yellow]WARN[/]"
                : "[green]OK[/]";

        var warningCount = result.Diagnostics.Count(x => x.Severity == DiagnosticSeverity.Warning);
        var errorCount = result.Diagnostics.Count(x => x.Severity == DiagnosticSeverity.Error);

        table.AddRow(
            status,
            Escape(result.Title),
            Escape(result.Author),
            Escape(result.Language),
            FormatCoverSize(result),
            warningCount.ToString(),
            errorCount.ToString(),
            Escape(Path.GetFileName(result.FilePath)));
    }

    AnsiConsole.Write(table);

    var total = results.Count;
    var healthy = results.Count(x => x.IsHealthy);
    var withWarnings = results.Count(x => x.HasWarnings && !x.HasErrors);
    var withErrors = results.Count(x => x.HasErrors);
    var warnings = results.Sum(x => x.Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning));
    var errors = results.Sum(x => x.Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error));

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLineInterpolated($"Total EPUBs: [bold]{total}[/]");
    AnsiConsole.MarkupLineInterpolated($"Healthy: [green]{healthy}[/]");
    AnsiConsole.MarkupLineInterpolated($"With warnings: [yellow]{withWarnings}[/]");
    AnsiConsole.MarkupLineInterpolated($"With errors: [red]{withErrors}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total warnings: [yellow]{warnings}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total errors: [red]{errors}[/]");
}

static void PrintSingleContentAnalysisResult(EpubContentAnalysisResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge EPUB Content Analysis[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("File", Escape(result.FilePath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("OPF Path", Escape(result.OpfPath));
    table.AddRow("EPUB Version", Escape(result.EpubVersion));
    table.AddRow("Fixed Layout", result.IsFixedLayout ? "[yellow]Yes[/]" : "[green]No[/]");
    table.AddRow("Risk Level", FormatRiskLevel(result.RiskLevel));
    table.AddRow("Recommended Profile", FormatProfileRecommendation(result.RecommendedProfile));
    table.AddRow("Manifest Items", result.ManifestItemCount.ToString());
    table.AddRow("Spine Items", result.SpineItemCount.ToString());
    table.AddRow("Spine XHTML Documents", result.SpineContentDocumentCount.ToString());
    table.AddRow("XHTML Resources", result.XhtmlResourceCount.ToString());
    table.AddRow("CSS Resources", result.CssResourceCount.ToString());
    table.AddRow("Images", result.ImageResourceCount.ToString());
    table.AddRow("Fonts", result.FontResourceCount.ToString());
    table.AddRow("Script Resources", result.ScriptResourceCount.ToString());
    table.AddRow("nav.xhtml", Escape(result.NavDocumentPath));
    table.AddRow("toc.ncx", Escape(result.NcxPath));
    table.AddRow("NCX Nav Points", result.NcxNavPointCount.ToString());
    table.AddRow("Parsed XHTML", result.ParsedXhtmlCount.ToString());
    table.AddRow("Unreadable XHTML", result.UnreadableXhtmlCount.ToString());
    table.AddRow("Inline Styles", result.InlineStyleAttributeCount.ToString());
    table.AddRow("Stylesheet Links", result.StylesheetLinkCount.ToString());
    table.AddRow("Calibre Classes", result.CalibreClassReferenceCount.ToString());
    table.AddRow("Headings", result.HeadingElementCount.ToString());
    table.AddRow("Spine Docs With Title", result.SpineDocumentsWithTitleElementCount.ToString());
    table.AddRow("Class/Id Heading Candidates", result.DetectedHeadingCandidateCount.ToString());
    table.AddRow("Docs With Heading/Title", result.SpineDocumentsWithHeadingCandidateCount.ToString());
    table.AddRow("Docs Without Heading/Title", result.SpineDocumentsWithoutHeadingOrTitleCount.ToString());
    table.AddRow("Docs Without Real h1-h6", result.SpineDocumentsWithoutHeadingCount.ToString());
    table.AddRow("Inline Images", result.ImageElementCount.ToString());
    table.AddRow("Tables", result.TableElementCount.ToString());
    table.AddRow("SVG", result.SvgElementCount.ToString());
    table.AddRow("MathML", result.MathElementCount.ToString());
    table.AddRow("Script Elements", result.ScriptElementCount.ToString());

    AnsiConsole.Write(table);

    PrintDiagnostics(result.Diagnostics);
}

static void PrintContentAnalysisDirectorySummary(List<EpubContentAnalysisResult> results)
{
    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("Risk")
        .AddColumn("Profile")
        .AddColumn("Spine")
        .AddColumn("CSS")
        .AddColumn("Inline")
        .AddColumn("Calibre")
        .AddColumn("Nav/NCX")
        .AddColumn("File");

    foreach (var result in results)
    {
        var status = result.HasErrors
            ? "[red]ERROR[/]"
            : result.HasWarnings
                ? "[yellow]WARN[/]"
                : "[green]OK[/]";

        table.AddRow(
            status,
            FormatRiskLevel(result.RiskLevel),
            FormatProfileRecommendation(result.RecommendedProfile),
            result.SpineItemCount.ToString(),
            result.CssResourceCount.ToString(),
            result.InlineStyleAttributeCount.ToString(),
            result.CalibreClassReferenceCount.ToString(),
            result.HasAnyNavigation ? "[green]Yes[/]" : "[yellow]No[/]",
            Escape(Path.GetFileName(result.FilePath)));
    }

    AnsiConsole.Write(table);

    var total = results.Count;
    var lowRisk = results.Count(x => x.RiskLevel == EpubContentRiskLevel.Low);
    var mediumRisk = results.Count(x => x.RiskLevel == EpubContentRiskLevel.Medium);
    var highRisk = results.Count(x => x.RiskLevel == EpubContentRiskLevel.High);
    var standard = results.Count(x => x.RecommendedProfile == EpubContentProfileRecommendation.Standard);
    var conservative = results.Count(x => x.RecommendedProfile == EpubContentProfileRecommendation.Conservative);
    var skip = results.Count(x => x.RecommendedProfile == EpubContentProfileRecommendation.Skip);

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLineInterpolated($"Total EPUBs: [bold]{total}[/]");
    AnsiConsole.MarkupLineInterpolated($"Low risk: [green]{lowRisk}[/]");
    AnsiConsole.MarkupLineInterpolated($"Medium risk: [yellow]{mediumRisk}[/]");
    AnsiConsole.MarkupLineInterpolated($"High risk: [red]{highRisk}[/]");
    AnsiConsole.MarkupLineInterpolated($"Standard profile: [green]{standard}[/]");
    AnsiConsole.MarkupLineInterpolated($"Conservative profile: [yellow]{conservative}[/]");
    AnsiConsole.MarkupLineInterpolated($"Skip recommended: [red]{skip}[/]");
}

static void PrintSingleCssAnalysisResult(EpubCssAnalysisResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge CSS Inspection[/]").RuleStyle("grey"));

    var summary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    summary.AddRow("File", Escape(result.FilePath));
    summary.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    summary.AddRow("OPF Path", Escape(result.OpfPath));
    summary.AddRow("EPUB Version", Escape(result.EpubVersion));
    summary.AddRow("CSS Resources", result.CssResourceCount.ToString());
    summary.AddRow("Parsed CSS", result.ParsedCssResourceCount.ToString());
    summary.AddRow("Unreadable CSS", result.UnreadableCssResourceCount.ToString());
    summary.AddRow("XHTML Resources", result.XhtmlResourceCount.ToString());
    summary.AddRow("Parsed XHTML", result.ParsedXhtmlResourceCount.ToString());
    summary.AddRow("Stylesheet Links", result.StylesheetLinkCount.ToString());
    summary.AddRow("Class Attributes", result.ClassAttributeCount.ToString());
    summary.AddRow("Class References", result.ClassReferenceCount.ToString());
    summary.AddRow("Unique XHTML Classes", result.UniqueClassReferenceCount.ToString());
    summary.AddRow("Unique CSS Classes", result.UniqueCssClassSelectorCount.ToString());
    summary.AddRow("Calibre Class References", result.CalibreClassReferenceCount.ToString());
    summary.AddRow("Missing CSS Classes", result.MissingCssClassCount.ToString());
    summary.AddRow("Unused CSS Classes", result.UnusedCssClassCount.ToString());

    AnsiConsole.Write(summary);

    PrintDiagnostics(result.Diagnostics);

    if (result.CssResources.Count > 0)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]CSS Resources[/]");

        var cssTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Path")
            .AddColumn("Size")
            .AddColumn("Selectors")
            .AddColumn("Class Selectors");

        foreach (var resource in result.CssResources)
        {
            cssTable.AddRow(
                Escape(resource.ArchivePath),
                resource.SizeBytes.ToString(),
                resource.SelectorCount.ToString(),
                resource.ClassSelectorCount.ToString());
        }

        AnsiConsole.Write(cssTable);
    }

    var topClasses = result.Classes
        .Where(x => x.IsUsedInXhtml)
        .OrderByDescending(x => x.XhtmlReferenceCount)
        .ThenBy(x => x.ClassName, StringComparer.OrdinalIgnoreCase)
        .Take(25)
        .ToList();

    if (topClasses.Count == 0)
        return;

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[bold]Top XHTML Classes[/]");

    var classTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Class")
        .AddColumn("Kind")
        .AddColumn("XHTML Uses")
        .AddColumn("CSS Selectors")
        .AddColumn("Calibre")
        .AddColumn("Declaration");

    foreach (var cssClass in topClasses)
    {
        classTable.AddRow(
            Escape(cssClass.ClassName),
            FormatCssClassKind(cssClass.Kind),
            cssClass.XhtmlReferenceCount.ToString(),
            cssClass.CssSelectorCount.ToString(),
            cssClass.IsCalibreClass ? "[yellow]Yes[/]" : "[grey]No[/]",
            Escape(cssClass.DeclarationPreview));
    }

    AnsiConsole.Write(classTable);
}

static void PrintCssDirectorySummary(List<EpubCssAnalysisResult> results)
{
    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("CSS")
        .AddColumn("Classes")
        .AddColumn("Calibre")
        .AddColumn("Missing")
        .AddColumn("Unused")
        .AddColumn("File");

    foreach (var result in results)
    {
        var status = result.HasErrors
            ? "[red]ERROR[/]"
            : result.HasWarnings
                ? "[yellow]WARN[/]"
                : "[green]OK[/]";

        table.AddRow(
            status,
            result.CssResourceCount.ToString(),
            result.UniqueClassReferenceCount.ToString(),
            result.CalibreClassReferenceCount.ToString(),
            result.MissingCssClassCount.ToString(),
            result.UnusedCssClassCount.ToString(),
            Escape(Path.GetFileName(result.FilePath)));
    }

    AnsiConsole.Write(table);

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLineInterpolated($"Total EPUBs: [bold]{results.Count}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total CSS files: [bold]{results.Sum(x => x.CssResourceCount)}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total class references: [bold]{results.Sum(x => x.ClassReferenceCount)}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total Calibre class references: [yellow]{results.Sum(x => x.CalibreClassReferenceCount)}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total missing CSS classes: [yellow]{results.Sum(x => x.MissingCssClassCount)}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total unused CSS classes: [grey]{results.Sum(x => x.UnusedCssClassCount)}[/]");
}

static void PrintSingleNavigationAnalysisResult(EpubNavigationAnalysisResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge Navigation Inspection[/]").RuleStyle("grey"));

    var summary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    summary.AddRow("File", Escape(result.FilePath));
    summary.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    summary.AddRow("OPF Path", Escape(result.OpfPath));
    summary.AddRow("EPUB Version", Escape(result.EpubVersion));
    summary.AddRow("nav.xhtml", Escape(result.NavDocumentPath));
    summary.AddRow("toc.ncx", Escape(result.NcxPath));
    summary.AddRow("Manifest Items", result.ManifestItemCount.ToString());
    summary.AddRow("Spine Items", result.SpineItemCount.ToString());
    summary.AddRow("Spine Content Docs", result.SpineContentDocumentCount.ToString());
    summary.AddRow("Spine Directly Covered", result.SpineItemsCoveredByNavigationCount.ToString());
    summary.AddRow("Direct Coverage", FormatPercent(result.DirectSpineNavigationCoveragePercent));
    summary.AddRow("nav.xhtml Entries", result.NavDocumentEntryCount.ToString());
    summary.AddRow("NCX Entries", result.NcxEntryCount.ToString());
    summary.AddRow("Total Nav Entries", result.TotalNavigationEntryCount.ToString());
    summary.AddRow("Missing Targets", result.MissingTargetCount.ToString());
    summary.AddRow("Duplicate Targets", result.DuplicateTargetCount.ToString());
    summary.AddRow("Spine Missing From Nav", result.SpineItemsMissingFromNavigationCount.ToString());
    summary.AddRow("Nav Entries Outside Spine", result.NavigationEntriesOutsideSpineCount.ToString());

    AnsiConsole.Write(summary);

    PrintDiagnostics(result.Diagnostics);

    var missingSpineItems = result.SpineItemsMissingFromNavigation
        .Take(30)
        .ToList();

    if (missingSpineItems.Count > 0)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Spine Items Not Directly Referenced By Navigation[/]");

        var missingTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Order")
            .AddColumn("Path")
            .AddColumn("Linear");

        foreach (var item in missingSpineItems)
        {
            missingTable.AddRow(
                item.Order.ToString(),
                Escape(item.ArchivePath),
                item.Linear ? "[green]Yes[/]" : "[yellow]No[/]");
        }

        AnsiConsole.Write(missingTable);

        if (result.SpineItemsMissingFromNavigation.Count > missingSpineItems.Count)
        {
            AnsiConsole.MarkupLineInterpolated(
                $"[grey]Showing {missingSpineItems.Count} of {result.SpineItemsMissingFromNavigation.Count} missing spine items.[/]");
        }
    }

    var entries = result.Entries
        .Take(30)
        .ToList();

    if (entries.Count == 0)
        return;

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[bold]Navigation Entries[/]");

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Source")
        .AddColumn("Depth")
        .AddColumn("Label")
        .AddColumn("Target")
        .AddColumn("Exists")
        .AddColumn("In Spine");

    foreach (var entry in entries)
    {
        table.AddRow(
            Escape(entry.Source.ToString()),
            entry.Depth.ToString(),
            Escape(entry.Label),
            Escape(entry.TargetWithFragment),
            entry.TargetExists ? "[green]Yes[/]" : "[red]No[/]",
            entry.TargetInSpine ? "[green]Yes[/]" : "[yellow]No[/]");
    }

    AnsiConsole.Write(table);
}

static void PrintNavigationDirectorySummary(List<EpubNavigationAnalysisResult> results)
{
    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("EPUB")
        .AddColumn("Nav")
        .AddColumn("NCX")
        .AddColumn("Spine")
        .AddColumn("Entries")
        .AddColumn("Coverage")
        .AddColumn("Missing")
        .AddColumn("Outside")
        .AddColumn("File");

    foreach (var result in results)
    {
        var status = result.HasErrors
            ? "[red]ERROR[/]"
            : result.HasWarnings
                ? "[yellow]WARN[/]"
                : "[green]OK[/]";

        table.AddRow(
            status,
            Escape(result.EpubVersion),
            result.HasNavDocument ? "[green]Yes[/]" : "[grey]No[/]",
            result.HasNcx ? "[green]Yes[/]" : "[grey]No[/]",
            result.SpineContentDocumentCount.ToString(),
            result.TotalNavigationEntryCount.ToString(),
            FormatPercent(result.DirectSpineNavigationCoveragePercent),
            result.MissingTargetCount.ToString(),
            result.NavigationEntriesOutsideSpineCount.ToString(),
            Escape(Path.GetFileName(result.FilePath)));
    }

    AnsiConsole.Write(table);
    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLineInterpolated($"Total EPUBs: [bold]{results.Count}[/]");
    AnsiConsole.MarkupLineInterpolated($"With nav.xhtml: [green]{results.Count(x => x.HasNavDocument)}[/]");
    AnsiConsole.MarkupLineInterpolated($"With toc.ncx: [green]{results.Count(x => x.HasNcx)}[/]");
    AnsiConsole.MarkupLineInterpolated($"Missing targets: [yellow]{results.Sum(x => x.MissingTargetCount)}[/]");
    AnsiConsole.MarkupLineInterpolated($"Spine docs missing from navigation: [yellow]{results.Sum(x => x.SpineItemsMissingFromNavigationCount)}[/]");
}

static void PrintCleanPipelineResult(CleanPipelineResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge Clean Pipeline[/]").RuleStyle("grey"));

    var summary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    summary.AddRow("Input", Escape(result.InputPath));
    summary.AddRow("Output", Escape(result.OutputPath));
    summary.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    summary.AddRow("Successful", result.Successful ? "[green]Yes[/]" : "[yellow]No[/]");
    summary.AddRow("Output Written", result.OutputWritten ? "[green]Yes[/]" : "[grey]No[/]");
    summary.AddRow("Validation Completed", result.ValidationCompleted ? "[green]Yes[/]" : "[grey]No[/]");
    summary.AddRow("Validation Valid", result.ValidationValid ? "[green]Yes[/]" : "[yellow]No[/]");
    summary.AddRow("Validation Errors", result.ValidationErrorCount.ToString());
    summary.AddRow("Validation Warnings", result.ValidationWarningCount.ToString());

    if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        summary.AddRow("Error", Escape(result.ErrorMessage));

    AnsiConsole.Write(summary);

    if (result.Steps.Count == 0)
        return;

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[bold]Pipeline Steps[/]");

    var steps = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Step")
        .AddColumn("Completed")
        .AddColumn("Successful")
        .AddColumn("Details")
        .AddColumn("Error");

    foreach (var step in result.Steps)
    {
        steps.AddRow(
            Escape(step.Name),
            step.Completed ? "[green]Yes[/]" : "[grey]No[/]",
            step.Successful ? "[green]Yes[/]" : "[red]No[/]",
            Escape(step.Details),
            Escape(step.ErrorMessage));
    }

    AnsiConsole.Write(steps);
}

static void PrintCleanBatchResult(CleanBatchResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge Clean Batch[/]").RuleStyle("grey"));

    var summary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    summary.AddRow("Input Directory", Escape(result.InputDirectory));
    summary.AddRow("Output Directory", Escape(result.OutputDirectory));
    summary.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    summary.AddRow("Total", result.TotalCount.ToString());
    summary.AddRow("Cleaned", $"[green]{result.CleanedCount}[/]");
    summary.AddRow("Skipped", $"[yellow]{result.SkippedCount}[/]");
    summary.AddRow("Failed", $"[red]{result.FailedCount}[/]");
    summary.AddRow("Valid", $"[green]{result.ValidCount}[/]");
    summary.AddRow("Invalid", $"[red]{result.InvalidCount}[/]");

    AnsiConsole.Write(summary);

    if (result.Items.Count == 0)
        return;

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("Valid")
        .AddColumn("Errors")
        .AddColumn("Warnings")
        .AddColumn("File")
        .AddColumn("Output")
        .AddColumn("Error");

    foreach (var item in result.Items)
    {
        var status = item.Status switch
        {
            CleanBatchItemStatus.Cleaned => "[green]OK[/]",
            CleanBatchItemStatus.Skipped => "[yellow]SKIP[/]",
            CleanBatchItemStatus.Failed => "[red]FAIL[/]",
            _ => Escape(item.Status.ToString())
        };

        table.AddRow(
            status,
            item.ValidationValid ? "[green]Yes[/]" : "[yellow]No[/]",
            item.ValidationErrorCount.ToString(),
            item.ValidationWarningCount.ToString(),
            Escape(Path.GetFileName(item.InputPath)),
            Escape(item.OutputPath),
            Escape(item.ErrorMessage));
    }

    AnsiConsole.Write(table);

    var failedValidationMessages = result.Items
        .Where(x => x.ValidationMessages.Count > 0)
        .SelectMany(item => item.ValidationMessages
            .Take(3)
            .Select(message => new
            {
                item.InputPath,
                Message = message
            }))
        .ToList();

    if (failedValidationMessages.Count > 0)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Validation Messages[/]");

        var messagesTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("File")
            .AddColumn("Severity")
            .AddColumn("Code")
            .AddColumn("Location")
            .AddColumn("Message");

        foreach (var item in failedValidationMessages)
        {
            messagesTable.AddRow(
                Escape(Path.GetFileName(item.InputPath)),
                Escape(item.Message.Severity),
                Escape(item.Message.Code),
                Escape(item.Message.Location),
                Escape(item.Message.Message));
        }

        AnsiConsole.Write(messagesTable);
    }
}

static void PrintNavigationNormalizationResult(EpubNavigationNormalizationResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge Navigation Normalization[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("Input", Escape(result.InputPath));
    table.AddRow("Output", Escape(result.OutputPath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("Successful", result.IsSuccessful ? "[green]Yes[/]" : "[yellow]No[/]");
    table.AddRow("OPF Path", Escape(result.OpfPath));
    table.AddRow("EPUB Version", Escape(result.EpubVersion));
    table.AddRow("toc.ncx", Escape(result.NcxPath));
    table.AddRow("NCX Updated", result.NcxUpdated ? "[green]Yes[/]" : "[grey]No[/]");
    table.AddRow("Nav Points", result.NavPointCount.ToString());
    table.AddRow("Labels Normalized", result.LabelsNormalizedCount.ToString());
    table.AddRow("PlayOrder Updated", result.PlayOrderUpdatedCount.ToString());
    table.AddRow("Missing IDs Fixed", result.MissingIdFixedCount.ToString());
    table.AddRow("Duplicate IDs Fixed", result.DuplicateIdFixedCount.ToString());
    table.AddRow("Content Src Normalized", result.ContentSrcNormalizedCount.ToString());
    table.AddRow("Missing Targets", result.MissingTargetCount.ToString());
    table.AddRow("Missing Targets Removed", result.MissingTargetsRemovedCount.ToString());
    table.AddRow("Duplicate Targets", result.DuplicateTargetCount.ToString());
    table.AddRow("Duplicate Targets Removed", result.DuplicateTargetsRemovedCount.ToString());

    AnsiConsole.Write(table);

    PrintDiagnostics(result.Diagnostics);
}

static void PrintCssNormalizationResult(EpubCssNormalizationResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge CSS Normalization[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("Input", Escape(result.InputPath));
    table.AddRow("Output", Escape(result.OutputPath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("Successful", result.IsSuccessful ? "[green]Yes[/]" : "[yellow]No[/]");
    table.AddRow("OPF Path", Escape(result.OpfPath));
    table.AddRow("Stylesheet Path", Escape(result.StylesheetArchivePath));
    table.AddRow("Manifest Updated", result.ManifestUpdated ? "[green]Yes[/]" : "[grey]No[/]");
    table.AddRow("XHTML Resources", result.XhtmlResourceCount.ToString());
    table.AddRow("Updated XHTML", result.UpdatedXhtmlCount.ToString());
    table.AddRow("Already Linked XHTML", result.AlreadyLinkedXhtmlCount.ToString());

    AnsiConsole.Write(table);

    PrintDiagnostics(result.Diagnostics);
}

static void PrintXhtmlRepairResult(EpubXhtmlRepairResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge XHTML Repair[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("Input", Escape(result.InputPath));
    table.AddRow("Output", Escape(result.OutputPath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("Successful", result.IsSuccessful ? "[green]Yes[/]" : "[yellow]No[/]");
    table.AddRow("OPF Path", Escape(result.OpfPath));
    table.AddRow("XHTML Resources", result.XhtmlResourceCount.ToString());
    table.AddRow("Parsed XHTML", result.ParsedXhtmlCount.ToString());
    table.AddRow("Updated XHTML", result.UpdatedXhtmlCount.ToString());
    table.AddRow("Missing Alt Fixed", result.MissingAltFixedCount.ToString());
    table.AddRow("Blockquotes Fixed", result.BlockquoteFixedCount.ToString());
    table.AddRow("Empty Nav Anchors Fixed", result.EmptyNavigationAnchorFixedCount.ToString());
    table.AddRow("Duplicate IDs Fixed", result.DuplicateIdFixedCount.ToString());
    table.AddRow("epub:type Removed", result.EpubTypeAttributeRemovedCount.ToString());
    table.AddRow("OPF SVG Properties Fixed", result.OpfSvgPropertyFixedCount.ToString());
    table.AddRow("Invalid Role Refines Removed", result.InvalidOpfRoleRefinementRemovedCount.ToString());
    table.AddRow("Page Progression Removed", result.OpfPageProgressionDirectionRemovedCount.ToString());
    table.AddRow("EPUB Version", Escape(result.EpubVersion));
    table.AddRow("Orphaned Meta Refines Removed", result.OrphanedOpfMetaRefinementRemovedCount.ToString());
    table.AddRow("Unsupported EPUB2 Elements Replaced", result.UnsupportedEpub2ElementReplacedCount.ToString());
    table.AddRow("Unsupported EPUB2 Attributes Removed", result.UnsupportedEpub2AttributeRemovedCount.ToString());
    table.AddRow("Broken Stylesheet Links Removed", result.BrokenStylesheetLinkRemovedCount.ToString());
    table.AddRow("Invalid Hrefs Fixed", result.InvalidHrefFixedCount.ToString());
    table.AddRow("Invalid XML IDs Fixed", result.InvalidXmlIdFixedCount.ToString());
    table.AddRow("OPF Fragment References Fixed", result.OpfFragmentReferenceFixedCount.ToString());
    table.AddRow("XHTML Fragment References Fixed", result.XhtmlFragmentReferenceFixedCount.ToString());

    AnsiConsole.Write(table);

    PrintDiagnostics(result.Diagnostics);
}

static void PrintSingleValidationResult(EpubCheckResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge EPUBCheck Validation[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("File", Escape(result.FilePath));
    table.AddRow("Tool", Escape(result.ToolPath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("Valid", result.IsValid ? "[green]Yes[/]" : "[yellow]No[/]");
    table.AddRow("Exit Code", result.ExitCode.ToString());
    table.AddRow("Errors", result.ErrorCount.ToString());
    table.AddRow("Warnings", result.WarningCount.ToString());

    AnsiConsole.Write(table);

    PrintDiagnostics(result.Diagnostics);
    PrintEpubCheckMessages(result.Messages);
}

static void PrintValidationDirectorySummary(List<EpubCheckResult> results)
{
    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("Errors")
        .AddColumn("Warnings")
        .AddColumn("Exit")
        .AddColumn("File");

    foreach (var result in results)
    {
        var status = result.HasErrors
            ? "[red]ERROR[/]"
            : result.HasWarnings
                ? "[yellow]WARN[/]"
                : "[green]OK[/]";

        table.AddRow(
            status,
            result.ErrorCount.ToString(),
            result.WarningCount.ToString(),
            result.ExitCode.ToString(),
            Escape(Path.GetFileName(result.FilePath)));
    }

    AnsiConsole.Write(table);

    var total = results.Count;
    var valid = results.Count(x => x.IsValid);
    var withWarnings = results.Count(x => x.HasWarnings && !x.HasErrors);
    var withErrors = results.Count(x => x.HasErrors);
    var warnings = results.Sum(x => x.WarningCount);
    var errors = results.Sum(x => x.ErrorCount);

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLineInterpolated($"Total EPUBs: [bold]{total}[/]");
    AnsiConsole.MarkupLineInterpolated($"Valid: [green]{valid}[/]");
    AnsiConsole.MarkupLineInterpolated($"With warnings: [yellow]{withWarnings}[/]");
    AnsiConsole.MarkupLineInterpolated($"With errors: [red]{withErrors}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total warnings: [yellow]{warnings}[/]");
    AnsiConsole.MarkupLineInterpolated($"Total errors: [red]{errors}[/]");
}

static void PrintEpubCheckMessages(List<EpubCheckMessage> messages)
{
    if (messages.Count == 0)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[green]No EPUBCheck messages.[/]");
        return;
    }

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[bold]EPUBCheck Messages[/]");

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Severity")
        .AddColumn("Code")
        .AddColumn("Message")
        .AddColumn("Location");

    foreach (var message in messages)
    {
        var severity = message.Severity.ToUpperInvariant() switch
        {
            "FATAL" or "ERROR" => "[red]Error[/]",
            "WARNING" => "[yellow]Warning[/]",
            "INFO" or "HINT" or "USAGE" => "[grey]Info[/]",
            _ => Escape(message.Severity)
        };

        table.AddRow(
            severity,
            Escape(message.Code),
            Escape(message.Message),
            Escape(message.DisplayLocation));
    }

    AnsiConsole.Write(table);
}

static void PrintCoverNormalizationResult(EpubCoverNormalizationResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge Cover Normalization[/]").RuleStyle("grey"));

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    table.AddRow("Input", Escape(result.InputPath));
    table.AddRow("Output", Escape(result.OutputPath));
    table.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    table.AddRow("Successful", result.IsSuccessful ? "[green]Yes[/]" : "[yellow]No[/]");
    table.AddRow("OPF Path", Escape(result.OpfPath));
    table.AddRow("Cover Path", Escape(result.CoverArchivePath));
    table.AddRow("Original Size", FormatSize(result.OriginalWidth, result.OriginalHeight));
    table.AddRow("New Size", FormatSize(result.NewWidth, result.NewHeight));

    AnsiConsole.Write(table);

    PrintDiagnostics(result.Diagnostics);
}

static void PrintCoverBatchNormalizationResult(EpubCoverBatchNormalizationResult result)
{
    AnsiConsole.Write(new Rule("[bold]ShelfForge Batch Cover Normalization[/]").RuleStyle("grey"));

    var summary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Field")
        .AddColumn("Value");

    summary.AddRow("Input Directory", Escape(result.InputDirectory));
    summary.AddRow("Output Directory", Escape(result.OutputDirectory));
    summary.AddRow("Completed", result.Completed ? "[green]Yes[/]" : "[red]No[/]");
    summary.AddRow("Successful", result.IsSuccessful ? "[green]Yes[/]" : "[yellow]No[/]");
    summary.AddRow("Total", result.TotalCount.ToString());
    summary.AddRow("Normalized", $"[green]{result.NormalizedCount}[/]");
    summary.AddRow("Skipped", $"[yellow]{result.SkippedCount}[/]");
    summary.AddRow("Failed", $"[red]{result.FailedCount}[/]");

    AnsiConsole.Write(summary);

    PrintDiagnostics(result.Diagnostics);

    if (result.Items.Count == 0)
        return;

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Status")
        .AddColumn("Original")
        .AddColumn("New")
        .AddColumn("File")
        .AddColumn("Output");

    foreach (var item in result.Items)
    {
        var status = item.Status switch
        {
            EpubCoverBatchItemStatus.Normalized => "[green]OK[/]",
            EpubCoverBatchItemStatus.Skipped => "[yellow]SKIP[/]",
            EpubCoverBatchItemStatus.Failed => "[red]FAIL[/]",
            _ => Escape(item.Status.ToString())
        };

        table.AddRow(
            status,
            FormatSize(item.OriginalWidth, item.OriginalHeight),
            FormatSize(item.NewWidth, item.NewHeight),
            Escape(Path.GetFileName(item.InputPath)),
            Escape(item.OutputPath));
    }

    AnsiConsole.Write(table);

    var failedItems = result.Items
        .Where(x => x.Status == EpubCoverBatchItemStatus.Failed)
        .ToList();

    if (failedItems.Count == 0)
        return;

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[bold red]Failed Items[/]");

    foreach (var item in failedItems)
    {
        AnsiConsole.MarkupLineInterpolated($"[red]{Markup.Escape(Path.GetFileName(item.InputPath))}[/]: {Markup.Escape(item.ErrorMessage ?? "Unknown error")}");
        PrintDiagnostics(item.Diagnostics);
    }
}

static void PrintDiagnostics(List<DiagnosticMessage> diagnostics)
{
    if (diagnostics.Count == 0)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[green]No diagnostics.[/]");
        return;
    }

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[bold]Diagnostics[/]");

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Severity")
        .AddColumn("Code")
        .AddColumn("Message")
        .AddColumn("Location");

    foreach (var diagnostic in diagnostics)
    {
        var severity = diagnostic.Severity switch
        {
            DiagnosticSeverity.Info => "[grey]Info[/]",
            DiagnosticSeverity.Warning => "[yellow]Warning[/]",
            DiagnosticSeverity.Error => "[red]Error[/]",
            _ => diagnostic.Severity.ToString()
        };

        table.AddRow(
            severity,
            Escape(diagnostic.Code),
            Escape(diagnostic.Message),
            Escape(diagnostic.Location));
    }

    AnsiConsole.Write(table);
}

#endregion

#region Utilities

static int GetIntOption(string[] args, string optionName, int defaultValue)
{
    for (var i = 0; i < args.Length; i++)
    {
        if (!string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase)) continue;

        var valueIndex = i + 1;
        if (valueIndex >= args.Length) return defaultValue;
        if (int.TryParse(args[valueIndex], out var value)) return value;
        return defaultValue;
    }

    return defaultValue;
}

static string GetStringOption(string[] args, string optionName, string defaultValue)
{
    for (var i = 0; i < args.Length; i++)
    {
        if (!string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
            continue;

        var valueIndex = i + 1;
        if (valueIndex >= args.Length) return defaultValue;

        return string.IsNullOrWhiteSpace(args[valueIndex])
            ? defaultValue
            : args[valueIndex];
    }

    return defaultValue;
}

static bool HasFlag(string[] args, string flagName)
{
    return args.Any(x => string.Equals(x, flagName, StringComparison.OrdinalIgnoreCase));
}

static string BuildCleanBatchOutputPath(string inputDirectory, string outputDirectory, string inputPath, bool flatten)
{
    if (flatten)
    {
        return Path.Combine(outputDirectory, Path.GetFileName(inputPath));
    }

    var relativePath = Path.GetRelativePath(inputDirectory, inputPath);
    return Path.Combine(outputDirectory, relativePath);
}

static async Task WriteCleanBatchReportAsync(CleanBatchResult result, string reportPath)
{
    var directory = Path.GetDirectoryName(Path.GetFullPath(reportPath));

    if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
    var options = new JsonSerializerOptions
    {
        WriteIndented = true
    };

    await using var stream = File.Create(reportPath);
    await JsonSerializer.SerializeAsync(stream, result, options);
}

static string FormatPercent(double value)
{
    return $"{value:0.##}%";
}

static string FormatSize(uint? width, uint? height)
{
    if (width is null || height is null) return "[grey]N/A[/]";
    return $"{width}x{height}";
}

static string FormatRiskLevel(EpubContentRiskLevel riskLevel)
{
    return riskLevel switch
    {
        EpubContentRiskLevel.Low => "[green]Low[/]",
        EpubContentRiskLevel.Medium => "[yellow]Medium[/]",
        EpubContentRiskLevel.High => "[red]High[/]",
        _ => Escape(riskLevel.ToString())
    };
}

static string FormatProfileRecommendation(EpubContentProfileRecommendation recommendation)
{
    return recommendation switch
    {
        EpubContentProfileRecommendation.Standard => "[green]Standard[/]",
        EpubContentProfileRecommendation.Conservative => "[yellow]Conservative[/]",
        EpubContentProfileRecommendation.Skip => "[red]Skip[/]",
        _ => Escape(recommendation.ToString())
    };
}

static string FormatCoverSize(EpubAnalysisResult result)
{
    if (result.Cover?.Width is null || result.Cover.Height is null) return "[grey]N/A[/]";
    return $"{result.Cover.Width}x{result.Cover.Height}";
}

static string FormatCssClassKind(EpubCssClassKind kind)
{
    return kind switch
    {
        EpubCssClassKind.Unknown => "[grey]Unknown[/]",
        EpubCssClassKind.BodyOrContainer => "[blue]Container[/]",
        EpubCssClassKind.Paragraph => "[green]Paragraph[/]",
        EpubCssClassKind.Heading => "[purple]Heading[/]",
        EpubCssClassKind.Emphasis => "[italic]Emphasis[/]",
        EpubCssClassKind.Strong => "[bold]Strong[/]",
        EpubCssClassKind.Underline => "[yellow]Underline[/]",
        EpubCssClassKind.PageBreak => "[yellow]PageBreak[/]",
        EpubCssClassKind.Image => "[blue]Image[/]",
        EpubCssClassKind.Centered => "[cyan]Centered[/]",
        EpubCssClassKind.Indent => "[cyan]Indent[/]",
        EpubCssClassKind.Spacing => "[cyan]Spacing[/]",
        _ => Escape(kind.ToString())
    };
}

static string Escape(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return "[grey]N/A[/]";
    return Markup.Escape(value);
}

static void TryDeleteDirectory(string directory)
{
    try
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
    catch
    {
        // Temporary cleanup failure should not fail the CLI command.
    }
}

static CleanPipelineValidationMessage ToCleanValidationMessage(EpubCheckMessage message)
{
    return new CleanPipelineValidationMessage
    {
        Severity = message.Severity.ToString(),
        Code = message.Code,
        Message = message.Message,
        Location = message.DisplayLocation
    };
}

#endregion

#region Clean Result

sealed class CleanPipelineResult
{
    public required string InputPath { get; init; }
    public required string OutputPath { get; init; }
    public bool Completed { get; set; }
    public bool Successful { get; set; }
    public bool OutputWritten { get; set; }
    public bool ValidationCompleted { get; set; }
    public bool ValidationValid { get; set; }
    public int ValidationErrorCount { get; set; }
    public int ValidationWarningCount { get; set; }
    public string? ErrorMessage { get; set; }
    public List<CleanPipelineStepResult> Steps { get; } = [];
    public List<CleanPipelineValidationMessage> ValidationMessages { get; } = [];
}

sealed class CleanPipelineStepResult
{
    public required string Name { get; init; }
    public required string InputPath { get; init; }
    public required string OutputPath { get; init; }
    public bool Completed { get; init; }
    public bool Successful { get; init; }
    public string? Details { get; init; }
    public string? ErrorMessage { get; init; }

    public static CleanPipelineStepResult Failed(string name, string inputPath, string outputPath, string errorMessage)
    {
        return new CleanPipelineStepResult
        {
            Name = name,
            InputPath = inputPath,
            OutputPath = outputPath,
            Completed = false,
            Successful = false,
            ErrorMessage = errorMessage
        };
    }
}

sealed class CleanBatchResult
{
    public required string InputDirectory { get; init; }
    public required string OutputDirectory { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; set; }
    public bool Completed { get; set; }
    public List<CleanBatchItemResult> Items { get; } = [];
    public int TotalCount => Items.Count;
    public int CleanedCount => Items.Count(x => x.Status == CleanBatchItemStatus.Cleaned);
    public int SkippedCount => Items.Count(x => x.Status == CleanBatchItemStatus.Skipped);
    public int FailedCount => Items.Count(x => x.Status == CleanBatchItemStatus.Failed);
    public int ValidCount => Items.Count(x => x.ValidationCompleted && x.ValidationValid);
    public int InvalidCount => Items.Count(x => x.ValidationCompleted && !x.ValidationValid);
}

sealed class CleanBatchItemResult
{
    public required string InputPath { get; init; }
    public required string OutputPath { get; init; }
    public CleanBatchItemStatus Status { get; init; }
    public string? ErrorMessage { get; init; }
    public bool ValidationCompleted { get; init; }
    public bool ValidationValid { get; init; }
    public int ValidationErrorCount { get; init; }
    public int ValidationWarningCount { get; init; }
    public List<CleanPipelineStepResult> Steps { get; init; } = [];
    public List<CleanPipelineValidationMessage> ValidationMessages { get; init; } = [];
}

sealed class CleanPipelineValidationMessage
{
    public required string Severity { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
    public string? Location { get; init; }
}

enum CleanBatchItemStatus
{
    Cleaned,
    Skipped,
    Failed
}

#endregion