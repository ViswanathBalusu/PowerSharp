// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>A row of table 5.13: a SMIL transition of a page and the transition of the slide.</summary>
/// <param name="Type">The <c>smil:type</c>.</param>
/// <param name="Subtype">The <c>smil:subtype</c>, or <see langword="null"/> for a type that needs none.</param>
/// <param name="IsReverse">Whether <c>smil:direction</c> is <c>reverse</c>, or <see langword="null"/> when it makes no difference.</param>
/// <param name="Kind">The transition.</param>
/// <param name="Options">Its options.</param>
/// <param name="IsApproximated">Whether the two do not look the same.</param>
/// <param name="IsLibreOffice">Whether only LibreOffice shows the subtype as this transition.</param>
/// <param name="FadeColor">The <c>smil:fadeColor</c> that the row needs, or <see langword="null"/>.</param>
internal sealed record SlideTransitionRow(string Type, string? Subtype, bool? IsReverse, TransitionKind Kind, TransitionOptions Options, bool IsApproximated = false, bool IsLibreOffice = false, string? FadeColor = null);

/// <summary>A value of the <c>presentation:transition-style</c> of older documents and its transition.</summary>
/// <param name="Style">The value.</param>
/// <param name="Kind">The transition.</param>
/// <param name="Options">Its options.</param>
/// <param name="IsApproximated">Whether the two do not look the same.</param>
internal sealed record LegacyTransitionRow(string Style, TransitionKind Kind, TransitionOptions Options, bool IsApproximated = false);

/// <summary>The transitions of slides (spec 23 table 5.13, FR-ODP-299, FR-ODP-386), as LibreOffice reads and writes them.</summary>
internal static class SlideTransitionTable
{
    /// <summary>The color of a fade through white, which PowerPoint calls Flash.</summary>
    public const string White = "#ffffff";

    /// <summary>The color of a fade through black.</summary>
    public const string Black = "#000000";

    private const string Bar = "barWipe";
    private const string Push = "pushWipe";
    private const string Slide = "slideWipe";
    private const string Misc = "miscShapeWipe";

    private static readonly NoTransitionOptions s_none = new();

