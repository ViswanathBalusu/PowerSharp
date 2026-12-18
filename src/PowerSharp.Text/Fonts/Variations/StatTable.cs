// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>One design axis record of the <c>STAT</c> table.</summary>
/// <param name="Tag">The axis tag as a big-endian <c>uint32</c>.</param>
/// <param name="NameId">The name ID of the display name of the axis.</param>
/// <param name="Ordering">The position of the axis in the style name that <see cref="StatTable.ComposeStyleName"/> makes; lower comes first.</param>
internal readonly record struct StatAxis(uint Tag, int NameId, int Ordering);

/// <summary>One axis value table of the <c>STAT</c> table, in any of its four formats.</summary>
internal sealed class StatAxisValue
{
    /// <summary>The flag <c>OLDER_SIBLING_FONT_ATTRIBUTE</c>: the value is an attribute of an older sibling font.</summary>
    public const int OlderSiblingFlag = 0x0001;

    /// <summary>The flag <c>ELIDABLE_AXIS_VALUE_NAME</c>: the name may be left out of a style name.</summary>
    public const int ElidableFlag = 0x0002;

    /// <summary>Initializes an axis value.</summary>
    /// <param name="format">The format, 1 to 4.</param>
    /// <param name="axisIndex">The index of the design axis; -1 for format 4.</param>
    /// <param name="flags">The flags.</param>
    /// <param name="nameId">The name ID of the value name.</param>
    /// <param name="value">The value of formats 1 and 3, the nominal value of format 2.</param>
    /// <param name="rangeMinimum">The start of the range of format 2; the value otherwise.</param>
    /// <param name="rangeMaximum">The end of the range of format 2; the value otherwise.</param>
    /// <param name="linkedValue">The linked value of format 3; <see cref="double.NaN"/> otherwise.</param>
    /// <param name="records">The axis and value pairs of format 4; empty otherwise.</param>
    public StatAxisValue(int format, int axisIndex, int flags, int nameId, double value, double rangeMinimum, double rangeMaximum, double linkedValue, (int AxisIndex, double Value)[] records)
    {
        Format = format;
        AxisIndex = axisIndex;
        Flags = flags;
        NameId = nameId;
        Value = value;
        RangeMinimum = rangeMinimum;
        RangeMaximum = rangeMaximum;
        LinkedValue = linkedValue;
        Records = records;
    }

    /// <summary>Gets the format, 1 to 4.</summary>
    public int Format { get; }

    /// <summary>Gets the index of the design axis (formats 1 to 3); -1 for format 4.</summary>
    public int AxisIndex { get; }

    /// <summary>Gets the flags.</summary>
    public int Flags { get; }

    /// <summary>Gets the name ID of the value name.</summary>
    public int NameId { get; }

    /// <summary>Gets the value of formats 1 and 3 and the nominal value of format 2; 0 for format 4.</summary>
    public double Value { get; }

    /// <summary>Gets the start of the range of format 2, else <see cref="Value"/>.</summary>
    public double RangeMinimum { get; }

    /// <summary>Gets the end of the range of format 2, else <see cref="Value"/>.</summary>
    public double RangeMaximum { get; }

    /// <summary>Gets the linked value of format 3 (for example the bold weight that goes with a regular one), else <see cref="double.NaN"/>.</summary>
    public double LinkedValue { get; }

    /// <summary>Gets the axis and value pairs of format 4; empty for the other formats.</summary>
    public (int AxisIndex, double Value)[] Records { get; }

    /// <summary>Gets a value indicating whether <see cref="ElidableFlag"/> is set.</summary>
    public bool IsElidable => (Flags & ElidableFlag) != 0;

    /// <summary>Gets a value indicating whether <see cref="OlderSiblingFlag"/> is set.</summary>
    public bool IsOlderSibling => (Flags & OlderSiblingFlag) != 0;
}

