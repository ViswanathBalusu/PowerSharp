// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Localization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Localization;

/// <summary>
/// Mirrors slides for a language that is written from right to left (<c>mirrorForRtl</c>, spec 40 section 12, FR-ENH-143); the same as <see cref="RtlMirroring.MirrorForRtl"/>. The text is not translated.
/// </summary>
public sealed record MirrorForRtlOperation() : DeckOperation("mirrorForRtl")
{
    /// <summary>Gets the BCP 47 tag of the language that the deck is for, such as <c>ar-SA</c> or <c>he-IL</c>. One that is written from left to right is refused.</summary>
    public required string TargetLanguage { get; init; }

    /// <summary>Gets the refs of shapes that only go to their mirrored place, or <see langword="null"/>. Pictures always do.</summary>
    public IReadOnlyList<string>? KeepUnmirrored { get; init; }

    /// <summary>Gets the refs of the slides, or <see langword="null"/> for the whole deck with its layouts and masters.</summary>
    public IReadOnlyList<string>? Slides { get; init; }
}

/// <summary>Validates and applies <c>mirrorForRtl</c>.</summary>
internal static class MirrorForRtlOperations
{
    public static void Validate(MirrorForRtlOperation operation, ValidationContext context)
    {
        if (!RightToLeftLanguages.Contains(operation.TargetLanguage))
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/targetLanguage", "The language is not written from right to left.", null, ["ar", "he", "fa", "ur"], operation.TargetLanguage,
                "Give the tag of a right-to-left language. A language with several scripts needs its script, as in pa-Arab-PK.");
        }

        for (int i = 0; i < (operation.KeepUnmirrored?.Count ?? 0); i++)
        {
            _ = context.TryResolveTarget(operation.KeepUnmirrored![i], "/keepUnmirrored/" + i.ToString(CultureInfo.InvariantCulture), out Shape? _);
        }

        AccessibilityTargets.Validate<Slide>(operation.Slides, context, "/slides");
    }

    public static void Apply(MirrorForRtlOperation operation, ApplyContext context)
    {
        Slide[]? slides = operation.Slides is null ? null : [.. operation.Slides.Select(context.ResolveReference<Slide>).Distinct()];
        ElementRef[] kept = [.. (operation.KeepUnmirrored ?? []).Select(target => ElementRef.Of(context.ResolveReference<Shape>(target)))];
        SlideBase[] pages = [.. RtlMirroring.PagesOf(context.Presentation, slides)];
        foreach (SlideBase page in pages)
        {
            context.ReportChanging(ElementRef.Of(page));
        }

        context.Presentation.MirrorForRtl(new RtlMirrorOptions { Slides = slides, KeepUnmirrored = kept });
        foreach (SlideBase page in pages)
        {
            context.ReportChanged(ElementRef.Of(page));
        }
    }
}
