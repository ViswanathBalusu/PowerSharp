// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Charts;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Writes the labels of the ticks of an axis with a scale (T17.08.01, FR-CHR-050, FR-CHR-056). Every major tick has one: when they do not fit, the scale has larger units.</summary>
internal sealed class ValueTickLabeler
{
    private static readonly NumberFormatCode s_places = NumberFormatCode.Parse("0.###############");

    private readonly NumberFormatCode _code;
    private readonly bool _isGeneral;
    private readonly NumberFormatContext _context;

    /// <summary>Initializes the labeler.</summary>
    /// <param name="formatCode">The number format of the axis, or that of its values when it is linked to them.</param>
    /// <param name="date1904">Whether dates count from 1904.</param>
    internal ValueTickLabeler(string formatCode, bool date1904)
    {
        _code = NumberFormatCode.Parse(formatCode);
        _isGeneral = string.Equals(formatCode, "General", StringComparison.OrdinalIgnoreCase);
        _context = date1904 ? NumberFormatContext.Default with { DateSystem = DateSystem.Excel1904 } : NumberFormatContext.Default;
    }

    /// <summary>Chooses the number format of an axis (FR-CHR-050).</summary>
    /// <param name="declared">The format of the axis, or <see langword="null"/>.</param>
    /// <param name="isLinked">Whether the axis takes the format of its values.</param>
    /// <param name="source">The format of the values of the first series on the axis, or <see langword="null"/>.</param>
    /// <param name="isPercent">Whether the axis shows shares of 100 percent.</param>
    internal static string GetFormatCode(string? declared, bool isLinked, string? source, bool isPercent)
    {
        bool isOwn = declared is not null && !isLinked;
        return isOwn ? declared! : isPercent ? "0%" : source ?? declared ?? "General";
    }

    /// <summary>Gets the label of a value in the display unit of the axis.</summary>
    internal string GetLabel(double value, double displayUnitDivisor = 1)
    {
        double shown = DisplayUnitDivisors.LabelValue(value, displayUnitDivisor);

        // The general format of an axis writes small values with all their places, not with an exponent as a cell does.
        NumberFormatCode code = _isGeneral && Math.Abs(shown) is >= 1e-10 and < 1e-4 ? s_places : _code;
        return NumberFormatter.Format(shown, code, _context).Text;
    }

    /// <summary>Gets the labels of ticks.</summary>
    internal string[] GetLabels(double[] ticks, AxisScale scale)
    {
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentNullException.ThrowIfNull(scale);
        return Array.ConvertAll(ticks, tick => GetLabel(tick, scale.DisplayUnitDivisor));
    }
}