/// <summary>
/// The style attributes table <c>STAT</c> (OpenType 1.9.1, "STAT"; chapter 12 section 4.13, FR-LYT-330): the names of axes and of values
/// on them, from which the name of a style (<c>SemiBold Condensed</c>) is made for a location in the design space.
/// </summary>
/// <remarks>
/// <para>
/// Versions 1.0, 1.1 and 1.2 are read; format 4 axis values need 1.2 but are read from any version that has them. The elided fallback name
/// ID exists from 1.1. A table that is cut off, has another major version than 1 or has axis records smaller than 8 bytes is ignored
/// (<see langword="null"/>, PS1202); an axis value table that is cut off, in an unknown format or on an axis that does not exist is
/// skipped, once per table (PS1202). The table is immutable and thread-safe.
/// </para>
/// <para>
/// <see cref="ComposeStyleName"/> follows the guidance of the specification for style names: a format 4 value that matches the location
/// covers its axes; every other axis with a location takes the value that equals it (formats 1 and 3) or whose range holds it (format 2);
/// the names are joined by a space in the order of the axes (<see cref="StatAxis.Ordering"/>), leaving out elidable names; when every name
/// is elidable the elided fallback name is the style name.
/// </para>
/// </remarks>
internal sealed class StatTable
{
    /// <summary>The tag <c>STAT</c>.</summary>
    public const uint StatTag = 0x53544154;

    /// <summary>The name ID that stands for no name in the elided fallback field.</summary>
    public const int NoName = 0xFFFF;

    private const int HeaderLengthV10 = 18;
    private const int HeaderLengthV11 = 20;
    private const int MinAxisRecordLength = 8;
    private const double FixedUnit = 1.0 / 65536.0;

    private readonly StatAxis[] _axes;
    private readonly StatAxisValue[] _values;

    private StatTable(int minor, int elidedFallbackNameId, StatAxis[] axes, StatAxisValue[] values)
    {
        MinorVersion = minor;
        ElidedFallbackNameId = elidedFallbackNameId;
        _axes = axes;
        _values = values;
    }

    /// <summary>Gets the minor version as read: 0, 1, 2 or a later one.</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the name ID of the style name to use when every value name is elidable, or <see cref="NoName"/> (always for version 1.0).</summary>
    public int ElidedFallbackNameId { get; }

    /// <summary>Gets the design axes in table order.</summary>
    public IReadOnlyList<StatAxis> Axes => _axes;

    /// <summary>Gets the axis value tables in table order.</summary>
    public IReadOnlyList<StatAxisValue> AxisValues => _values;

