using ShelfForge.Epub.Css;
using ShelfForge.Epub.Navigation;
using ShelfForge.Epub.Normalization;
using ShelfForge.Epub.Repair;
using ShelfForge.Validation.EpubCheck;

namespace ShelfForge.Pipeline.Cleaning;

public sealed class EpubCleanPipeline
{
    public async Task<CleanPipelineResult> CleanAsync(CleanPipelineOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var result = new CleanPipelineResult()
        {
            InputPath = options.InputPath,
            OutputPath = options.OutputPath
        };

        #region Verifications
        
        if (string.IsNullOrWhiteSpace(options.InputPath))
        {
            result.ErrorMessage = "Input path is empty.";
            result.Steps.Add(CleanPipelineStepResult.Failed(
                "input",
                options.InputPath,
                options.OutputPath,
                "Input path is empty."));
            return result;
        }
        
        if (string.IsNullOrWhiteSpace(options.OutputPath))
        {
            result.ErrorMessage = "Output path is empty.";
            result.Steps.Add(CleanPipelineStepResult.Failed(
                "output",
                options.InputPath,
                options.OutputPath,
                "Output path is empty."));
            return result;
        }
        
        if (!File.Exists(options.InputPath))
        {
            result.ErrorMessage = "Input EPUB file does not exist.";
            result.Steps.Add(CleanPipelineStepResult.Failed(
                "input",
                options.InputPath,
                options.OutputPath,
                "Input EPUB file does not exist."));
            return result;
        }
        
        if (Path.GetFullPath(options.InputPath).Equals(Path.GetFullPath(options.OutputPath), StringComparison.OrdinalIgnoreCase))
        {
            result.ErrorMessage = "Input and output paths must be different.";
            result.Steps.Add(CleanPipelineStepResult.Failed(
                "safety",
                options.InputPath,
                options.OutputPath,
                "Input and output paths must be different. ShelfForge does not modify EPUBs in place."));
            return result;
        }
        
        #endregion
        
        var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(options.OutputPath));
        if (!string.IsNullOrWhiteSpace(outputDirectory)) Directory.CreateDirectory(outputDirectory);
        
        var tempDirectory = Path.Combine(Path.GetTempPath(), "ShelfForge", "Clean", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);

