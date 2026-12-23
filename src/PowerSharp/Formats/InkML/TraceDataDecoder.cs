// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.InkML;

/// <summary>
/// The limits that <see cref="TraceDataDecoder"/> applies to the point data of a part (spec 15 section 8). A part over a limit is not decoded: the
/// decoder reports PS1509 and the caller keeps the part and renders the fallback picture. <see cref="InkMLLimits.MaxTraces"/> is applied by the reader.
/// </summary>
internal sealed record InkTraceDataLimits
{
    /// <summary>The default of <see cref="MaxPointsPerTrace"/> (spec 15 section 8, <c>MaxInkPointsPerTrace</c>).</summary>
    internal const int DefaultMaxPointsPerTrace = global::PowerSharp.Media.MediaLimits.MaxInkPointsPerTrace;

    /// <summary>The default of <see cref="MaxPoints"/> (spec 15 section 8, <c>MaxInkPoints</c>).</summary>
    internal const int DefaultMaxPoints = global::PowerSharp.Media.MediaLimits.MaxInkPoints;

    /// <summary>The default of <see cref="MaxValues"/>.</summary>
    internal const int DefaultMaxValues = 64_000_000;

    /// <summary>Gets the default limits.</summary>
    internal static InkTraceDataLimits Default { get; } = new();

    /// <summary>Gets the most points of one trace (default 1,000,000, <c>MaxInkPointsPerTrace</c>).</summary>
    internal int MaxPointsPerTrace { get; init; } = DefaultMaxPointsPerTrace;

    /// <summary>Gets the most points of all traces of a part together (default 10,000,000, <c>MaxInkPoints</c>).</summary>
    internal int MaxPoints { get; init; } = DefaultMaxPoints;

    /// <summary>
    /// Gets the most channel values (points times channels) of all traces of a part together (default 64,000,000, a team limit: a point costs one value
    /// per channel, however few characters it takes, because channels a point leaves out are filled in).
    /// </summary>
    internal int MaxValues { get; init; } = DefaultMaxValues;
}

/// <summary>The outcome of decoding the point data of one trace.</summary>
internal enum InkTraceDataStatus
{
    /// <summary>All the data decoded.</summary>
    Complete = 0,

    /// <summary>The data is not valid trace data. The points before the first fault are kept; <see cref="InkTraceData.Fault"/> says what was wrong.</summary>
    Malformed = 1,

    /// <summary>The data is over a limit of <see cref="InkTraceDataLimits"/>. The points before the limit are kept.</summary>
    OverLimit = 2,
}

/// <summary>What was wrong with the point data of a trace.</summary>
internal enum InkTraceDataFault
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A value is not a number, a boolean, a wildcard or an unspecified mark where the grammar needs a value, or a character the grammar does not know.</summary>
    InvalidValue,

    /// <summary>A point has no values (two commas in a row, or a leading comma).</summary>
    EmptyPoint,

    /// <summary>A point has fewer values than the trace format has regular channels.</summary>
    TooFewValues,

    /// <summary>A point has more values than the trace format has channels.</summary>
    TooManyValues,

    /// <summary>A <c>?</c> stands for a regular channel; only intermittent channels may be left unspecified.</summary>
    UnspecifiedRegularChannel,

    /// <summary><c>T</c> or <c>F</c> stands for a channel that is not boolean.</summary>
    BooleanInNumericChannel,

    /// <summary>A number stands for a boolean channel.</summary>
    NumberInBooleanChannel,

    /// <summary>A first difference stands where the channel has no value yet (the trace must begin with explicit values).</summary>
    DifferenceWithoutValue,

    /// <summary>A second difference stands where the channel has no first difference before it.</summary>
    SecondDifferenceWithoutVelocity,

    /// <summary>A value, or what a difference sums to, is too large for a double-precision number.</summary>
    ValueOutOfRange,

    /// <summary>The trace is over <see cref="InkTraceDataLimits.MaxPointsPerTrace"/> or <see cref="InkTraceDataLimits.MaxPoints"/>.</summary>
    PointLimit,

    /// <summary>The part is over <see cref="InkTraceDataLimits.MaxValues"/>.</summary>
    ValueLimit,
}

