// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Localization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Localization;

/// <summary>
/// Makes the text of slides longer and gives it accents, to see before a translation where it will not fit (<c>pseudoLocalize</c>, spec 40 section 12, FR-ENH-142); the same as <see cref="PseudoLocalizer"/>.
/// The deck itself is only changed when <see cref="AsNewDeck"/> is <see langword="false"/>; otherwise a host calls <see cref="Run"/>, which gives a new deck.
/// </summary>
public sealed record PseudoLocalizeOperation() : DeckOperation("pseudoLocalize")
{
    /// <summary>Gets how long the text gets, as a multiple of its length, from 1.0 to 3.0, or <see langword="null"/> for 1.4.</summary>
    public double? Factor { get; init; }

    /// <summary>Gets the refs of slides or of elements on slides, or <see langword="null"/> for every slide.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets whether the result is a new deck, or <see langword="null"/> for yes. A batch of operations changes the open deck and therefore needs <see langword="false"/>.</summary>
    public bool? AsNewDeck { get; init; }

    /// <summary>Makes the pseudo-localized copy of a deck, whatever <see cref="AsNewDeck"/> says (FR-ENH-904).</summary>
    /// <param name="presentation">The deck, which is not changed. <see cref="Targets"/> are refs of it, and the copy has the same refs.</param>
    /// <param name="keepDeck">Keeps the new deck, which it then owns, and returns its handle. It is called at most once, and neither after an error nor for a dry run.</param>
    /// <param name="dryRun">Whether the copy is made and thrown away, so that the result only says whether the request is valid.</param>
    /// <returns>The handle and the slides, or the error with the JSON Pointer of the member, such as <c>/factor</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="keepDeck"/> is <see langword="null"/>.</exception>
    public NewDeckResult Run(Presentation presentation, Func<Presentation, string> keepDeck, bool dryRun = false)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(keepDeck);
        Presentation copy = PseudoLocalizer.Copy(presentation);
        ApplyResult result;
        try
        {
            result = copy.Apply([this with { AsNewDeck = false }], new ApplyOptions(Lint: false));
        }
        catch
        {
            copy.Dispose();
            throw;
        }

        if (result.Succeeded && !dryRun)
        {
            return NewDeckResult.Keep(copy, null, keepDeck);
        }

        copy.Dispose();
        return result.Succeeded
            ? NewDeckResult.Checked()
            : NewDeckResult.Failed(result.Errors[0].Code, result.Errors[0].JsonPointer["/ops/0".Length..], result.Errors[0].Message);
    }
}

/// <summary>Validates and applies <c>pseudoLocalize</c> to the open deck.</summary>
internal static class PseudoLocalizeOperations
{
    public static void Validate(PseudoLocalizeOperation operation, ValidationContext context)
    {
        if (operation.AsNewDeck != false)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/asNewDeck", "A batch changes the open deck and cannot make a new one.", null, ["false"], operation.AsNewDeck is null ? null : "true",
                "Set asNewDeck to false to change this deck, or work on a copy of it.");
        }

        if (operation.Factor is { } factor && !PseudoLocalizer.IsValid(factor))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/factor", "The factor is not from 1.0 to 3.0.", null, ["1.0 to 3.0"], factor.ToString("R", System.Globalization.CultureInfo.InvariantCulture), "Use 1.4 for most languages.");
        }

        AccessibilityTargets.Validate<ModelNode>(operation.Targets, context);
    }

    public static void Apply(PseudoLocalizeOperation operation, ApplyContext context)
    {
        double factor = operation.Factor ?? PseudoLocalizer.DefaultFactor;
        RefScopeSet? scope = AccessibilityTargets.Scope(operation.Targets, context);
        int count = 0;
        foreach ((Slide slide, _) in AccessibilityTargets.Slides(scope, context))
        {
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                Paragraph[] paragraphs = [.. PseudoLocalizer.Bodies(shape).SelectMany(static body => body.Paragraphs).Where(paragraph => scope is null || scope.Covers(ElementRef.Of(paragraph)))];
                if (paragraphs.Length == 0 || !ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    continue;
                }

                context.ReportChanging(reference);
                int changed = paragraphs.Count(paragraph => PseudoLocalizer.Apply(paragraph, factor));
                if (changed > 0)
                {
                    context.ReportChanged(reference);
                    count += changed;
                }
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["paragraphs"] = count }));
    }
}
