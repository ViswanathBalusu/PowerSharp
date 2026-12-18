// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>One variation axis record of the <c>fvar</c> table, with its values in user space.</summary>
/// <param name="Tag">The axis tag as a big-endian <c>uint32</c>; see <see cref="SfntTag"/>.</param>
/// <param name="Minimum">The smallest user value.</param>
/// <param name="Default">The default user value, from <paramref name="Minimum"/> to <paramref name="Maximum"/>.</param>
/// <param name="Maximum">The largest user value.</param>
/// <param name="Flags">The axis flags; bit 0 is <c>HIDDEN_AXIS</c>.</param>
/// <param name="NameId">The name ID of the axis name in the <c>name</c> table.</param>
internal readonly record struct FvarAxis(uint Tag, double Minimum, double Default, double Maximum, int Flags, int NameId)
{
    /// <summary>Gets a value indicating whether the axis is hidden (<c>HIDDEN_AXIS</c>).</summary>
    public bool IsHidden => (Flags & 0x0001) != 0;

    /// <summary>
    /// Normalizes a user value (OpenType 1.9.1, "Algorithm for normalization"): the value is limited to the range of the axis, then
    /// mapped linearly so that the minimum becomes -1, the default 0 and the maximum +1.
    /// </summary>
    /// <param name="value">The user value.</param>
    /// <returns>The normalized value from -1 to 1; 0 for a value that is not a number.</returns>
    public double Normalize(double value)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        value = Math.Clamp(value, Minimum, Maximum);
        if (value < Default)
        {
            return (value - Default) / (Default - Minimum);
        }

        return value > Default ? (value - Default) / (Maximum - Default) : 0;
    }
}

/// <summary>One named instance record of the <c>fvar</c> table.</summary>
internal sealed class FvarInstance
{
    /// <summary>The value of <see cref="PostScriptNameId"/> of a record without a PostScript name.</summary>
    public const int NoPostScriptName = 0xFFFF;

    /// <summary>Initializes an instance record.</summary>
    /// <param name="subfamilyNameId">The name ID of the style name.</param>
    /// <param name="flags">The flags; reserved.</param>
    /// <param name="coordinates">The user value of every axis in order of the axes.</param>
    /// <param name="postScriptNameId">The name ID of the PostScript name, or <see cref="NoPostScriptName"/>.</param>
    public FvarInstance(int subfamilyNameId, int flags, double[] coordinates, int postScriptNameId)
    {
        SubfamilyNameId = subfamilyNameId;
        Flags = flags;
        Coordinates = coordinates;
        PostScriptNameId = postScriptNameId;
    }

    /// <summary>Gets the name ID of the style name.</summary>
    public int SubfamilyNameId { get; }

    /// <summary>Gets the flags; reserved and not used.</summary>
    public int Flags { get; }

    /// <summary>Gets the user value of every axis in order of the axes.</summary>
    public double[] Coordinates { get; }

    /// <summary>Gets the name ID of the PostScript name, or <see cref="NoPostScriptName"/>.</summary>
    public int PostScriptNameId { get; }
}

