// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai.Insights;
using PowerSharp.Disclosure;
using PowerSharp.Rendering.Lint;

namespace PowerSharp.Ai.Generation;

/// <summary>An outline that a model wrote.</summary>
/// <param name="Outline">The outline.</param>
/// <param name="OmittedParts">How many parts of the sources the model did not get.</param>
/// <param name="Usage">What the run used.</param>
internal sealed record OutlinePlan(DeckOutline Outline, int OmittedParts, UsageSummary Usage);

/// <summary>Makes a presentation from a request: outline, approval, build, lint and review (FR-AIS-020, T39.09.04).</summary>
internal static class DeckGenerator
{
    internal const string Feature = "generateDeck";

    internal static Task<GenerationResult> RunAsync(
        string prompt, IReadOnlyList<GenerationSource> sources, Presentation? template, GenerateOptions options, CancellationToken cancellationToken)
    {
        options = ApprovalPolicy.ForNewPresentation(options);
        return FeatureRun.RunAsync(Feature, options, run => GenerateAsync(run, prompt, sources, template, options, cancellationToken), cancellationToken);
    }

    /// <summary>Has the model write the outline and stops there, for a host that has it approved and built in its own way.</summary>
    internal static Task<OutlinePlan> PlanAsync(
        string prompt, IReadOnlyList<GenerationSource> sources, Presentation? template, GenerateOptions options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(
            Feature,
            options,
            async run =>
            {
                var context = SourceContext.Create(prompt, sources, options.MaxSourceTokens, options.Tokens, cancellationToken);
                DeckOutline outline = await OutlinePlanner.PlanAsync(run, prompt, context, template, options, cancellationToken).ConfigureAwait(false);
                return new OutlinePlan(outline, context.OmittedParts, run.Meter.Summary);
            },
            cancellationToken);
    }

    private static async Task<GenerationResult> GenerateAsync(
        FeatureRun run, string prompt, IReadOnlyList<GenerationSource> sources, Presentation? template, GenerateOptions options, CancellationToken cancellationToken)
    {
        // An outline that was approved needs no sources any more.
        var context = SourceContext.Create(prompt, options.Planned is null ? sources : [], options.MaxSourceTokens, options.Tokens, cancellationToken);
        DeckOutline outline = options.Planned ?? await OutlinePlanner.PlanAsync(run, prompt, context, template, options, cancellationToken).ConfigureAwait(false);
        outline = await OutlineApproval.RequestAsync(run, outline, options, cancellationToken).ConfigureAwait(false);

        using var images = new OutlineImageReader(options.Resources, options.Limits, cancellationToken);
        string[] missing = MissingImages(outline, images);
        outline = missing.Length == 0 ? outline : OutlineImages.Only(outline, source => !missing.Contains(source, StringComparer.Ordinal));
        DeckBuildResult built;
        using (var measurement = new LayoutMeasurement())
        {
            BuildOptions build = OutlinePlanner.CreateBuildOptions(template) with { ResolveImage = images.Read, Linter = ReviewInput.CreateLinter(measurement) };
            built = DeckBuilder.Build(outline, build, cancellationToken);
        }

        if (built.Presentation is not { } presentation)
        {
            // The outline of the model was tried before, so it is one that somebody has changed.
            OpError error = built.Report.Errors[0];
            throw new InvalidOperationException("The outline cannot be built: " + error.JsonPointer + ": " + error.Message);
        }

        run.Owned = presentation;
        var changes = new List<AiChangeRecord>(DisclosureDispatcher.Run(presentation, Feature, run.Meter.ReportedModelId, options, MadeElements));
        IReadOnlyList<LintFinding> findings = built.Report.Lint!.Findings;
        int rounds = 0;
        run.MakePartialResult = () => Result(isComplete: false);
        await ReviewLoop.RunAsync(
            run,
            Feature,
            presentation,
            findings,
            options,
            (left, records) =>
            {
                rounds++;
                findings = left;
                changes.AddRange(records);
            },
            cancellationToken).ConfigureAwait(false);
        run.MakePartialResult = null;
        return Result(isComplete: true);

        GenerationResult Result(bool isComplete)
        {
            return new GenerationResult(presentation, outline, built.Report)
            {
                IsComplete = isComplete,

                // A review can delete what the build has made, and correct the same element twice.
                Changes = [.. changes.DistinctBy(static change => (change.Ref, change.Kind)).Where(change => change.Ref.Resolve(presentation).Node is not null)],
                Usage = run.Meter.Summary,
                Findings = findings,
                ReviewRounds = rounds,
                MissingImages = missing,
                OmittedSourceParts = context.OmittedParts,
            };
        }
    }

    internal static string[] MissingImages(DeckOutline outline, OutlineImageReader images)
    {
        return
        [
            .. OutlineImages.SlidesOf(outline).SelectMany(static item => OutlineImages.ImagesOf(item.Pointer, item.Slide)).Select(static item => item.Image.Source)
                .Distinct(StringComparer.Ordinal).Where(source => images.Read(source) is null),
        ];
    }

    private static IEnumerable<AiChange> MadeElements(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            yield return new AiChange(ElementRef.Of(slide), AiChangeKind.Generated);
            foreach (Shapes.Shape shape in slide.Shapes.Shapes)
            {
                yield return new AiChange(ElementRef.Of(shape), AiChangeKind.Generated);
            }

            if (slide.Notes is { } notes)
            {
                yield return new AiChange(ElementRef.Of(notes), AiChangeKind.Generated);
            }
        }
    }
}