/// <summary>
/// How the values of the channels of a trace format stand in a point: the regular channels first, in order, then the intermittent ones, in order
/// (W3C InkML section 3.2.1). Built once for a format and shared by the traces that use it.
/// </summary>
internal sealed class InkTraceDataLayout
{
    private InkTraceDataLayout(InkChannel[] channels, int regularCount)
    {
        Channels = channels;
        RegularCount = regularCount;
    }

    /// <summary>Gets the channels in the order of the values of a point.</summary>
    public IReadOnlyList<InkChannel> Channels { get; }

    /// <summary>Gets the number of regular channels, which a point must report; the intermittent channels follow them.</summary>
    public int RegularCount { get; }

    /// <summary>Gets the channels in the order of the values of a point, as an array.</summary>
    internal InkChannel[] ChannelArray => (InkChannel[])Channels;

    /// <summary>Creates the layout of a trace format.</summary>
    /// <param name="format">The trace format.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is <see langword="null"/>.</exception>
    public static InkTraceDataLayout Create(InkTraceFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        var ordered = new List<InkChannel>(format.Channels.Count);
        foreach (InkChannel channel in format.Channels)
        {
            if (!channel.IsIntermittent)
            {
                ordered.Add(channel);
            }
        }

        int regular = ordered.Count;
        foreach (InkChannel channel in format.Channels)
        {
            if (channel.IsIntermittent)
            {
                ordered.Add(channel);
            }
        }

        return new InkTraceDataLayout(ordered.ToArray(), regular);
    }
}

/// <summary>
/// The decoded points of one trace: a table of <see cref="PointCount"/> rows and <see cref="ChannelCount"/> columns, stored row by row in one array.
/// A value that the trace left unspecified (<c>?</c>) is <see cref="double.NaN"/>; every other value is finite.
/// </summary>
internal sealed class InkTraceData
{
    private readonly double[] _values;

    internal InkTraceData(
        InkTraceElement? trace,
        InkTraceDataLayout layout,
        double[] values,
        int pointCount,
        InkTraceDataStatus status,
        InkTraceDataFault fault,
        int errorPosition)
    {
        Trace = trace;
        Layout = layout;
        _values = values;
        PointCount = pointCount;
        Status = status;
        Fault = fault;
        ErrorPosition = errorPosition;
    }

    /// <summary>Gets the trace element the data belongs to, or <see langword="null"/> when text was decoded without one.</summary>
    public InkTraceElement? Trace { get; }

    /// <summary>Gets the layout: the channels in the order of the columns.</summary>
    public InkTraceDataLayout Layout { get; }

    /// <summary>Gets the channels in the order of the columns: the regular ones, then the intermittent ones.</summary>
    public IReadOnlyList<InkChannel> Channels => Layout.Channels;

    /// <summary>Gets the number of channels, the number of columns.</summary>
    public int ChannelCount => Layout.Channels.Count;

    /// <summary>Gets the number of points decoded, the number of rows.</summary>
    public int PointCount { get; }

    /// <summary>Gets how decoding ended.</summary>
    public InkTraceDataStatus Status { get; }

    /// <summary>Gets what was wrong when <see cref="Status"/> is not <see cref="InkTraceDataStatus.Complete"/>.</summary>
    public InkTraceDataFault Fault { get; }

    /// <summary>Gets the index in the data text of the value where the fault was found, or -1 when there is none.</summary>
    public int ErrorPosition { get; }

    /// <summary>Gets all values, row by row: point 0 channel 0, point 0 channel 1, and so on.</summary>
    public ReadOnlySpan<double> Values => _values.AsSpan(0, PointCount * ChannelCount);

