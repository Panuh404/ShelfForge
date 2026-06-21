using ShelfForge.Core.Diagnostics;
using ShelfForge.Epub.Analysis;
using Spectre.Console;

if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

var command = args[0].Trim().ToLowerInvariant();
return command switch
{
    "analyze" => await AnalyzeCommandAsync(args),
    _ => PrintUnknownCommand(command)
};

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

static string FormatCoverSize(EpubAnalysisResult result)
{
    if (result.Cover?.Width is null || result.Cover.Height is null) return "[grey]N/A[/]";
    return $"{result.Cover.Width}x{result.Cover.Height}";
}

static string Escape(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return "[grey]N/A[/]";
    return Markup.Escape(value);
}

static int PrintUnknownCommand(string command)
{
    AnsiConsole.MarkupLineInterpolated($"[red]Unknown command:[/] {command}");
    PrintUsage();
    return 1;
}

static void PrintUsage()
{
    AnsiConsole.WriteLine("ShelfForge");
    AnsiConsole.WriteLine();
    AnsiConsole.WriteLine("Usage:");
    AnsiConsole.WriteLine("  shelfforge analyze <file-or-folder>");
    AnsiConsole.WriteLine();
    AnsiConsole.WriteLine("Examples:");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- analyze \"D:\\Books\"");
    AnsiConsole.WriteLine("  dotnet run --project ShelfForge.Cli -- analyze \"D:\\Books\\Book.epub\"");
}