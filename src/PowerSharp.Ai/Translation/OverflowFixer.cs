// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;

namespace PowerSharp.Ai.Translation;

/// <summary>Checks the slides of a translation for text that does not fit any more (PSL3820) and takes the steps of the overflow policy (FR-AIS-181, T39.11.04).</summary>
/// <param name="presentation">The translated presentation.</param>
/// <param name="policy">The policy.</param>
/// <param name="apply">Applies operations.</param>
/// <param name="cancellationToken">Cancels the work.</param>
internal sealed class OverflowFixer(Presentation presentation, OverflowPolicy policy, Action<IReadOnlyList<DeckOperation>> apply, CancellationToken cancellationToken)
{
    private const string RuleId = "PSL3820";

    // The height of wrapped text goes with the square of its size, but lines break unevenly.
    private const double Margin = 0.93;
    private const int MaxShrinkRounds = 4;

    /// <summary>Makes the text fit as far as the policy allows.</summary>
    /// <param name="changed">The translated elements. Text that nobody translated is left alone.</param>
    /// <returns>What still does not fit.</returns>
    /// <exception cref="InvalidOperationException">The policy has the step <see cref="OverflowStep.Error"/> and text still does not fit.</exception>
    internal IReadOnlyList<LintFinding> Fix(IEnumerable<ElementRef> changed)
    {
        // Notes have no room that they could leave.
        var shapes = changed.Where(static reference => reference.Scope.Kind == RefScopeKind.Slide && reference.Steps.Count > 0).ToHashSet();
        if (shapes.Count == 0)
        {
            return [];
        }

        using var measurement = new LayoutMeasurement();
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build());
        IReadOnlyList<LintFinding> findings = Check(linter, shapes, policy.MinFontSizePoints);
        foreach (OverflowStep step in policy.Steps)
        {
            if (findings.Count == 0)
            {
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            switch (step)
            {
                case OverflowStep.Autofit:
                    // The rule proposes it when the smallest text stays large enough.
                    ApplyAll(findings.SelectMany(static finding => finding.SuggestedOps).OfType<SetAutofitOperation>());
                    break;
                case OverflowStep.Shrink:
                    for (int round = 0; round < MaxShrinkRounds && findings.Count > 0 && ApplyAll(findings.SelectMany(finding => Shrink(measurement, finding.Ref))); round++)
                    {
                        findings = Check(linter, shapes, policy.MinFontSizePoints);
                    }

                    break;
                case OverflowStep.Split:
                    Split(linter, shapes);
                    break;
                case OverflowStep.Error:
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The translation does not fit into {findings.Count} shapes, and the overflow policy ends the run then."));
                default:
                    break;
            }

            findings = Check(linter, shapes, policy.MinFontSizePoints);
        }

        return findings;
    }

    private IReadOnlyList<LintFinding> Check(DeckLinter linter, HashSet<ElementRef> shapes, double minimum)
    {
        var options = new LintOptions
        {
            Rules = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal)
            {
                [RuleId] = new LintRuleSettings { Enabled = true, Thresholds = new Dictionary<string, double>(StringComparer.Ordinal) { ["minFontSize"] = minimum } },
            },
            OnlyEnabledRules = true,
            Scope = [.. shapes.Select(static shape => new ElementRef(shape.Scope)).Distinct()],
        };
        return [.. linter.Lint(presentation, options, cancellationToken).Findings.Where(finding => shapes.Contains(finding.Ref))];
    }

    private bool ApplyAll(IEnumerable<DeckOperation> proposed)
    {
        DeckOperation[] operations = [.. proposed];
        if (operations.Length > 0)
        {
            apply(operations);
        }

        return operations.Length > 0;
    }

    // All sizes get smaller by the same share, so that a heading stays larger than its text.
    private List<DeckOperation> Shrink(LayoutMeasurement measurement, ElementRef reference)
    {
        if (new ElementRef(reference.Scope).Resolve(presentation).Node is not Slide slide
            || !measurement.MeasureSlide(slide, cancellationToken).TryFind(reference, out ElementMeasurement? element)
            || element.Text is not { AvailableBounds.Height: > 0, OverflowPoints: > 0, Runs.Count: > 0 } text)
        {
            return [];
        }

        double available = text.AvailableBounds.Height;
        double factor = Math.Sqrt(available / (available + text.OverflowPoints)) * Margin;
        (ElementRef Ref, double Size)[] sizes = [.. text.Runs.Select(run => (run.Ref, Math.Floor(run.FontSizePoints * factor / text.FontScaleApplied * 2) / 2))];
        return sizes.Min(static run => run.Size) * text.FontScaleApplied < policy.MinFontSizePoints
            ? []
            :
            [
                .. sizes.Select(static run => new FormatTextOperation
                {
                    Target = run.Ref.ToString(),
                    Format = new RunFormatJson { Size = run.Size },
                    Normalize = false,
                    OverrideLocks = true,
                }),
            ];
    }

    private void Split(DeckLinter linter, HashSet<ElementRef> shapes)
    {
        for (int made = 0; made < policy.MaxContinuationSlides; made++)
        {
            // With this smallest size the rule proposes neither autofit nor a smaller size, so what is left is a split.
            LintFinding? finding = Check(linter, shapes, 400).FirstOrDefault(static finding => finding.SuggestedOps is [DuplicateSlideOperation, ..]);
            if (finding is null)
            {
                return;
            }

            int index = ((Slide)new ElementRef(finding.Ref.Scope).Resolve(presentation).Node!).Index;
            apply(finding.SuggestedOps);

            // The rest is in the same shape of the next slide.
            if (presentation.Slides.Count > index + 1)
            {
                _ = shapes.Add(new ElementRef(ElementRef.Of(presentation.Slides[index + 1]).Scope, [.. finding.Ref.Steps]));
            }
        }
    }
}
