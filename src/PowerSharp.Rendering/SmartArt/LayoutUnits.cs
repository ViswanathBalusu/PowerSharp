// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>
/// The units of layout definitions (FR-SMA-157), measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md): lengths of <c>dgm:constr/@val</c> are
/// millimeters, font sizes and margins are points, and a reference between the two copies the number. The engine computes in millimeters.
/// </summary>
internal static class LayoutUnits
{
    /// <summary>The number of EMU in a millimeter.</summary>
    internal const double EmuPerMillimeter = 36000;

    /// <summary>The number of points in a millimeter.</summary>
    internal const double PointsPerMillimeter = 72 / 25.4;

    // The value 100 % of the scales and offsets of dgm:prSet.
    private const double CustomUnitsPerWhole = 100_000;

    // Longer than any slide; a definition can give anything.
    private const double MaxMillimeters = 1_000_000;

    /// <summary>Converts a length to whole EMU. It is the only place that rounds (FR-SMA-185).</summary>
    internal static Length ToLength(double millimeters)
    {
        return new Length((long)Math.Round(Bound(millimeters) * EmuPerMillimeter, MidpointRounding.AwayFromZero));
    }

    /// <summary>Converts EMU, the unit of <c>custSzX</c> and <c>custSzY</c>, to millimeters.</summary>
    internal static double FromEmu(long emu)
    {
        return emu / EmuPerMillimeter;
    }

    /// <summary>Converts <c>custScale*</c>, <c>custLinFact*</c> and <c>custRadScale*</c>: 100,000 is the whole.</summary>
    internal static double FromCustomFactor(int value)
    {
        return value / CustomUnitsPerWhole;
    }

    /// <summary>Makes a length out of any number: not finite becomes 0, and huge values are cut (FR-SMA-414).</summary>
    internal static double Bound(double value)
    {
        return double.IsFinite(value) ? Math.Clamp(value, -MaxMillimeters, MaxMillimeters) : 0;
    }
}
