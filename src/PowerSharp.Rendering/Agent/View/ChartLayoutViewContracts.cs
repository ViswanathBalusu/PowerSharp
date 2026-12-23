// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.Rendering.View;

/// <summary>
/// The values of <c>chart.layout</c> and how they are rounded (T17.24.02, spec 17 section 12.1): lengths are whole EMU, percentages have one decimal, and numbers of a scale have 15 significant digits. The same
/// layout therefore always gives the same JSON.
/// </summary>
internal static class ChartLayoutViewContracts
{
    /// <summary>The most points of a series whose colors are listed.</summary>
    internal const int MaxColoredPoints = 50;

    /// <summary>The most entries of a list of statistics; <c>truncated</c> says that there were more.</summary>
    internal const int MaxStatistics = 1000;

    internal static DeckViewValue Object(Members members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    internal static DeckViewValue Token<T>(T value)
        where T : struct, Enum
    {
        string name = value.ToString();
        return DeckViewValue.FromToken(char.ToLowerInvariant(name[0]) + name[1..]);
    }

    internal static void Add(this Members members, string name, long value)
    {
        members.Add(new(name, DeckViewValue.FromInteger(value)));
    }

    internal static void Add(this Members members, string name, bool value)
    {
        members.Add(new(name, DeckViewValue.FromBoolean(value)));
    }

    internal static void Add(this Members members, string name, ElementRef value)
    {
        members.Add(new(name, DeckViewValue.FromRef(value)));
    }

    /// <summary>Adds a number with 15 significant digits; one that is not finite is <see langword="null"/>.</summary>
    internal static void AddNumber(this Members members, string name, double value)
    {
        members.Add(new(name, double.IsFinite(value) ? DeckViewValue.FromNumber(Round(value)) : DeckViewValue.Null));
    }

    internal static double Round(double value)
    {
        return double.Parse(value.ToString("G15", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    /// <summary>Describes a box: its place on the slide in EMU, and its share of the frame in percent.</summary>
    /// <param name="box">The box in the frame.</param>
    /// <param name="chart">The whole chart.</param>
    /// <param name="place">Where the frame is on the slide; a group can scale it.</param>
    internal static DeckViewValue Box(ChartBox box, ChartBox chart, Rect2D place)
    {
        double scaleX = chart.Width.Emu > 0 ? (double)place.Width.Emu / chart.Width.Emu : 1;
        double scaleY = chart.Height.Emu > 0 ? (double)place.Height.Emu / chart.Height.Emu : 1;
        Members members = [];
        members.Add("x", place.X.Emu + Emu(box.X, scaleX));
        members.Add("y", place.Y.Emu + Emu(box.Y, scaleY));
        members.Add("w", Emu(box.Width, scaleX));
        members.Add("h", Emu(box.Height, scaleY));
        AddPercent(members, "xPct", box.X, chart.Width);
        AddPercent(members, "yPct", box.Y, chart.Height);
        AddPercent(members, "wPct", box.Width, chart.Width);
        AddPercent(members, "hPct", box.Height, chart.Height);
        return Object(members);
    }

    private static long Emu(Length length, double scale)
    {
        return (long)Math.Round(length.Emu * scale, MidpointRounding.ToEven);
    }

    private static void AddPercent(Members members, string name, Length part, Length whole)
    {
        members.Add(new(name, DeckViewValue.FromNumber(whole.Emu == 0 ? 0 : Math.Round(part.Emu * 100.0 / whole.Emu, 1, MidpointRounding.ToEven))));
    }
}