        try
        {
            var currentPath = options.InputPath;

            if (options.NormalizeCover)
            {
                var nextPath = Path.Combine(tempDirectory, "001-cover.epub");
                
                var coverResult = await new EpubCoverNormalizer().NormalizeAsync(
                    currentPath, 
                    nextPath,
                    new EpubCoverNormalizationOptions
                    {
                        TargetWidth = options.CoverWidth,
                        TargetHeight = options.CoverHeight,
                        JpegQuality = options.CoverJpegQuality
                    },
                    ct);
                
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

            if (options.NormalizeCss)
            {
                var nextPath = Path.Combine(tempDirectory, "002-css.epub");

                var cssResult = await new EpubCssNormalizer()
                    .NormalizeAsync(
                        currentPath,
                        nextPath,
                        new EpubCssNormalizationOptions
                        {
                            StylesheetHref = options.CssHref,
                            PreserveExistingStylesheets = true,
                            InjectAfterExistingStylesheets = !options.InjectCssBefore
                        },
                        ct);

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

            if (options.RepairXhtml)
            {
                var nextPath = Path.Combine(tempDirectory, "003-repaired.epub");

                var repairResult = await new EpubXhtmlRepairer()
                    .RepairAsync(
                        currentPath,
                        nextPath,
                        new EpubXhtmlRepairOptions
                        {
                            AddMissingImageAlt = options.AddMissingImageAlt,
                            RepairBlockquoteInlineContent = options.RepairBlockquoteInlineContent,
                            RepairEmptyNavigationAnchors = options.RepairEmptyNavigationAnchors,
                            RepairDuplicateIds = options.RepairDuplicateIds,
                            RemoveEpubTypeFromEpub2Xhtml = options.RemoveEpubTypeFromEpub2Xhtml,
                            RepairOpfSvgManifestProperties = options.RepairOpfSvgManifestProperties,
                            RemoveInvalidOpfRoleRefinements = options.RemoveInvalidOpfRoleRefinements,
                            RemoveOrphanedOpfMetaRefinements = options.RemoveOrphanedOpfMetaRefinements,
                            RemoveUnsupportedOpfPageProgressionDirection = options.RemoveUnsupportedOpfPageProgressionDirection,
                            ReplaceUnsupportedEpub2Elements = options.ReplaceUnsupportedEpub2Elements,
                            RemoveUnsupportedEpub2Attributes = options.RemoveUnsupportedEpub2Attributes,
                            RemoveBrokenStylesheetLinks = options.RemoveBrokenStylesheetLinks,
                            RepairInvalidHrefAttributes = options.RepairInvalidHrefAttributes,
                            RepairInvalidXmlIds = options.RepairInvalidXmlIds,
                            RepairOpfFragmentReferences = options.RepairOpfFragmentReferences,
                            RepairXhtmlFragmentReferences = options.RepairXhtmlFragmentReferences,
                            DefaultImageAltText = options.DefaultImageAltText
                        },
                        ct);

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

            if (options.NormalizeNavigation)
            {
                var nextPath = Path.Combine(tempDirectory, "004-navigation.epub");
                
                var navigationResult = await new EpubNavigationNormalizer()
                    .NormalizeAsync(
                        currentPath,
                        nextPath,
                        new EpubNavigationNormalizationOptions
                        {
                            NormalizeLabels = options.NormalizeNavigationLabels,
                            NormalizePlayOrder = options.NormalizeNavigationPlayOrder,
                            EnsureNavPointIds = options.EnsureNavigationPointIds,
                            RemoveDuplicateTargets = options.RemoveDuplicateNavigationTargets,
                            RemoveMissingTargets = options.RemoveMissingNavigationTargets
                        },
                        ct);

                result.Steps.Add(new CleanPipelineStepResult
                {
                    Name = "normalize-navigation",
                    InputPath = currentPath,
                    OutputPath = nextPath,
                    Completed = navigationResult.Completed,
                    Successful = navigationResult.IsSuccessful,
                    Details = $"entries={navigationResult.NavigationEntryCount}, updated={navigationResult.NavigationUpdated}",
                    ErrorMessage = navigationResult.ErrorMessage
                });

                if (!navigationResult.IsSuccessful)
                {
                    result.ErrorMessage = "Navigation normalization failed.";
                    return result;
                }
                currentPath = nextPath;
            }
            
            File.Copy(currentPath, options.OutputPath, overwrite: true);
            result.OutputWritten = true;

            if (options.ValidateOutput)
            {
                var validationResult = await new EpubCheckRunner()
                    .ValidateAsync(
                        options.OutputPath,
                        new EpubCheckOptions
                        {
                            EpubCheckPath = options.EpubCheckPath,
                            JavaPath = options.JavaPath,
                            FailOnWarnings = options.FailOnWarnings
                        },
                        ct);

                result.ValidationCompleted = validationResult.Completed;
                result.ValidationValid = validationResult.IsValid;
                result.ValidationErrorCount = validationResult.ErrorCount;
                result.ValidationWarningCount = validationResult.WarningCount;
                result.ValidationMessages.AddRange(validationResult.Messages.Select(ToCleanValidationMessage));

                result.Steps.Add(new CleanPipelineStepResult
                {
                    Name = "validate",
                    InputPath = options.OutputPath,
                    OutputPath = options.OutputPath,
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
                    InputPath = options.OutputPath,
                    OutputPath = options.OutputPath,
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
                options.InputPath,
                options.OutputPath,
                ex.Message));
            return result;
        }
        finally
        {
            TryDeleteDirectory(tempDirectory);
        }
    }
    
    private static CleanPipelineValidationMessage ToCleanValidationMessage(EpubCheckMessage message)
    {
        return new CleanPipelineValidationMessage
        {
            Severity = message.Severity.ToString(),
            Code = message.Code,
            Message = message.Message,
            Location = message.DisplayLocation
        };
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // Temporary cleanup failure should not fail the clean pipeline.
        }
    }
}