    /// <summary>Reads the <c>STAT</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static StatTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, StatTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it cannot be used (PS1202).</returns>
    public static StatTable? Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLengthV10)
        {
            diagnostics.Fault(0, "The STAT table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data);
        int major = reader.ReadUInt16();
        int minor = reader.ReadUInt16();
        int axisSize = reader.ReadUInt16();
        int axisCount = reader.ReadUInt16();
        uint axesOffset = reader.ReadUInt32();
        int valueCount = reader.ReadUInt16();
        uint valueOffsetsOffset = reader.ReadUInt32();
        int fallback = NoName;
        if (minor >= 1 && data.Length >= HeaderLengthV11)
        {
            fallback = reader.ReadUInt16();
        }

        if (major != 1)
        {
            diagnostics.Fault(0, "The STAT table has a major version other than 1 and is ignored.");
            return null;
        }

        if (axisCount > 0 && (axisSize < MinAxisRecordLength || !FontDataReader.IsRangeValid(data.Length, axesOffset, (long)axisCount * axisSize)))
        {
            diagnostics.Fault(4, "The design axis records of the STAT table are too small or lie outside the table; the table is ignored.");
            return null;
        }

        var axes = new StatAxis[axisCount];
        for (int i = 0; i < axisCount; i++)
        {
            var record = new FontDataReader(data.Slice((int)(axesOffset + ((long)i * axisSize)), axisSize));
            axes[i] = new StatAxis(record.ReadTag(), record.ReadUInt16(), record.ReadUInt16());
        }

        StatAxisValue[] values = ReadAxisValues(data, valueCount, valueOffsetsOffset, axisCount, diagnostics);
        return new StatTable(minor, fallback, axes, values);
    }

    /// <summary>Finds the index of a design axis by tag.</summary>
    /// <param name="tag">The tag as a big-endian <c>uint32</c>.</param>
    /// <returns>The index of the first axis with the tag, or -1.</returns>
    public int IndexOf(uint tag)
    {
        for (int i = 0; i < _axes.Length; i++)
        {
            if (_axes[i].Tag == tag)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Finds the axis value table of a design axis that names a value.</summary>
    /// <param name="axisIndex">The index of the design axis.</param>
    /// <param name="value">The user value.</param>
    /// <returns>The first table of format 1 or 3 whose value equals it, else the first of format 2 whose range holds it, else <see langword="null"/>.</returns>
    public StatAxisValue? FindAxisValue(int axisIndex, double value)
    {
        StatAxisValue? ranged = null;
        foreach (StatAxisValue candidate in _values)
        {
            if (candidate.AxisIndex != axisIndex)
            {
                continue;
            }

            if (candidate.Format is 1 or 3 && Same(candidate.Value, value))
            {
                return candidate;
            }

            if (ranged is null && candidate.Format == 2 && candidate.RangeMinimum <= value && value <= candidate.RangeMaximum)
            {
                ranged = candidate;
            }
        }

        return ranged;
    }

    /// <summary>Makes the style name of a location in the design space from the axis value names.</summary>
    /// <param name="axisTags">The tags of the axes of the location as big-endian <c>uint32</c> values, for example those of <c>fvar</c>.</param>
    /// <param name="userValues">The user value of each axis of <paramref name="axisTags"/>.</param>
    /// <param name="names">The <c>name</c> table the name IDs refer to.</param>
    /// <returns>
    /// The style name; the elided fallback name (or <c>Regular</c> when the table has none) when every axis of the location is matched and
    /// every matching name is elidable; <see langword="null"/> when no axis value of the table matches the location, when an axis of
    /// the location has no matching value and nothing else names the style, or when a needed name is missing.
    /// </returns>
    public string? ComposeStyleName(ReadOnlySpan<uint> axisTags, ReadOnlySpan<double> userValues, NameTable names)
    {
        ArgumentNullException.ThrowIfNull(names);
        int count = Math.Min(axisTags.Length, userValues.Length);

        // The location by design axis: the first axis of the location with the tag of a design axis.
        bool[] has = new bool[_axes.Length];
        double[] location = new double[_axes.Length];
        for (int j = 0; j < _axes.Length; j++)
        {
            for (int i = 0; i < count; i++)
            {
                if (axisTags[i] == _axes[j].Tag)
                {
                    has[j] = true;
                    location[j] = userValues[i];
                    break;
                }
            }
        }

        var chosen = new List<(int Ordering, int Order, StatAxisValue Value)>();
        bool[] covered = new bool[_axes.Length];
        foreach (StatAxisValue combination in _values)
        {
            if (combination.Format == 4 && combination.Records.Length > 0 && MatchesCombination(combination, has, location))
            {
                int ordering = int.MaxValue;
                foreach ((int axisIndex, double _) in combination.Records)
                {
                    covered[axisIndex] = true;
                    ordering = Math.Min(ordering, _axes[axisIndex].Ordering);
                }

                chosen.Add((ordering, chosen.Count, combination));
            }
        }

        bool unmatched = false;
        for (int j = 0; j < _axes.Length; j++)
        {
            if (!has[j] || covered[j])
            {
                continue;
            }

            if (FindAxisValue(j, location[j]) is { } found)
            {
                chosen.Add((_axes[j].Ordering, chosen.Count, found));
            }
            else
            {
                unmatched = true;
            }
        }

        if (chosen.Count == 0)
        {
            return null;
        }

        chosen.Sort(static (left, right) => left.Ordering != right.Ordering ? left.Ordering.CompareTo(right.Ordering) : left.Order.CompareTo(right.Order));
        var builder = new StringBuilder();
        foreach ((int _, int _, StatAxisValue value) in chosen)
        {
            if (value.IsElidable)
            {
                continue;
            }

            if (!names.TryGetName(value.NameId, out string? text))
            {
                return null;
            }

            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(text);
        }

        if (builder.Length > 0)
        {
            return builder.ToString();
        }

        if (unmatched)
        {
            // Every name that matched is elidable, but another axis has a value the table does not name: "Regular" would be wrong.
            return null;
        }

        return ElidedFallbackNameId != NoName && names.TryGetName(ElidedFallbackNameId, out string? fallbackName) ? fallbackName : "Regular";
    }

    private static bool MatchesCombination(StatAxisValue combination, bool[] has, double[] location)
    {
        foreach ((int axisIndex, double value) in combination.Records)
        {
            if (!has[axisIndex] || !Same(value, location[axisIndex]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Same(double left, double right)
    {
        return Math.Abs(left - right) < FixedUnit / 2;
    }

    private static StatAxisValue[] ReadAxisValues(ReadOnlySpan<byte> data, int valueCount, uint offsetsPosition, int axisCount, in TableDiagnostics diagnostics)
    {
        if (valueCount == 0)
        {
            return [];
        }

        if (!FontDataReader.IsRangeValid(data.Length, offsetsPosition, 2L * valueCount))
        {
            diagnostics.Fault(12, "The axis value offsets of the STAT table lie outside the table and are ignored.");
            return [];
        }

        var values = new List<StatAxisValue>(valueCount);
        bool skipped = false;
        for (int i = 0; i < valueCount; i++)
        {
            int offset = BinaryOffset(data, offsetsPosition + (2L * i));
            long position = (long)offsetsPosition + offset;
            StatAxisValue? value = ReadAxisValue(data, position, axisCount);
            if (value is null)
            {
                skipped = true;
            }
            else
            {
                values.Add(value);
            }
        }

        if (skipped)
        {
            diagnostics.Fault(offsetsPosition, "Axis value tables of the STAT table that are cut off, of an unknown format or on a missing axis are skipped.");
        }

        return [.. values];
    }

    private static int BinaryOffset(ReadOnlySpan<byte> data, long position)
    {
        return (data[(int)position] << 8) | data[(int)position + 1];
    }

    private static StatAxisValue? ReadAxisValue(ReadOnlySpan<byte> data, long position, int axisCount)
    {
        if (!FontDataReader.IsRangeValid(data.Length, position, 8))
        {
            return null;
        }

        var reader = new FontDataReader(data.Slice((int)position));
        int format = reader.ReadUInt16();
        int axisOrCount = reader.ReadUInt16();
        int flags = reader.ReadUInt16();
        int nameId = reader.ReadUInt16();
        switch (format)
        {
            case 1 or 2 or 3:
                {
                    if (axisOrCount >= axisCount)
                    {
                        return null;
                    }

                    double value = reader.ReadInt32() / 65536.0;
                    double min = value;
                    double max = value;
                    double linked = double.NaN;
                    if (format == 2)
                    {
                        min = reader.ReadInt32() / 65536.0;
                        max = reader.ReadInt32() / 65536.0;
                    }
                    else if (format == 3)
                    {
                        linked = reader.ReadInt32() / 65536.0;
                    }

                    return reader.IsFaulted ? null : new StatAxisValue(format, axisOrCount, flags, nameId, value, min, max, linked, []);
                }

            case 4:
                {
                    if (!reader.CheckCount(axisOrCount, 6))
                    {
                        return null;
                    }

                    var records = new (int AxisIndex, double Value)[axisOrCount];
                    for (int i = 0; i < axisOrCount; i++)
                    {
                        int axis = reader.ReadUInt16();
                        if (axis >= axisCount)
                        {
                            return null;
                        }

                        records[i] = (axis, reader.ReadInt32() / 65536.0);
                    }

                    return reader.IsFaulted ? null : new StatAxisValue(format, -1, flags, nameId, 0, 0, 0, double.NaN, records);
                }

            default:
                return null;
        }
    }
}
