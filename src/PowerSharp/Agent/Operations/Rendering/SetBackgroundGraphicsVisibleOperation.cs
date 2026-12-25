// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface.Operations.Rendering;

/// <summary>
/// Shows or hides the graphics of the master behind a slide or a layout (spec 24 section 12.2, FR-SCN-522); the same as <see cref="Slide.ShowMasterShapes"/>
/// and <see cref="SlideLayout.ShowMasterShapes"/>. On a slide this concerns the graphics of its layout too. The background stays.
/// </summary>
public sealed record SetBackgroundGraphicsVisibleOperation() : DeckOperation("setBackgroundGraphicsVisible")
{
    /// <summary>Gets the ref of the slide or layout.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether the graphics are drawn.</summary>
    public required bool Visible { get; init; }
}

internal static class BackgroundGraphicsOperations
{
    public static void Validate(SetBackgroundGraphicsVisibleOperation operation, ValidationContext context)
    {
        if (context.TryResolveTarget(operation.Target, "/target", out object? node) && node is not (Slide or SlideLayout))
        {
            context.Report(
                PsaCodes.WrongTargetKind, "/target", "Only slides and layouts can hide the graphics of their master.", operation.Target,
                ["slide", "layout"], node.GetType().Name, "Give the ref of a slide or a layout, such as slide:257.");
        }
    }

    public static void Apply(SetBackgroundGraphicsVisibleOperation operation, ApplyContext context)
    {
        SlideBase page = context.ResolveReference<SlideBase>(operation.Target);
        var reference = ElementRef.Of(page);
        context.ReportChanging(reference);
        if (Set(page, operation.Visible))
        {
            context.ReportChanged(reference);
        }
    }

    private static bool Set(SlideBase page, bool isVisible)
    {
        switch (page)
        {
            case Slide slide when slide.ShowMasterShapes != isVisible:
                slide.ShowMasterShapes = isVisible;
                return true;
            case SlideLayout layout when layout.ShowMasterShapes != isVisible:
                layout.ShowMasterShapes = isVisible;
                return true;
            default:
                return false;
        }
    }
}
