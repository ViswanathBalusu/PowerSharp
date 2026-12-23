// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation.Formulas;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws dissolve and random bars, and picks the kind of a random transition (FR-ANI-517, FR-ANI-523, FR-ANI-524).</summary>
internal static class SeededTransitions
{
    internal const int DissolveColumns = 55;
    internal const int DissolveRows = 42;

    // Far from the numbers that the picked kind takes.
    private const ulong PickIndex = 1UL << 40;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        var size = new SizeF(frame.Width, frame.Height);
        if (kind == TransitionKind.Dissolve)
        {
            frame.Reveal(RevealMasks.Cells(size, frame.Random, frame.Progress, DissolveColumns, DissolveRows, size.Width / DissolveColumns, size.Height / DissolveRows));
            return;
        }

        // The bars appear softly, each at its own time, and run into each other.
        frame.Draw(TransitionPage.Outgoing);
        frame.DrawMasked(TransitionPage.Incoming, mask => SoftReveals.PaintBars(mask, size, frame.Options is OrientationOptions { Orientation: TransitionOrientation.Vertical }, frame.Random, frame.Progress));
    }

    /// <summary>Picks a kind of ECMA-376 other than none, cut and random.</summary>
    internal static TransitionKind Pick(SeededRandom random)
    {
        const int Count = (int)TransitionKind.Zoom - 2;
        int picked = 1 + (int)(random.DoubleAt(PickIndex) * Count);

        // The two that are left out are stepped over in the order of the enumeration.
        picked += picked >= (int)TransitionKind.Random ? 1 : 0;
        picked += picked >= (int)TransitionKind.Cut ? 1 : 0;
        return (TransitionKind)picked;
    }
}