    // The model names the side that a transition moves to, SMIL the one that it comes from. The first row that fits is used; of the rows of a transition the first is written.
    private static readonly SlideTransitionRow[] s_rows =
    [
        new("fade", "crossfade", null, TransitionKind.Fade, new ThroughBlackOptions(false)),
        new("fade", "fadeOverColor", null, TransitionKind.Flash, s_none, IsLibreOffice: true, FadeColor: White),
        new("fade", "fadeOverColor", null, TransitionKind.Fade, new ThroughBlackOptions(true), FadeColor: Black),
        new(Bar, "leftToRight", false, TransitionKind.Wipe, Side(SideDirection.Right)),
        new(Bar, "leftToRight", true, TransitionKind.Wipe, Side(SideDirection.Left)),
        new(Bar, "topToBottom", false, TransitionKind.Wipe, Side(SideDirection.Down)),
        new(Bar, "topToBottom", true, TransitionKind.Wipe, Side(SideDirection.Up)),
        new(Bar, "fadeOverColor", null, TransitionKind.Cut, new ThroughBlackOptions(true), IsLibreOffice: true),
        new(Push, "fromLeft", null, TransitionKind.Push, Side(SideDirection.Right)),
        new(Push, "fromTop", null, TransitionKind.Push, Side(SideDirection.Down)),
        new(Push, "fromRight", null, TransitionKind.Push, Side(SideDirection.Left)),
        new(Push, "fromBottom", null, TransitionKind.Push, Side(SideDirection.Up)),
        new(Push, "combHorizontal", null, TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Horizontal), IsLibreOffice: true),
        new(Push, "combVertical", null, TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Vertical), IsLibreOffice: true),
        new(Slide, "fromLeft", false, TransitionKind.Cover, Eight(EightDirection.Right)),
        new(Slide, "fromTop", false, TransitionKind.Cover, Eight(EightDirection.Down)),
        new(Slide, "fromRight", false, TransitionKind.Cover, Eight(EightDirection.Left)),
        new(Slide, "fromBottom", false, TransitionKind.Cover, Eight(EightDirection.Up)),
        new(Slide, "fromTopLeft", false, TransitionKind.Cover, Eight(EightDirection.RightDown), IsLibreOffice: true),
        new(Slide, "fromTopRight", false, TransitionKind.Cover, Eight(EightDirection.LeftDown), IsLibreOffice: true),
        new(Slide, "fromBottomLeft", false, TransitionKind.Cover, Eight(EightDirection.RightUp), IsLibreOffice: true),
        new(Slide, "fromBottomRight", false, TransitionKind.Cover, Eight(EightDirection.LeftUp), IsLibreOffice: true),
        new(Slide, "fromLeft", true, TransitionKind.Pull, Eight(EightDirection.Right)),
        new(Slide, "fromTop", true, TransitionKind.Pull, Eight(EightDirection.Down)),
        new(Slide, "fromRight", true, TransitionKind.Pull, Eight(EightDirection.Left)),
        new(Slide, "fromBottom", true, TransitionKind.Pull, Eight(EightDirection.Up)),
        new(Slide, "fromTopLeft", true, TransitionKind.Pull, Eight(EightDirection.RightDown), IsLibreOffice: true),
        new(Slide, "fromTopRight", true, TransitionKind.Pull, Eight(EightDirection.LeftDown), IsLibreOffice: true),
        new(Slide, "fromBottomLeft", true, TransitionKind.Pull, Eight(EightDirection.RightUp), IsLibreOffice: true),
        new(Slide, "fromBottomRight", true, TransitionKind.Pull, Eight(EightDirection.LeftUp), IsLibreOffice: true),
        new("barnDoorWipe", "vertical", false, TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out)),
        new("barnDoorWipe", "vertical", true, TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In)),
        new("barnDoorWipe", "horizontal", false, TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.Out)),
        new("barnDoorWipe", "horizontal", true, TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.In)),
        new("irisWipe", "rectangle", false, TransitionKind.Zoom, new InOutOptions(InOutDirection.Out)),
        new("irisWipe", "rectangle", true, TransitionKind.Zoom, new InOutOptions(InOutDirection.In)),
        new("irisWipe", "diamond", null, TransitionKind.Diamond, s_none),
        new("ellipseWipe", "circle", null, TransitionKind.Circle, s_none),
        new("ellipseWipe", "horizontal", null, TransitionKind.Circle, s_none, IsApproximated: true),
        new("ellipseWipe", "vertical", null, TransitionKind.Circle, s_none, IsApproximated: true),
        new("fourBoxWipe", "cornersOut", null, TransitionKind.Plus, s_none),
        new("fourBoxWipe", "cornersIn", null, TransitionKind.Plus, s_none, IsApproximated: true),
        new("pinWheelWipe", "oneBlade", null, TransitionKind.Wheel, new WheelOptions(1)),
        new("pinWheelWipe", "twoBladeVertical", null, TransitionKind.Wheel, new WheelOptions(2)),
        new("pinWheelWipe", "twoBladeHorizontal", null, TransitionKind.Wheel, new WheelOptions(2), IsApproximated: true),
        new("pinWheelWipe", "threeBlade", null, TransitionKind.Wheel, new WheelOptions(3)),
        new("pinWheelWipe", "fourBlade", null, TransitionKind.Wheel, new WheelOptions(4)),
        new("pinWheelWipe", "eightBlade", null, TransitionKind.Wheel, new WheelOptions(8)),
        new("clockWipe", "clockwiseTwelve", null, TransitionKind.Wheel, new WheelOptions(1)),
        new("clockWipe", null, null, TransitionKind.Wheel, new WheelOptions(1), IsApproximated: true),
        new("fanWipe", "centerTop", null, TransitionKind.Wedge, s_none),
        new("fanWipe", null, null, TransitionKind.Wedge, s_none, IsApproximated: true),
        new("blindsWipe", "vertical", null, TransitionKind.Blinds, new OrientationOptions(TransitionOrientation.Vertical)),
        new("blindsWipe", "horizontal", null, TransitionKind.Blinds, new OrientationOptions(TransitionOrientation.Horizontal)),
        new("checkerBoardWipe", "across", null, TransitionKind.Checker, new OrientationOptions(TransitionOrientation.Horizontal)),
        new("checkerBoardWipe", "down", null, TransitionKind.Checker, new OrientationOptions(TransitionOrientation.Vertical)),
        new("randomBarWipe", "vertical", null, TransitionKind.RandomBar, new OrientationOptions(TransitionOrientation.Vertical)),
        new("randomBarWipe", "horizontal", null, TransitionKind.RandomBar, new OrientationOptions(TransitionOrientation.Horizontal)),
        new("dissolve", null, null, TransitionKind.Dissolve, s_none),
        new("random", null, null, TransitionKind.Random, s_none),
        new("waterfallWipe", "horizontalLeft", false, TransitionKind.Strips, Corner(CornerDirection.RightDown)),
        new("waterfallWipe", "horizontalLeft", true, TransitionKind.Strips, Corner(CornerDirection.LeftUp)),
        new("waterfallWipe", "horizontalRight", false, TransitionKind.Strips, Corner(CornerDirection.LeftDown)),
        new("waterfallWipe", "horizontalRight", true, TransitionKind.Strips, Corner(CornerDirection.RightUp)),
        new("snakeWipe", null, null, TransitionKind.Strips, Corner(CornerDirection.RightDown), IsApproximated: true),
        new("zoom", "rotateIn", null, TransitionKind.Newsflash, s_none, IsLibreOffice: true),
        new("zoom", null, null, TransitionKind.Zoom, new InOutOptions(InOutDirection.Out)),
        new(Misc, "vertical", null, TransitionKind.Vortex, Side(SideDirection.Left), IsLibreOffice: true),
        new(Misc, "horizontal", null, TransitionKind.Ripple, new RippleOptions(RippleOrigin.Center), IsLibreOffice: true),
        new(Misc, "heart", null, TransitionKind.Honeycomb, s_none, IsLibreOffice: true),
        new(Misc, "cornersOut", null, TransitionKind.Cube, Side(SideDirection.Left), IsLibreOffice: true),
        new(Misc, "cornersIn", null, TransitionKind.Box, Side(SideDirection.Left), IsLibreOffice: true),
        new(Misc, "diamond", null, TransitionKind.Glitter, new GlitterOptions(SideDirection.Left, GlitterPattern.Hexagon), IsLibreOffice: true),
        new(Misc, "leftToRight", null, TransitionKind.FallOver, new PresetTransitionOptions(false, false), IsLibreOffice: true),
        new(Misc, "topToBottom", null, TransitionKind.Flip, new LeftRightOptions(LeftRightDirection.Left), IsLibreOffice: true),
        new(Misc, "bottomRight", null, TransitionKind.Switch, new LeftRightOptions(LeftRightDirection.Right), IsLibreOffice: true),
        new(Misc, null, null, TransitionKind.Fade, new ThroughBlackOptions(false), IsApproximated: true),
    ];

    private static readonly LegacyTransitionRow[] s_legacy =
    [
        new("fade-from-left", TransitionKind.Wipe, Side(SideDirection.Right)),
        new("fade-from-top", TransitionKind.Wipe, Side(SideDirection.Down)),
        new("fade-from-right", TransitionKind.Wipe, Side(SideDirection.Left)),
        new("fade-from-bottom", TransitionKind.Wipe, Side(SideDirection.Up)),
        new("fade-from-upperleft", TransitionKind.Strips, Corner(CornerDirection.RightDown)),
        new("fade-from-upperright", TransitionKind.Strips, Corner(CornerDirection.LeftDown)),
        new("fade-from-lowerleft", TransitionKind.Strips, Corner(CornerDirection.RightUp)),
        new("fade-from-lowerright", TransitionKind.Strips, Corner(CornerDirection.LeftUp)),
        new("move-from-left", TransitionKind.Cover, Eight(EightDirection.Right)),
        new("move-from-top", TransitionKind.Cover, Eight(EightDirection.Down)),
        new("move-from-right", TransitionKind.Cover, Eight(EightDirection.Left)),
        new("move-from-bottom", TransitionKind.Cover, Eight(EightDirection.Up)),
        new("move-from-upperleft", TransitionKind.Cover, Eight(EightDirection.RightDown)),
        new("move-from-upperright", TransitionKind.Cover, Eight(EightDirection.LeftDown)),
        new("move-from-lowerleft", TransitionKind.Cover, Eight(EightDirection.RightUp)),
        new("move-from-lowerright", TransitionKind.Cover, Eight(EightDirection.LeftUp)),
        new("uncover-to-left", TransitionKind.Pull, Eight(EightDirection.Left)),
        new("uncover-to-top", TransitionKind.Pull, Eight(EightDirection.Up)),
        new("uncover-to-right", TransitionKind.Pull, Eight(EightDirection.Right)),
        new("uncover-to-bottom", TransitionKind.Pull, Eight(EightDirection.Down)),
        new("uncover-to-upperleft", TransitionKind.Pull, Eight(EightDirection.LeftUp)),
        new("uncover-to-upperright", TransitionKind.Pull, Eight(EightDirection.RightUp)),
        new("uncover-to-lowerleft", TransitionKind.Pull, Eight(EightDirection.LeftDown)),
        new("uncover-to-lowerright", TransitionKind.Pull, Eight(EightDirection.RightDown)),
        new("fade-to-center", TransitionKind.Zoom, new InOutOptions(InOutDirection.In)),
        new("fade-from-center", TransitionKind.Zoom, new InOutOptions(InOutDirection.Out)),
        new("vertical-stripes", TransitionKind.Blinds, new OrientationOptions(TransitionOrientation.Vertical)),
        new("horizontal-stripes", TransitionKind.Blinds, new OrientationOptions(TransitionOrientation.Horizontal)),
        new("clockwise", TransitionKind.Wheel, new WheelOptions(1)),
        new("counterclockwise", TransitionKind.WheelReverse, new WheelOptions(1)),
        new("open-vertical", TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.Out)),
        new("open-horizontal", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out)),
        new("close-vertical", TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.In)),
        new("close-horizontal", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In)),
        new("open", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out), IsApproximated: true),
        new("close", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In), IsApproximated: true),
        new("roll-from-left", TransitionKind.Push, Side(SideDirection.Right)),
        new("roll-from-top", TransitionKind.Push, Side(SideDirection.Down)),
        new("roll-from-right", TransitionKind.Push, Side(SideDirection.Left)),
        new("roll-from-bottom", TransitionKind.Push, Side(SideDirection.Up)),
        new("stretch-from-left", TransitionKind.Wipe, Side(SideDirection.Right), IsApproximated: true),
        new("stretch-from-top", TransitionKind.Wipe, Side(SideDirection.Down), IsApproximated: true),
        new("stretch-from-right", TransitionKind.Wipe, Side(SideDirection.Left), IsApproximated: true),
        new("stretch-from-bottom", TransitionKind.Wipe, Side(SideDirection.Up), IsApproximated: true),
        new("wavyline-from-left", TransitionKind.Wipe, Side(SideDirection.Right), IsApproximated: true),
        new("wavyline-from-top", TransitionKind.Wipe, Side(SideDirection.Down), IsApproximated: true),
        new("wavyline-from-right", TransitionKind.Wipe, Side(SideDirection.Left), IsApproximated: true),
        new("wavyline-from-bottom", TransitionKind.Wipe, Side(SideDirection.Up), IsApproximated: true),
        new("spiralin-left", TransitionKind.Zoom, new InOutOptions(InOutDirection.In), IsApproximated: true),
        new("spiralin-right", TransitionKind.Zoom, new InOutOptions(InOutDirection.In), IsApproximated: true),
        new("spiralout-left", TransitionKind.Zoom, new InOutOptions(InOutDirection.Out), IsApproximated: true),
        new("spiralout-right", TransitionKind.Zoom, new InOutOptions(InOutDirection.Out), IsApproximated: true),
        new("interlocking-horizontal-left", TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Horizontal), IsApproximated: true),
        new("interlocking-horizontal-right", TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Horizontal), IsApproximated: true),
        new("interlocking-vertical-top", TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Vertical), IsApproximated: true),
        new("interlocking-vertical-bottom", TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Vertical), IsApproximated: true),
        new("vertical-lines", TransitionKind.RandomBar, new OrientationOptions(TransitionOrientation.Vertical)),
        new("horizontal-lines", TransitionKind.RandomBar, new OrientationOptions(TransitionOrientation.Horizontal)),
        new("vertical-checkerboard", TransitionKind.Checker, new OrientationOptions(TransitionOrientation.Vertical)),
        new("horizontal-checkerboard", TransitionKind.Checker, new OrientationOptions(TransitionOrientation.Horizontal)),
        new("dissolve", TransitionKind.Dissolve, s_none),
        new("melt", TransitionKind.Dissolve, s_none, IsApproximated: true),
        new("fly-away", TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.Out, false), IsApproximated: true),
        new("random", TransitionKind.Random, s_none),
    ];

    /// <summary>Gets the rows of SMIL transitions.</summary>
    public static IReadOnlyList<SlideTransitionRow> Rows => s_rows;

    /// <summary>Gets the rows of the older style names; <c>none</c> is not one.</summary>
    public static IReadOnlyList<LegacyTransitionRow> LegacyRows => s_legacy;

    /// <summary>Finds the transition of a SMIL transition.</summary>
    /// <param name="type">The <c>smil:type</c>.</param>
    /// <param name="subtype">The <c>smil:subtype</c>, or <see langword="null"/>.</param>
    /// <param name="isReverse">Whether the direction is reversed.</param>
    /// <param name="fadeColor">The <c>smil:fadeColor</c> in lower case, or <see langword="null"/>.</param>
    /// <param name="isExact">Whether both show the same.</param>
    /// <returns>The row, or <see langword="null"/> when the table does not have the type.</returns>
    public static SlideTransitionRow? Find(string type, string? subtype, bool isReverse, string? fadeColor, out bool isExact)
    {
        SlideTransitionRow? nearest = null;
        foreach (SlideTransitionRow row in s_rows)
        {
            if (!string.Equals(row.Type, type, StringComparison.Ordinal))
            {
                continue;
            }

            bool isSameSubtype = row.Subtype is null || string.Equals(row.Subtype, subtype, StringComparison.Ordinal);
            bool isSameColor = row.FadeColor is null || row.FadeColor == (fadeColor ?? Black);
            if (isSameSubtype && isSameColor && (row.IsReverse is null || row.IsReverse == isReverse))
            {
                // A row without a subtype stands for every subtype that has no row; only for the types that have none is it exact.
                isExact = !row.IsApproximated && (row.Subtype is not null || string.IsNullOrEmpty(subtype));
                return row;
            }

            // Another color of a fade is still a fade through a color. Any other subtype is the first of its type.
            nearest = isSameSubtype && row.FadeColor is not null ? row : nearest ?? row;
        }

        isExact = false;
        return nearest;
    }

    /// <summary>Finds the transition of a <c>presentation:transition-style</c>.</summary>
    /// <param name="style">The value.</param>
    /// <returns>The row, or <see langword="null"/>.</returns>
    public static LegacyTransitionRow? FindLegacy(string style)
    {
        return Array.Find(s_legacy, row => row.Style == style);
    }

    /// <summary>Finds the SMIL transition of a transition.</summary>
    /// <param name="kind">The transition, neither none nor a cut without black.</param>
    /// <param name="options">Its options.</param>
    /// <param name="allowsLibreOffice">Whether subtypes that only LibreOffice shows may be used.</param>
    /// <param name="isExact">Whether both show the same.</param>
    /// <returns>The row.</returns>
    public static SlideTransitionRow Find(TransitionKind kind, TransitionOptions options, bool allowsLibreOffice, out bool isExact)
    {
        SlideTransitionRow? nearest = null;
        foreach (SlideTransitionRow row in s_rows)
        {
            if (row.Kind != kind || row.IsApproximated || (row.IsLibreOffice && !allowsLibreOffice))
            {
                continue;
            }

            if (row.Options.Equals(options))
            {
                isExact = true;
                return row;
            }

            // Of the wheels, the one with the most spokes that the transition has.
            if (nearest is null || (row.Options is WheelOptions blades && options is WheelOptions wheel && blades.Spokes <= wheel.Spokes))
            {
                nearest = row;
            }
        }

        isExact = false;
        if (nearest is not null)
        {
            return nearest;
        }

        (TransitionKind other, TransitionOptions with) = Nearest(kind, options);
        return Find(other, with, allowsLibreOffice, out _);
    }

    // What comes nearest among the transitions that SMIL has. All of them end at Fade.
    private static (TransitionKind Kind, TransitionOptions Options) Nearest(TransitionKind kind, TransitionOptions options)
    {
        return (kind, options) switch
        {
            (TransitionKind.Comb, OrientationOptions comb) => (TransitionKind.Push, Side(comb.Orientation == TransitionOrientation.Horizontal ? SideDirection.Left : SideDirection.Up)),
            (TransitionKind.WheelReverse, WheelOptions wheel) => (TransitionKind.Wheel, wheel),
            (TransitionKind.Pan or TransitionKind.Cube or TransitionKind.Box or TransitionKind.Rotate or TransitionKind.Orbit, SideDirectionOptions side) => (TransitionKind.Push, side),
            (TransitionKind.Conveyor or TransitionKind.Gallery or TransitionKind.Ferris or TransitionKind.Switch or TransitionKind.Flip, LeftRightOptions side) =>
                (TransitionKind.Push, Side(side.Direction == LeftRightDirection.Left ? SideDirection.Left : SideDirection.Right)),
            (TransitionKind.Reveal, RevealOptions reveal) => (TransitionKind.Fade, new ThroughBlackOptions(reveal.ThroughBlack)),
            (TransitionKind.Doors or TransitionKind.Window, OrientationOptions doors) => (TransitionKind.Split, new SplitOptions(doors.Orientation, InOutDirection.Out)),
            (TransitionKind.Warp, InOutOptions warp) => (TransitionKind.Zoom, warp),
            (TransitionKind.Flythrough, FlyThroughOptions fly) => (TransitionKind.Zoom, new InOutOptions(fly.Direction)),
            (TransitionKind.Newsflash, _) => (TransitionKind.Zoom, new InOutOptions(InOutDirection.Out)),
            (TransitionKind.Glitter or TransitionKind.Honeycomb or TransitionKind.Shred, _) => (TransitionKind.Dissolve, s_none),
            (TransitionKind.Curtains, _) => (TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out)),
            (TransitionKind.PeelOff or TransitionKind.PageCurlSingle or TransitionKind.PageCurlDouble, _) => (TransitionKind.Pull, Eight(EightDirection.Left)),
            (TransitionKind.Cut or TransitionKind.Flash, _) => (TransitionKind.Fade, new ThroughBlackOptions(kind == TransitionKind.Cut)),
            _ => (TransitionKind.Fade, new ThroughBlackOptions(false)),
        };
    }

    private static SideDirectionOptions Side(SideDirection direction)
    {
        return new SideDirectionOptions(direction);
    }

    private static EightDirectionOptions Eight(EightDirection direction)
    {
        return new EightDirectionOptions(direction);
    }

    private static CornerDirectionOptions Corner(CornerDirection direction)
    {
        return new CornerDirectionOptions(direction);
    }
}