    /// <summary>Gets the values of one point in the order of <see cref="Channels"/>.</summary>
    /// <param name="point">The index of the point.</param>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="point"/> is not a point of the trace.</exception>
    public ReadOnlySpan<double> GetPoint(int point)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(point);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(point, PointCount);
        return _values.AsSpan(point * ChannelCount, ChannelCount);
    }

    /// <summary>Gets one value.</summary>
    /// <param name="point">The index of the point.</param>
    /// <param name="channel">The index of the channel, in the order of <see cref="Channels"/>.</param>
    /// <returns>The value; <see cref="double.NaN"/> when the trace left it unspecified.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is out of range.</exception>
    public double this[int point, int channel]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(channel);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, ChannelCount);
            return GetPoint(point)[channel];
        }
    }

    /// <summary>Tells whether the trace left a value unspecified.</summary>
    /// <param name="point">The index of the point.</param>
    /// <param name="channel">The index of the channel.</param>
    /// <returns><see langword="true"/> for <c>?</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is out of range.</exception>
    public bool IsMissing(int point, int channel)
    {
        return double.IsNaN(this[point, channel]);
    }

    /// <summary>Finds the index of a channel by its name (case sensitive).</summary>
    /// <param name="name">The channel name.</param>
    /// <returns>The index of the first channel of that name, or -1.</returns>
    public int IndexOf(string name)
    {
        IReadOnlyList<InkChannel> channels = Layout.Channels;
        for (int i = 0; i < channels.Count; i++)
        {
            if (string.Equals(channels[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Copies one channel, the values of all points, into a span.</summary>
    /// <param name="channel">The index of the channel.</param>
    /// <param name="destination">The span; it must have room for <see cref="PointCount"/> values.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is out of range.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is too short.</exception>
    public void CopyChannel(int channel, Span<double> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, ChannelCount);
        if (destination.Length < PointCount)
        {
            throw new ArgumentException("The destination is too short.", nameof(destination));
        }

        int stride = ChannelCount;
        for (int point = 0; point < PointCount; point++)
        {
            destination[point] = _values[(point * stride) + channel];
        }
    }
}

/// <summary>The points and values that the traces of one part have used so far, against the limits of <see cref="InkTraceDataLimits"/>.</summary>
internal sealed class InkTraceDataBudget
{
    /// <summary>Gets or sets the number of points decoded so far.</summary>
    public long Points { get; set; }

    /// <summary>Gets or sets the number of values decoded so far.</summary>
    public long Values { get; set; }
}

/// <summary>
/// Decodes the point data of <c>trace</c> elements (W3C InkML section 3.2.1; spec 15 FR-MED-182, limits of section 8) into tables of channel values.
/// </summary>
/// <remarks>
/// <para>
/// <b>Grammar.</b> A trace is points separated by commas (one trailing comma is allowed). A point is values separated by white space, where the white
/// space is needed only between two values that would read as one: a value may begin with a difference mark (<c>!</c> explicit, <c>'</c> first
/// difference, <c>"</c> second difference), then an optional <c>-</c>, then a decimal, an exponent form (<c>1.5e-3</c>) or a hexadecimal number
/// (<c>#</c> and hexadecimal digits; lower case digits are accepted too). White space may stand between the mark, the sign and the number. A value
/// is read as long as possible, so <c>0.923.45</c> is <c>0.923</c> and <c>.45</c>. A boolean channel takes <c>T</c> and <c>F</c> (as 1 and 0), and no
/// other. <c>*</c> and <c>?</c> stand for a whole value.
/// </para>
/// <para>
/// <b>Encoding state.</b> Each channel has its own state, which every trace starts afresh (a continuation trace begins with explicit values too). A
/// value without a mark uses the last mark of its channel, explicit at the start. A first difference adds to the channel's value and sets its velocity;
/// a second difference adds to the velocity and then the velocity to the value; an explicit value sets the value and forgets the velocity. A first
/// difference needs a value before it and a second difference needs a first difference before it, as the Recommendation says; otherwise the data is
/// malformed. <c>*</c> keeps an explicit channel's value, keeps adding a first-difference channel's velocity, and keeps adding a second-difference
/// channel's acceleration to its velocity and the velocity to the value. A channel the point does not report (the point may stop after the regular
/// channels, or after any intermittent one) is read as <c>*</c>. Where <c>*</c> stands before the channel has any value, the value is the default of an
/// intermittent channel (<c>default</c> of the channel, else 0) and 0 for a regular channel; the Recommendation leaves this open.
/// <c>?</c> is allowed for intermittent channels only; the value of the point is <see cref="double.NaN"/> and the state of the channel is left as it was.
/// </para>
/// <para>
/// <b>Failure.</b> Data that breaks the grammar or these rules is <see cref="InkTraceDataStatus.Malformed"/>: the points before the fault are kept, the
/// rest is dropped, and the fault and its position are recorded. A trace with no points (nothing, or white space) decodes to zero points. Data over a
/// limit of <see cref="InkTraceDataLimits"/> is <see cref="InkTraceDataStatus.OverLimit"/>; <see cref="DecodeAll"/> then reports PS1509 and returns
/// <see langword="null"/>. The work is linear in the length of the text, the table grows with the points decoded (never from a count in the file) and
/// no value is formatted or parsed through a string; channel values are never rounded to the channel type.
/// </para>
/// <para>
/// <b>Not done here.</b> Units, resolutions, channel mappings, orientation, time origins and canvas transforms belong to the coordinate mapper
/// (FR-MED-183); the table holds the numbers as the trace gives them.
/// </para>
/// </remarks>
internal static class TraceDataDecoder
{
    private const int InitialPointCap = 4096;
    private const int StackStates = 32;

    private enum DifferenceOrder : byte
    {
        Explicit = 0,
        First = 1,
        Second = 2,
    }

    /// <summary>Decodes the point data of a trace with the trace format of its context.</summary>
    /// <param name="trace">The trace element, resolved by <see cref="InkMLReader"/>.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="InkTraceDataLimits.Default"/>.</param>
    /// <returns>The decoded points. A trace over a limit has <see cref="InkTraceDataStatus.OverLimit"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="trace"/> is <see langword="null"/>.</exception>
    internal static InkTraceData Decode(InkTraceElement trace, InkTraceDataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(trace);
        return Decode(trace.Data, InkTraceDataLayout.Create(trace.Context.EffectiveTraceFormat), limits ?? InkTraceDataLimits.Default, new InkTraceDataBudget(), trace);
    }

    /// <summary>Decodes point data of a trace format.</summary>
    /// <param name="data">The text of a <c>trace</c> element.</param>
    /// <param name="format">The trace format.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="InkTraceDataLimits.Default"/>.</param>
    /// <returns>The decoded points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is <see langword="null"/>.</exception>
    internal static InkTraceData Decode(ReadOnlySpan<char> data, InkTraceFormat format, InkTraceDataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(format);
        return Decode(data, InkTraceDataLayout.Create(format), limits ?? InkTraceDataLimits.Default, new InkTraceDataBudget(), null);
    }

    /// <summary>
    /// Decodes the traces of a document that are drawn, in document order. A trace that is malformed keeps its points before the fault; the first such
    /// trace of the part is reported with PS1509 and the part is still decoded. A part over a limit is not decoded.
    /// </summary>
    /// <param name="document">The document the reader produced.</param>
    /// <param name="scope">The operation, which gives the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="InkTraceDataLimits.Default"/>.</param>
    /// <returns>One entry for each of <see cref="InkDocument.Traces"/>, in its order; <see langword="null"/> when the part is over a limit (PS1509 was reported).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<InkTraceData>? DecodeAll(InkDocument document, OperationScope scope, string? partName = null, InkTraceDataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(scope);
        InkTraceDataLimits effective = limits ?? InkTraceDataLimits.Default;
        var budget = new InkTraceDataBudget();
        var layouts = new Dictionary<InkTraceFormat, InkTraceDataLayout>(ReferenceEqualityComparer.Instance);
        var result = new List<InkTraceData>(document.Traces.Count);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        bool reportedMalformed = false;
        for (int index = 0; index < document.Traces.Count; index++)
        {
            checkpoint.Tick();
            InkTraceElement trace = document.Traces[index];
            InkTraceFormat format = trace.Context.EffectiveTraceFormat;
            if (!layouts.TryGetValue(format, out InkTraceDataLayout? layout))
            {
                layout = InkTraceDataLayout.Create(format);
                layouts.Add(format, layout);
            }

            InkTraceData data = Decode(trace.Data, layout, effective, budget, trace);
            if (data.Status == InkTraceDataStatus.OverLimit)
            {
                Report(scope, partName, trace, index);
                return null;
            }

            if (data.Status == InkTraceDataStatus.Malformed && !reportedMalformed)
            {
                reportedMalformed = true;
                Report(scope, partName, trace, index);
            }

            result.Add(data);
        }

        return result;
    }

    private static void Report(OperationScope scope, string? partName, InkTraceElement trace, int index)
    {
        string path = trace.Id is { Length: > 0 } id
            ? string.Concat("/ink//trace[@xml:id='", id, "']")
            : string.Create(CultureInfo.InvariantCulture, $"/ink//trace[{index + 1}]");
        scope.Diagnostics.Report(
            DiagnosticDescriptors.InkMLInvalidOrOverLimits,
            new DiagnosticLocation(PartName: partName, XmlPath: path),
            deduplicationKey: "ink-trace-data");
    }

    private static InkTraceData Decode(ReadOnlySpan<char> text, InkTraceDataLayout layout, InkTraceDataLimits limits, InkTraceDataBudget budget, InkTraceElement? trace)
    {
        InkChannel[] channels = layout.ChannelArray;
        int channelCount = channels.Length;
        int pos = SkipWhite(text, 0);
        if (pos >= text.Length)
        {
            return new InkTraceData(trace, layout, [], 0, InkTraceDataStatus.Complete, InkTraceDataFault.None, -1);
        }

        Span<ChannelState> states = channelCount <= StackStates ? stackalloc ChannelState[channelCount] : new ChannelState[channelCount];
        states.Clear();

        // The most points the text can hold is the number of commas plus one; start with that or a modest cap and double from there, so that a point
        // costs memory only once it has decoded.
        int capacityPoints = Math.Min(text.Count(',') + 1, InitialPointCap);
        double[] values = channelCount == 0 ? [] : new double[capacityPoints * channelCount];
        int count = 0;
        InkTraceDataFault fault = InkTraceDataFault.None;
        int errorPosition = -1;
        while (pos < text.Length)
        {
            if (count >= limits.MaxPointsPerTrace || budget.Points >= limits.MaxPoints)
            {
                fault = InkTraceDataFault.PointLimit;
                errorPosition = pos;
                break;
            }

            if (budget.Values + channelCount > limits.MaxValues)
            {
                fault = InkTraceDataFault.ValueLimit;
                errorPosition = pos;
                break;
            }

            if (((count + 1) * channelCount) > values.Length)
            {
                long wanted = Math.Max((long)values.Length * 2, (long)(count + 1) * channelCount);
                Array.Resize(ref values, (int)Math.Min(wanted, Array.MaxLength));
            }

            Span<double> row = values.AsSpan(count * channelCount, channelCount);
            int reported = 0;
            while (true)
            {
                pos = SkipWhite(text, pos);
                if (pos >= text.Length || text[pos] == ',')
                {
                    break;
                }

                if (reported >= channelCount)
                {
                    fault = InkTraceDataFault.TooManyValues;
                    errorPosition = pos;
                    break;
                }

                int valueStart = pos;
                fault = ReadValue(text, ref pos, ref states[reported], channels[reported], out double value);
                if (fault != InkTraceDataFault.None)
                {
                    errorPosition = valueStart;
                    break;
                }

                row[reported++] = value;
            }

            if (fault == InkTraceDataFault.None)
            {
                if (reported == 0)
                {
                    fault = InkTraceDataFault.EmptyPoint;
                    errorPosition = pos;
                }
                else if (reported < layout.RegularCount)
                {
                    fault = InkTraceDataFault.TooFewValues;
                    errorPosition = pos;
                }
            }

            if (fault != InkTraceDataFault.None)
            {
                break;
            }

            // The channels the point did not report are wildcards.
            for (int channel = reported; channel < channelCount; channel++)
            {
                if (!Wildcard(ref states[channel], channels[channel], out double kept))
                {
                    fault = InkTraceDataFault.ValueOutOfRange;
                    errorPosition = pos;
                    break;
                }

                row[channel] = kept;
            }

            if (fault != InkTraceDataFault.None)
            {
                break;
            }

            count++;
            budget.Points++;
            budget.Values += channelCount;
            if (pos < text.Length)
            {
                pos = SkipWhite(text, pos + 1);
            }
        }

        InkTraceDataStatus status = fault switch
        {
            InkTraceDataFault.None => InkTraceDataStatus.Complete,
            InkTraceDataFault.PointLimit or InkTraceDataFault.ValueLimit => InkTraceDataStatus.OverLimit,
            _ => InkTraceDataStatus.Malformed,
        };

        int used = count * channelCount;
        if (used == 0)
        {
            values = [];
        }
        else if (values.Length - used > used / 4)
        {
            Array.Resize(ref values, used);
        }

        return new InkTraceData(trace, layout, values, count, status, fault, errorPosition);
    }

    // ---- values -----------------------------------------------------------------------------------------------------------------------

    private struct ChannelState
    {
        public double Value;
        public double Velocity;
        public double Acceleration;
        public DifferenceOrder Order;
        public bool HasValue;
        public bool HasVelocity;
    }

    // Reads one value of a channel at pos: a wildcard, an unspecified mark, a boolean, or a number with its mark and sign. Updates the channel state.
    private static InkTraceDataFault ReadValue(ReadOnlySpan<char> text, ref int pos, ref ChannelState state, InkChannel channel, out double value)
    {
        value = 0;
        char first = text[pos];
        bool boolean = channel.Type == InkChannelType.Boolean;
        switch (first)
        {
            case '*':
                pos++;
                return Wildcard(ref state, channel, out value) ? InkTraceDataFault.None : InkTraceDataFault.ValueOutOfRange;
            case '?':
                if (!channel.IsIntermittent)
                {
                    return InkTraceDataFault.UnspecifiedRegularChannel;
                }

                pos++;
                value = double.NaN;
                return InkTraceDataFault.None;
            case 'T' or 'F':
                if (!boolean)
                {
                    return InkTraceDataFault.BooleanInNumericChannel;
                }

                pos++;
                value = first == 'T' ? 1 : 0;
                SetExplicit(ref state, value);
                return InkTraceDataFault.None;
            default:
                break;
        }

        DifferenceOrder? mark = first switch
        {
            '!' => DifferenceOrder.Explicit,
            '\'' => DifferenceOrder.First,
            '"' => DifferenceOrder.Second,
            _ => null,
        };
        if (mark is not null)
        {
            pos = SkipWhite(text, pos + 1);
        }

        bool negative = false;
        if (pos < text.Length && text[pos] == '-')
        {
            negative = true;
            pos = SkipWhite(text, pos + 1);
        }

        if (!TryReadNumber(text, ref pos, out double number))
        {
            return InkTraceDataFault.InvalidValue;
        }

        if (boolean)
        {
            return InkTraceDataFault.NumberInBooleanChannel;
        }

        if (negative)
        {
            number = -number;
        }

        DifferenceOrder order = mark ?? state.Order;
        switch (order)
        {
            case DifferenceOrder.First:
                if (!state.HasValue)
                {
                    return InkTraceDataFault.DifferenceWithoutValue;
                }

                state.Velocity = number;
                state.HasVelocity = true;
                state.Value += number;
                break;
            case DifferenceOrder.Second:
                if (!state.HasValue)
                {
                    return InkTraceDataFault.DifferenceWithoutValue;
                }

                if (!state.HasVelocity)
                {
                    return InkTraceDataFault.SecondDifferenceWithoutVelocity;
                }

                state.Acceleration = number;
                state.Velocity += number;
                state.Value += state.Velocity;
                break;
            default:
                SetExplicit(ref state, number);
                break;
        }

        state.Order = order;
        if (!double.IsFinite(state.Value) || !double.IsFinite(state.Velocity))
        {
            return InkTraceDataFault.ValueOutOfRange;
        }

        value = state.Value;
        return InkTraceDataFault.None;
    }

    private static void SetExplicit(ref ChannelState state, double value)
    {
        state.Value = value;
        state.HasValue = true;
        state.Velocity = 0;
        state.Acceleration = 0;
        state.HasVelocity = false;
    }

    // The value of a channel that a point leaves to the wildcard. Returns false when the sum is out of range.
    private static bool Wildcard(ref ChannelState state, InkChannel channel, out double value)
    {
        if (!state.HasValue)
        {
            state.Value = channel.IsIntermittent ? channel.Default ?? 0 : 0;
            state.HasValue = true;
        }
        else
        {
            switch (state.Order)
            {
                case DifferenceOrder.First:
                    state.Value += state.Velocity;
                    break;
                case DifferenceOrder.Second:
                    state.Velocity += state.Acceleration;
                    state.Value += state.Velocity;
                    break;
                default:
                    break;
            }
        }

        value = state.Value;
        return double.IsFinite(state.Value) && double.IsFinite(state.Velocity);
    }

    // number ::= decimal | double | hex, read as long as it goes. Leaves pos after the number.
    private static bool TryReadNumber(ReadOnlySpan<char> text, ref int pos, out double number)
    {
        number = 0;
        int start = pos;
        if (start >= text.Length)
        {
            return false;
        }

        if (text[start] == '#')
        {
            int p = start + 1;
            double accumulated = 0;
            while (p < text.Length && HexDigit(text[p]) is int digit and >= 0)
            {
                accumulated = (accumulated * 16) + digit;
                p++;
            }

            if (p == start + 1 || !double.IsFinite(accumulated))
            {
                return false;
            }

            pos = p;
            number = accumulated;
            return true;
        }

        int index = start;
        long whole = 0;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            whole = unchecked((whole * 10) + (text[index] - '0'));
            index++;
        }

        int integerDigits = index - start;
        bool simple = true;
        int fractionDigits = 0;
        if (index < text.Length && text[index] == '.')
        {
            simple = false;
            index++;
            int fractionStart = index;
            while (index < text.Length && char.IsAsciiDigit(text[index]))
            {
                index++;
            }

            fractionDigits = index - fractionStart;
        }

        // decimal ::= digit+ ("." digit*)? | "." digit+
        if (integerDigits == 0 && fractionDigits == 0)
        {
            return false;
        }

        if (index < text.Length && text[index] is 'e' or 'E')
        {
            simple = false;
            index++;
            if (index < text.Length && text[index] is '+' or '-')
            {
                index++;
            }

            int exponentStart = index;
            while (index < text.Length && char.IsAsciiDigit(text[index]))
            {
                index++;
            }

            if (index == exponentStart)
            {
                return false;
            }
        }

        if (simple && integerDigits <= 15)
        {
            number = whole;
        }
        else if (!double.TryParse(text[start..index], NumberStyles.Float, CultureInfo.InvariantCulture, out number) || !double.IsFinite(number))
        {
            return false;
        }

        pos = index;
        return true;
    }

    private static int HexDigit(char c)
    {
        return c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'A' and <= 'F' => c - 'A' + 10,
            >= 'a' and <= 'f' => c - 'a' + 10,
            _ => -1,
        };
    }

    private static int SkipWhite(ReadOnlySpan<char> text, int pos)
    {
        while (pos < text.Length && text[pos] is ' ' or '\t' or '\r' or '\n')
        {
            pos++;
        }

        return pos;
    }
}