/// <summary>
/// The font variations table <c>fvar</c> (OpenType 1.9.1, "fvar"; chapter 12 section 4.13, FR-LYT-330, FR-LYT-331): the variation axes
/// with their user-space ranges and the named instances.
/// </summary>
/// <remarks>
/// <para>
/// Only version 1.0 exists. The axis and instance records are read with the sizes the header gives, so that records longer than the
/// ones defined are accepted; an instance record that has room for it carries a PostScript name ID. A table that is cut off, has no
/// axis, has more than <see cref="MaxAxes"/> axes, has a record size below the defined one or another major version is ignored
/// (<see langword="null"/>, PS1202) and the face is static. Smaller faults are repaired and reported once per table (PS1202): an axis
/// with its default outside its range gets the default limited to the range, and instances that do not fit are dropped. The table is
/// immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class FvarTable
{
    /// <summary>The length of the header in bytes.</summary>
    public const int HeaderLength = 16;

    /// <summary>The length of an axis record in version 1.0.</summary>
    public const int AxisRecordLength = 20;

    /// <summary>The most axes accepted; a face with more has no variations. The specification states no bound, so this is a defensive one.</summary>
    public const int MaxAxes = 64;

    /// <summary>The tag <c>fvar</c>.</summary>
    public const uint FvarTag = 0x66766172;

    private readonly FvarAxis[] _axes;
    private readonly FvarInstance[] _instances;

    private FvarTable(FvarAxis[] axes, FvarInstance[] instances)
    {
        _axes = axes;
        _instances = instances;
    }

    /// <summary>Gets the axes in table order.</summary>
    public IReadOnlyList<FvarAxis> Axes => _axes;

    /// <summary>Gets the named instances in table order.</summary>
    public IReadOnlyList<FvarInstance> Instances => _instances;

    /// <summary>Reads the <c>fvar</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static FvarTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, FvarTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it cannot be used (PS1202).</returns>
    public static FvarTable? Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The fvar table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data);
        int major = reader.ReadUInt16();
        reader.ReadUInt16();
        int axesOffset = reader.ReadUInt16();
        reader.ReadUInt16();
        int axisCount = reader.ReadUInt16();
        int axisSize = reader.ReadUInt16();
        int instanceCount = reader.ReadUInt16();
        int instanceSize = reader.ReadUInt16();

        if (major != 1)
        {
            diagnostics.Fault(0, "The fvar table has a major version other than 1 and is ignored.");
            return null;
        }

        if (axisCount == 0 || axisCount > MaxAxes)
        {
            diagnostics.Fault(8, axisCount == 0 ? "The fvar table has no axes and is ignored." : "The fvar table has more than 64 axes and is ignored.");
            return null;
        }

        if (axisSize < AxisRecordLength || !FontDataReader.IsRangeValid(data.Length, axesOffset, (long)axisCount * axisSize))
        {
            diagnostics.Fault(4, "The axis records of the fvar table are too small or lie outside the table; the table is ignored.");
            return null;
        }

        var axes = new FvarAxis[axisCount];
        bool repaired = false;
        for (int i = 0; i < axisCount; i++)
        {
            var record = new FontDataReader(data.Slice(axesOffset + (i * axisSize), axisSize));
            uint tag = record.ReadTag();
            double minimum = record.ReadInt32() / 65536.0;
            double defaultValue = record.ReadInt32() / 65536.0;
            double maximum = record.ReadInt32() / 65536.0;
            int flags = record.ReadUInt16();
            int nameId = record.ReadUInt16();
            if (maximum < minimum || defaultValue < minimum || defaultValue > maximum)
            {
                repaired = true;
                maximum = Math.Max(maximum, minimum);
                defaultValue = Math.Clamp(defaultValue, minimum, maximum);
            }

            axes[i] = new FvarAxis(tag, minimum, defaultValue, maximum, flags, nameId);
        }

        if (repaired)
        {
            diagnostics.Fault(axesOffset, "An axis of the fvar table has its minimum, default and maximum out of order; the default is limited to the range.");
        }

        return new FvarTable(axes, ReadInstances(data, axesOffset + ((long)axisCount * axisSize), axisCount, instanceCount, instanceSize, diagnostics));
    }

    /// <summary>Finds an axis by tag.</summary>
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

    private static FvarInstance[] ReadInstances(ReadOnlySpan<byte> data, long start, int axisCount, int instanceCount, int instanceSize, in TableDiagnostics diagnostics)
    {
        if (instanceCount == 0)
        {
            return [];
        }

        long minimumSize = 4 + (4L * axisCount);
        if (instanceSize < minimumSize || start > data.Length)
        {
            diagnostics.Fault(12, "The instance records of the fvar table are too small or lie outside the table and are ignored.");
            return [];
        }

        long fit = (data.Length - start) / instanceSize;
        if (instanceCount > fit)
        {
            diagnostics.Fault(12, "The instance records of the fvar table do not fit in the table; the instances that are missing are dropped.");
            instanceCount = (int)fit;
        }

        bool hasPostScriptName = instanceSize >= minimumSize + 2;
        var instances = new FvarInstance[instanceCount];
        for (int i = 0; i < instanceCount; i++)
        {
            var record = new FontDataReader(data.Slice((int)(start + ((long)i * instanceSize)), instanceSize));
            int subfamily = record.ReadUInt16();
            int flags = record.ReadUInt16();
            double[] coordinates = new double[axisCount];
            for (int a = 0; a < axisCount; a++)
            {
                coordinates[a] = record.ReadInt32() / 65536.0;
            }

            int postScript = hasPostScriptName ? record.ReadUInt16() : FvarInstance.NoPostScriptName;
            instances[i] = new FvarInstance(subfamily, flags, coordinates, postScript);
        }

        return instances;
    }
}
