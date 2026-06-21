param(
    [string]$Root = ".",
    [switch]$Apply
)

$ErrorActionPreference = "Stop"

$resolvedRoot = Resolve-Path $Root

Write-Host "Scanning: $resolvedRoot" -ForegroundColor Cyan

$projectFiles = Get-ChildItem -Path $resolvedRoot -Recurse -File -Include *.csproj, *.vbproj, *.fsproj `
    -ErrorAction SilentlyContinue |
    Where-Object {
        $_.FullName -notmatch "\\bin\\" -and
        $_.FullName -notmatch "\\obj\\"
    }

if (-not $projectFiles) {
    Write-Host "No .NET project files found." -ForegroundColor Yellow
    exit 0
}

$foldersToDelete = @()

foreach ($project in $projectFiles) {
    $projectDir = $project.Directory.FullName

    foreach ($folderName in @("bin", "obj")) {
        $target = Join-Path $projectDir $folderName

        if (Test-Path $target) {
            $foldersToDelete += Get-Item $target
        }
    }
}

$foldersToDelete = $foldersToDelete | Sort-Object FullName -Unique

if (-not $foldersToDelete) {
    Write-Host "No bin/obj folders found." -ForegroundColor Green
    exit 0
}

Write-Host ""
Write-Host "Folders found:" -ForegroundColor Yellow

foreach ($folder in $foldersToDelete) {
    Write-Host "  $($folder.FullName)"
}

Write-Host ""

if (-not $Apply) {
    Write-Host "Dry run only. Nothing was deleted." -ForegroundColor Cyan
    Write-Host "Run again with -Apply to actually delete them:" -ForegroundColor Cyan
    Write-Host "  .\safe-clean-dotnet.ps1 -Root `"$resolvedRoot`" -Apply"
    exit 0
}

Write-Host "Deleting folders..." -ForegroundColor Red

foreach ($folder in $foldersToDelete) {
    Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    Write-Host "Deleted: $($folder.FullName)" -ForegroundColor Green
}

Write-Host ""
Write-Host "Done." -ForegroundColor Green