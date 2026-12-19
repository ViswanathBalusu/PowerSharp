// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.InkML;

/// <summary>
/// The InkML part that the traces of an <see cref="InkShape"/> were read from: its bytes, what the reader made of them, and which trace element each
/// trace came from. The writer changes only what the model changed and copies the rest (FR-MED-186, FR-MED-187, SR-MED-073).
/// </summary>
internal sealed class InkPartSource
{
    /// <summary>Initializes a source.</summary>
    /// <param name="part">The bytes of the part as read. They are not copied and must not change.</param>
    /// <param name="document">What <see cref="InkMLReader"/> read from <paramref name="part"/>.</param>
    /// <param name="elements">The trace element of each trace of the shape, in order: traces of the document in document order. A trace element that gave no model trace (one without points) is left out, and the writer never changes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="elements"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="elements"/> has an element that is not a trace of the document or is out of order.</exception>
    internal InkPartSource(ReadOnlyMemory<byte> part, InkDocument document, IReadOnlyList<InkTraceElement> elements)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(elements);
        int next = 0;
        foreach (InkTraceElement element in elements)
        {
            while (next < document.Traces.Count && !ReferenceEquals(document.Traces[next], element))
            {
                next++;
            }

            if (next == document.Traces.Count)
            {
                throw new ArgumentException("The elements are traces of the document, in document order and without repeats.", nameof(elements));
            }

            next++;
        }

        Part = part;
        Document = document;
        Elements = elements;
    }

    /// <summary>Gets the bytes of the part as read.</summary>
    internal ReadOnlyMemory<byte> Part { get; }

    /// <summary>Gets the document read from the part.</summary>
    internal InkDocument Document { get; }

    /// <summary>Gets the trace element of each trace as read.</summary>
    internal IReadOnlyList<InkTraceElement> Elements { get; }
}

/// <summary>
/// Writes the InkML part of an <see cref="InkShape"/> (spec 15 FR-MED-187, SR-MED-070, SR-MED-073; W3C InkML and the subset of it that
/// [MS-ODRAWXML] section 2.1.4 "Ink Content Part" gives).
/// </summary>
/// <remarks>
/// <para>
/// <b>Edits are splices.</b> A part that was read and not edited is returned as it was read. In an edited one the writer replaces only the pieces below,
/// and every other byte (the other traces, white space, comments, annotations, unknown elements and attributes) is the byte that was read, whatever the
/// encoding of the part:
/// </para>
/// <list type="bullet">
/// <item>A removed trace: its element. A trace group that is left without traces goes with it, since its annotations describe strokes that are gone, and
/// so does a <c>traceView</c> of something removed. A trace that continued a removed one stops saying so.</item>
/// <item>A trace with another brush: its <c>brushRef</c> attribute.</item>
/// <item>A new brush or context: an element at the end of the first top-level <c>definitions</c>, which is added when the part has none.</item>
/// <item>A new trace: an element at the end of the part, so that it is drawn last. It has an <c>xml:id</c>, and the <c>contextRef</c> and
/// <c>brushRef</c> that [MS-ODRAWXML] demands.</item>
/// </list>
/// <para>
/// <b>Point data.</b> New traces are written with explicit values only, in the trace format of a context of the part: the context of the last trace that was
/// read when it can express the new one, else the first one that can. The numbers come from the inverse of <see cref="InkCoordinateMapper"/> for that
/// context, the canvas transform included. A context can express a trace when it has an identifier, when its regular channels are X and Y and at most F and
/// T, when it has F if the trace has pressure and T exactly if every point of the trace has a time, and when the written numbers, decoded and mapped again,
/// give the points back within one unit of 1/1000 cm (and the times within a millisecond). So a context whose transform has no inverse, whose whole numbers
/// are too coarse, or whose channels end before the coordinates do is never used for a new trace, and nothing that stands in it changes. Then a context
/// without a transform in the layout PowerPoint writes is added: integers X and Y with 1,000 units per centimetre, F on the scale it has in the part (up to
/// 32,767 when the part has none) and T in milliseconds. A point without pressure in a context that has F gets the value of half pressure, at which
/// PowerPoint draws the width of the brush (spec 15 section 6.11 step 4).
/// </para>
/// <para>
/// <b>Brushes.</b> A brush that a definition of the part already gives is referred to. Otherwise a definition is added; when the brush has the identifier
/// of a definition (it was made from a brush of the shape), the new one starts from the properties of that definition and changes only those whose
/// meaning changed, so that what <see cref="InkBrush"/> does not model (the texture of an effect, a raster operation, unknown properties) is
/// kept. Definitions that are in the part are never changed or removed. InkML colors are <c>#RRGGBB</c>: a color of another kind is resolved, and its
/// alpha joins the transparency.
/// </para>
/// <para>The output depends only on the shape and the part, never on the culture or the clock; writing twice gives the same bytes.</para>
/// </remarks>
internal static class InkMLWriter
{
    /// <summary>
    /// The relationship type of new ink parts: the source relationship that [MS-ODRAWXML] section 2.1.4 gives for the Ink Content part (SR-MED-070). PowerPoint 16.0
    /// (build 20625) reads and writes ink with it, and drops a content part whose InkML relationship has another type.
    /// </summary>
    internal const string RelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml";

    /// <summary>The largest pressure value of the context that new ink parts use.</summary>
    internal const int DefaultPressureMaximum = 32_767;

    private const string NewPart = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<inkml:ink xmlns:inkml=\"" + InkMLReader.Namespace + "\"></inkml:ink>";

    private enum UnitForm
    {
        Bytes,
        Utf16LittleEndian,
        Utf16BigEndian,
    }

    /// <summary>Tells whether the ink differs from the part it was read from: traces were added or removed, or drawn with another brush. Ink without a part is always edited.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="false"/> when <see cref="Write"/> returns the part as read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static bool IsEdited(InkShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.Source is not { } source || shape.Traces.Count != source.Elements.Count)
        {
            return true;
        }

        for (int i = 0; i < shape.Traces.Count; i++)
        {
            if (!ReferenceEquals(shape.GetOrigin(i), source.Elements[i]) || !shape.Traces[i].Brush.Equals(shape.TracesAsRead[i].Brush))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes the part.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="colors">The color context of the shape, which resolves brush colors that are not sRGB, or <see langword="null"/> for one without a theme, in which a theme color is black.</param>
    /// <param name="reporter">The reporter that receives the diagnostics of color resolution, or <see langword="null"/>.</param>
    /// <returns>The bytes of the part: the ones that were read when the ink was not edited.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The part of the shape is not the one its document was read from, or it is edited and in an encoding that is neither compatible with ASCII nor UTF-16.</exception>
    internal static ReadOnlyMemory<byte> Write(InkShape shape, IColorContext? colors = null, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.Source is { } source)
        {
            return IsEdited(shape) ? new Session(shape, colors, reporter).Run(source.Part.Span) : source.Part;
        }

        return new Session(shape, colors, reporter).Run(Encoding.ASCII.GetBytes(NewPart));
    }

    // ---- text -------------------------------------------------------------------------------------------------------------------------

    // The part as characters that stand for its code units one to one, so that a copied character is a copied byte: a byte of an ASCII-compatible
    // encoding (UTF-8 and the code pages of XML parts) or a unit of UTF-16. Markup is ASCII in all of them, and the writer inserts ASCII only.
    private static string ToUnits(ReadOnlySpan<byte> bytes, out UnitForm form)
    {
        form = bytes.Length < 2
            ? UnitForm.Bytes
            : (bytes[0], bytes[1]) switch
            {
                (0xFF, 0xFE) or (0x3C, 0x00) => UnitForm.Utf16LittleEndian,
                (0xFE, 0xFF) or (0x00, 0x3C) => UnitForm.Utf16BigEndian,
                _ => UnitForm.Bytes,
            };
        if (form == UnitForm.Bytes)
        {
            return Encoding.Latin1.GetString(bytes);
        }

        char[] units = new char[bytes.Length / 2];
        for (int i = 0; i < units.Length; i++)
        {
            ReadOnlySpan<byte> unit = bytes.Slice(i * 2, 2);
            units[i] = (char)(form == UnitForm.Utf16LittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(unit) : BinaryPrimitives.ReadUInt16BigEndian(unit));
        }

        return new string(units);
    }

    private static byte[] FromUnits(StringBuilder text, UnitForm form)
    {
        byte[] bytes = new byte[form == UnitForm.Bytes ? text.Length : checked(text.Length * 2)];
        int position = 0;
        foreach (ReadOnlyMemory<char> chunk in text.GetChunks())
        {
            if (form == UnitForm.Bytes)
            {
                position += Encoding.Latin1.GetBytes(chunk.Span, bytes.AsSpan(position));
                continue;
            }

            foreach (char unit in chunk.Span)
            {
                if (form == UnitForm.Utf16LittleEndian)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position), unit);
                }
                else
                {
                    BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(position), unit);
                }

                position += 2;
            }
        }

        return bytes;
    }

    private static void AppendAttribute(StringBuilder output, string name, string value)
    {
        _ = output.Append(' ').Append(name).Append("=\"");
        AppendAttributeValue(output, value);
        _ = output.Append('"');
    }

    // Writes an attribute value in ASCII: markup characters, the quote, white space other than the space, and everything outside ASCII become character
    // references, so the text means the same in every encoding. A character that XML forbids becomes U+FFFD.
    private static void AppendAttributeValue(StringBuilder output, string value)
    {
        foreach (Rune rune in value.EnumerateRunes())
        {
            int code = rune.Value;
            if (code is >= 0x20 and < 0x7F and not ('<' or '>' or '&' or '"'))
            {
                _ = output.Append((char)code);
                continue;
            }

            bool allowed = code is 0x9 or 0xA or 0xD or (>= 0x20 and not (0xFFFE or 0xFFFF));
            _ = output.Append("&#x").Append((allowed ? code : 0xFFFD).ToString("X", CultureInfo.InvariantCulture)).Append(';');
        }
    }

    private static string FormatDecimal(double value)
    {
        double rounded = Math.Round(value, 9, MidpointRounding.AwayFromZero);
        return rounded == 0.0 ? "0" : rounded.ToString("0.#########", CultureInfo.InvariantCulture);
    }

    // An identifier that reads the same in every encoding: an NCName of ASCII characters that the Recommendation does not reserve.
    private static bool IsPlainIdentifier(string id)
    {
        if (id.Length == 0 || !(char.IsAsciiLetter(id[0]) || id[0] == '_') || IsReservedIdentifier(id))
        {
            return false;
        }

        foreach (char c in id)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsReservedIdentifier(string id)
    {
        return id is "DefaultContext" or "DefaultBrush" or "DefaultCanvas" or "DefaultTraceFormat";
    }

    private static bool HasPressure(InkTrace trace)
    {
        foreach (InkPoint point in trace.Points)
        {
            if (point.Pressure is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTimed(InkTrace trace)
    {
        foreach (InkPoint point in trace.Points)
        {
            if (point.Time is null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A context that new traces can be written in: its mapper, its trace format and the channels to write, in order.</summary>
    private sealed record ContextPlan(string Id, InkCoordinateMapper Mapper, InkTraceFormat Format, IReadOnlyList<string> Channels)
    {
        public bool HasPressure => Has("F");

        public bool HasTime => Has("T");

        public bool Has(string channel)
        {
            foreach (string name in Channels)
            {
                if (string.Equals(name, channel, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private readonly record struct Edit(int Start, int End, string Text);

    private sealed class ThemelessColors : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }

    // ---- one write --------------------------------------------------------------------------------------------------------------------

    private sealed class Session
    {
        private const double EmuPerCentimeter = 360_000.0;

        // How far a point may move when it is written: one unit of PowerPoint's layout, 1/1000 cm. Rounding to whole numbers moves it by half a unit on each axis,
        // and up to 1.42 times that on one axis where a transform turns the axes.
        private const long PositionTolerance = 360;

        private readonly InkShape _shape;
        private readonly InkPartSource? _source;
        private readonly InkDocument? _document;
        private readonly IColorContext _colors;
        private readonly DiagnosticsReporter? _reporter;
        private readonly List<Edit> _edits = [];
        private readonly StringBuilder _definitions = new();
        private readonly StringBuilder _traces = new();
        private readonly Dictionary<InkBrush, string> _brushIds = [];
        private readonly Dictionary<string, int> _nextNumbers = new(StringComparer.Ordinal);
        private readonly List<ContextPlan> _contexts = [];
        private HashSet<string> _ids = [];
        private string _definitionsPrefix = string.Empty;

        public Session(InkShape shape, IColorContext? colors, DiagnosticsReporter? reporter)
        {
            _shape = shape;
            _source = shape.Source;
            _document = _source?.Document;
            _colors = colors ?? new ThemelessColors();
            _reporter = reporter;
        }

        public ReadOnlyMemory<byte> Run(ReadOnlySpan<byte> part)
        {
            string text = ToUnits(part, out UnitForm form);
            var markup = InkMarkup.Scan(text);
            if (markup.Traces.Count != (_document?.Traces.Count ?? 0))
            {
                throw new InvalidOperationException("The ink part of " + _shape.DiagnosticName + " is not the one its traces were read from.");
            }

            _ids = markup.Identifiers;
            _definitionsPrefix = (markup.Definitions ?? markup.Root).Prefix;
            EditTraces(markup);
            AddTraces(markup.Root.Prefix);
            InsertNewElements(markup, text);
            return FromUnits(Apply(text), form);
        }

        // ---- splices

        private StringBuilder Apply(string text)
        {
            // The edits do not overlap. Where an insertion stands at the start of a replaced piece, the insertion (which is empty) comes first.
            _edits.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
            var output = new StringBuilder(text.Length + _definitions.Length + _traces.Length + 64);
            int copied = 0;
            foreach (Edit edit in _edits)
            {
                _ = output.Append(text, copied, edit.Start - copied).Append(edit.Text);
                copied = edit.End;
            }

            return output.Append(text, copied, text.Length - copied);
        }

        // Puts the new definitions and the new traces in their places.
        private void InsertNewElements(InkMarkup markup, string text)
        {
            InkTag root = markup.Root;
            string definitions = _definitions.ToString();
            string traces = _traces.ToString();
            if (definitions.Length > 0)
            {
                if (markup.Definitions is { } existing)
                {
                    InsertAtEnd(existing, definitions, text);
                }
                else
                {
                    string name = root.Prefix + "definitions";
                    definitions = "<" + name + ">" + definitions + "</" + name + ">";
                    if (root.ContentEnd == root.ContentStart)
                    {
                        // A root without content: the definitions and the traces go to the same place.
                        traces = definitions + traces;
                    }
                    else
                    {
                        _edits.Add(new Edit(root.ContentStart, root.ContentStart, definitions));
                    }
                }
            }

            if (traces.Length > 0)
            {
                InsertAtEnd(root, traces, text);
            }
        }

        private void InsertAtEnd(InkTag parent, string content, string text)
        {
            if (parent.IsEmpty)
            {
                // An empty-element tag gets an end tag: its last two characters are "/>".
                _edits.Add(new Edit(parent.ContentStart - 2, parent.ContentStart, ">" + content + "</" + text[parent.NameStart..parent.NameEnd] + ">"));
                return;
            }

            _edits.Add(new Edit(parent.ContentEnd, parent.ContentEnd, content));
        }

        // ---- traces that were read

        private void EditTraces(InkMarkup markup)
        {
            if (_source is null)
            {
                return;
            }

            var tags = new Dictionary<InkTraceElement, InkTag>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < markup.Traces.Count; i++)
            {
                tags[_source.Document.Traces[i]] = markup.Traces[i];
            }

            // Edits never reorder the traces that were read, so the ones still there are met in the order of the source.
            int next = 0;
            bool removed = false;
            for (int i = 0; i < _source.Elements.Count; i++)
            {
                InkTraceElement element = _source.Elements[i];
                while (next < _shape.Traces.Count && _shape.GetOrigin(next) is null)
                {
                    next++;
                }

                if (next < _shape.Traces.Count && ReferenceEquals(_shape.GetOrigin(next), element))
                {
                    InkBrush brush = _shape.Traces[next].Brush;
                    if (!brush.Equals(_shape.TracesAsRead[i].Brush))
                    {
                        SetBrushReference(tags[element], BrushId(brush));
                    }

                    next++;
                }
                else
                {
                    tags[element].IsRemoved = true;
                    removed = true;
                }
            }

            if (removed)
            {
                RemoveMarked(markup);
            }
        }

        private void RemoveMarked(InkMarkup markup)
        {
            // A removed element can leave a view of it pointing nowhere and its group empty, and the same again for views of the group.
            var gone = new HashSet<string>(StringComparer.Ordinal);
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = markup.Drawn.Count - 1; i >= 0; i--)
                {
                    InkTag tag = markup.Drawn[i];
                    if (tag.IsCounted)
                    {
                        continue;
                    }

                    tag.IsRemoved |= (tag.Kind == InkTagKind.View && tag.Find("traceDataRef") is { } target && gone.Contains(target.Value))
                        || (tag.Kind == InkTagKind.Group && tag.HasLostEverything);
                    if (!tag.IsRemoved)
                    {
                        continue;
                    }

                    tag.IsCounted = true;
                    tag.Parent!.RemovedItems++;
                    changed = true;
                    if (tag.Find("xml:id") is { } id)
                    {
                        _ = gone.Add("#" + id.Value);
                    }
                }
            }

            foreach (InkTag tag in markup.Drawn)
            {
                if (tag.HasRemovedAncestor)
                {
                    continue;
                }

                if (tag.IsRemoved)
                {
                    _edits.Add(new Edit(tag.Start, tag.End, string.Empty));
                }
                else if (tag.Kind == InkTagKind.Trace && tag.Find("priorRef") is { } prior && gone.Contains(prior.Value))
                {
                    _edits.Add(new Edit(prior.Start, prior.End, string.Empty));
                    if (tag.Find("continuation") is { } continuation)
                    {
                        // What the trace continued is gone: a middle piece is now the first one, and the last piece is a whole stroke.
                        string text = string.Equals(continuation.Value, "middle", StringComparison.Ordinal) ? " continuation=\"begin\"" : string.Empty;
                        _edits.Add(new Edit(continuation.Start, continuation.End, text));
                    }
                }
            }
        }

        private void SetBrushReference(InkTag tag, string id)
        {
            var text = new StringBuilder();
            AppendAttribute(text, "brushRef", "#" + id);
            _edits.Add(tag.Find("brushRef") is { } existing
                ? new Edit(existing.Start, existing.End, text.ToString())
                : new Edit(tag.NameEnd, tag.NameEnd, text.ToString()));
        }

        // ---- new traces

        private void AddTraces(string prefix)
        {
            var added = new List<InkTrace>();
            bool anyPressure = false;
            for (int i = 0; i < _shape.Traces.Count; i++)
            {
                if (_shape.GetOrigin(i) is null)
                {
                    added.Add(_shape.Traces[i]);
                    anyPressure |= HasPressure(_shape.Traces[i]);
                }
            }

            if (added.Count == 0)
            {
                return;
            }

            CollectContexts();
            foreach (InkTrace trace in added)
            {
                (ContextPlan context, string points) = ChooseContext(trace, anyPressure);
                _ = _traces.Append('<').Append(prefix).Append("trace");
                AppendAttribute(_traces, "xml:id", NewId(trace.Id, "t", 1));
                AppendAttribute(_traces, "contextRef", "#" + context.Id);
                AppendAttribute(_traces, "brushRef", "#" + BrushId(trace.Brush));
                if (trace.Start is { } start)
                {
                    AppendAttribute(_traces, "timeOffset", FormatDecimal(start.TotalMilliseconds));
                }

                if (trace.Duration is { } duration)
                {
                    AppendAttribute(_traces, "duration", FormatDecimal(duration.TotalMilliseconds));
                }

                _ = _traces.Append('>').Append(points).Append("</").Append(prefix).Append("trace>");
            }
        }

        // The trace data in the trace format of the context, or null when a value of it has no number there.
        private static string? Encode(InkTrace trace, ContextPlan context)
        {
            InkCoordinateMapper mapper = context.Mapper;
            InkPressureScale scale = mapper.Pressure;
            double nominalPressure = scale.IsKnown ? scale.Minimum + ((scale.Maximum - scale.Minimum) / 2.0) : double.NaN;
            var output = new StringBuilder();
            for (int i = 0; i < trace.Points.Count; i++)
            {
                InkPoint point = trace.Points[i];
                if (!mapper.TryUnmap(point.X, point.Y, out double x, out double y))
                {
                    return null;
                }

                for (int c = 0; c < context.Channels.Count; c++)
                {
                    string channel = context.Channels[c];
                    double value = mapper.Quantize(channel, channel switch
                    {
                        "X" => x,
                        "Y" => y,
                        "F" => point.Pressure ?? nominalPressure,
                        _ => mapper.UnmapTime(point.Time ?? TimeSpan.Zero),
                    });
                    if (double.IsNaN(value))
                    {
                        return null;
                    }

                    _ = output.Append(c > 0 ? " " : i > 0 ? ", " : string.Empty).Append(FormatDecimal(value));
                }
            }

            return output.ToString();
        }

        // Reads the data as a reader of the part would and compares. The times of a trace are relative to its first point.
        private static bool ReadsBack(InkTrace trace, ContextPlan context, string data)
        {
            InkTraceData decoded = TraceDataDecoder.Decode(data, context.Format);
            IReadOnlyList<InkPoint> points = context.Mapper.Map(decoded).Points;
            if (decoded.Status != InkTraceDataStatus.Complete || points.Count != trace.Points.Count)
            {
                return false;
            }

            for (int i = 0; i < points.Count; i++)
            {
                InkPoint wanted = trace.Points[i];
                InkPoint read = points[i];
                if (Math.Abs((double)wanted.X.Emu - read.X.Emu) > PositionTolerance
                    || Math.Abs((double)wanted.Y.Emu - read.Y.Emu) > PositionTolerance
                    || (context.HasTime && !IsNear(wanted.Time - trace.Points[0].Time, read.Time)))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsNear(TimeSpan? wanted, TimeSpan? read)
        {
            return wanted is { } a && read is { } b && Math.Abs(a.TotalMilliseconds - b.TotalMilliseconds) <= 1.0;
        }

        // ---- contexts

        // The contexts of the part that a new trace can refer to: that of the last trace first, as a person goes on writing with the same device.
        private void CollectContexts()
        {
            if (_document is null)
            {
                return;
            }

            if (_document.Traces.Count > 0)
            {
                CollectContext(_document.Traces[^1].Context);
            }

            foreach (InkContext context in _document.Contexts)
            {
                CollectContext(context);
            }
        }

        private void CollectContext(InkContext context)
        {
            if (context.Id is { } id
                && !_contexts.Exists(plan => string.Equals(plan.Id, id, StringComparison.Ordinal))
                && IsDefinedAs(id, context)
                && Plan(id, context) is { } made)
            {
                _contexts.Add(made);
            }
        }

        private bool IsDefinedAs<T>(string id, T node)
            where T : InkNode
        {
            return !IsReservedIdentifier(id) && ReferenceEquals(_document?.Find<T>(id), node);
        }

        private (ContextPlan Context, string Points) ChooseContext(InkTrace trace, bool anyPressure)
        {
            bool pressure = HasPressure(trace);
            bool timed = IsTimed(trace);
            foreach (ContextPlan context in _contexts)
            {
                if ((context.HasPressure || !pressure) && timed == context.HasTime && Encode(trace, context) is { } data && ReadsBack(trace, context, data))
                {
                    return (context, data);
                }
            }

            // With F when any new trace has pressure, so that one context serves them all whatever their order. Positions beyond its range are cut to it.
            ContextPlan made = NewContext(anyPressure, timed);
            _contexts.Add(made);
            return (made, Encode(trace, made) ?? throw new InvalidOperationException("The trace format of a new context expresses every trace."));
        }

        private ContextPlan? Plan(string id, InkContext context)
        {
            var mapper = InkCoordinateMapper.Create(context, _document);
            if (!mapper.CanUnmap)
            {
                return null;
            }

            InkTraceFormat format = context.EffectiveTraceFormat;
            var layout = InkTraceDataLayout.Create(format);
            var channels = new List<string>(layout.Channels.Count);
            for (int i = 0; i < layout.Channels.Count; i++)
            {
                InkChannel channel = layout.Channels[i];
                if (channel is { Name: "X" or "Y" or "F" or "T", RespectTo: null } && channel.Type != InkChannelType.Boolean && !channels.Contains(channel.Name))
                {
                    channels.Add(channel.Name);
                    continue;
                }

                // A regular channel needs a value that the model does not have. The intermittent ones can be left out from here on.
                if (i < layout.RegularCount)
                {
                    return null;
                }

                break;
            }

            var plan = new ContextPlan(id, mapper, format, channels);
            return plan.Has("X") && plan.Has("Y") ? plan : null;
        }

        private ContextPlan NewContext(bool pressure, bool timed)
        {
            string id = NewId(null, "ctx", 0);
            var channels = new List<InkChannel> { Integer("X", int.MinValue, "cm"), Integer("Y", int.MinValue, "cm") };
            var properties = new List<InkChannelProperty> { Resolution("X", 1000, "1/cm"), Resolution("Y", 1000, "1/cm") };
            if (pressure)
            {
                channels.Add(PressureChannel());
                properties.Add(Resolution("F", 1, "1/dev"));
            }

            if (timed)
            {
                channels.Add(Integer("T", null, "dev"));
                properties.Add(Resolution("T", 1, "1/dev"));
            }

            string p = _definitionsPrefix;
            StringBuilder output = _definitions;
            _ = output.Append('<').Append(p).Append("context");
            AppendAttribute(output, "xml:id", id);
            _ = output.Append("><").Append(p).Append("inkSource");
            AppendAttribute(output, "xml:id", NewId(null, "inkSrc", 0));
            _ = output.Append("><").Append(p).Append("traceFormat>");
            foreach (InkChannel channel in channels)
            {
                AppendChannel(output, channel);
            }

            _ = output.Append("</").Append(p).Append("traceFormat><").Append(p).Append("channelProperties>");
            foreach (InkChannelProperty property in properties)
            {
                _ = output.Append('<').Append(p).Append("channelProperty");
                AppendAttribute(output, "channel", property.Channel);
                AppendAttribute(output, "name", property.Name);
                AppendAttribute(output, "value", property.Value);
                AppendAttribute(output, "units", property.Units!);
                _ = output.Append("/>");
            }

            _ = output.Append("</").Append(p).Append("channelProperties></").Append(p).Append("inkSource></").Append(p).Append("context>");
            var format = new InkTraceFormat { Channels = channels };
            var mapper = InkCoordinateMapper.Create(format, new InkSource { TraceFormat = format, ChannelProperties = properties }, null, null);
            return new ContextPlan(id, mapper, format, channels.ConvertAll(static channel => channel.Name));

            static InkChannel Integer(string name, double? minimum, string units)
            {
                return new InkChannel(null, name, InkChannelType.Integer, null, minimum, int.MaxValue, InkChannelOrientation.Positive, null, units, false, null);
            }

            static InkChannelProperty Resolution(string channel, double value, string units)
            {
                return new InkChannelProperty(channel, "resolution", FormatDecimal(value), value, units);
            }
        }

        private void AppendChannel(StringBuilder output, InkChannel channel)
        {
            _ = output.Append('<').Append(_definitionsPrefix).Append("channel");
            AppendAttribute(output, "name", channel.Name);
            AppendAttribute(output, "type", channel.Type == InkChannelType.Integer ? "integer" : "decimal");
            if (channel.Min is { } minimum)
            {
                AppendAttribute(output, "min", FormatDecimal(minimum));
            }

            if (channel.Max is { } maximum)
            {
                AppendAttribute(output, "max", FormatDecimal(maximum));
            }

            if (channel.Orientation == InkChannelOrientation.Negative)
            {
                AppendAttribute(output, "orientation", "-ve");
            }

            AppendAttribute(output, "units", channel.Units!);
            _ = output.Append("/>");
        }

        // Pressures are kept as the device reported them, so a new context of a part keeps the scale that F has there. An F without a range means pressures of
        // 0 to 1 (InkPressureScale.Normalize).
        private InkChannel PressureChannel()
        {
            InkContext? context = _document is { Traces.Count: > 0 } ? _document.Traces[^1].Context : null;
            if (context?.EffectiveTraceFormat.FindChannel("F") is not { Type: not InkChannelType.Boolean } source)
            {
                return new InkChannel(null, "F", InkChannelType.Integer, null, null, DefaultPressureMaximum, InkChannelOrientation.Positive, null, "dev", false, null);
            }

            bool known = new InkPressureScale(source.Min ?? 0.0, source.Max ?? double.NaN, false).IsKnown;
            return new InkChannel(null, "F", known ? source.Type : InkChannelType.Decimal, null, known ? source.Min : 0.0, known ? source.Max : 1.0, source.Orientation, null, "dev", false, null);
        }

        // ---- brushes

        private string BrushId(InkBrush brush)
        {
            if (!_brushIds.TryGetValue(brush, out string? id))
            {
                id = FindBrush(brush) ?? DefineBrush(brush);
                _brushIds[brush] = id;
            }

            return id;
        }

        // A definition of the part that means the brush: the one of its identifier, else one that differs in nothing but the identifier and holds
        // nothing that the model does not show.
        private string? FindBrush(InkBrush brush)
        {
            if (_document is null)
            {
                return null;
            }

            if (DefinitionOf(brush) is { Id: { } own } named && BrushPropertyMapper.Map(named).Brush.Equals(brush))
            {
                return own;
            }

            foreach (InkBrushDefinition definition in _document.Brushes)
            {
                if (definition.Id is { } id && IsDefinedAs(id, definition))
                {
                    InkBrushMapping mapping = BrushPropertyMapper.Map(definition);
                    if ((mapping.Brush with { Id = brush.Id }).Equals(brush) && HoldsNothingElse(definition, mapping))
                    {
                        return id;
                    }
                }
            }

            return null;
        }

        private static bool HoldsNothingElse(InkBrushDefinition definition, InkBrushMapping mapping)
        {
            return mapping.UnmappedProperties.Count == 0
                && mapping.DefaultedProperties.Count == 0
                && mapping.Texture.Equals(InkEffectTexture.Default)
                && (definition.FindProperty("rasterOp") is not { } operation || operation.Value.Trim() is "copyPen" or "maskPen");
        }

        private InkBrushDefinition? DefinitionOf(InkBrush brush)
        {
            return brush.Id is { } id && !IsReservedIdentifier(id) ? _document?.Find<InkBrushDefinition>(id) : null;
        }

        private string DefineBrush(InkBrush brush)
        {
            InkBrushDefinition? basis = DefinitionOf(brush);
            var properties = new BrushProperties(basis);
            bool isNew = basis is null;
            InkBrush before = basis is null ? BrushPropertyMapper.Map([]).Brush : BrushPropertyMapper.Map(basis).Brush;

            if (isNew || before.Width != brush.Width)
            {
                properties.Set("width", FormatDecimal(brush.Width.Emu / EmuPerCentimeter), "cm");
            }

            if (isNew || before.Height != brush.Height)
            {
                properties.Set("height", FormatDecimal(brush.Height.Emu / EmuPerCentimeter), "cm");
            }

            double alpha = 1.0;
            if (isNew || !before.Color.Equals(brush.Color))
            {
                (Rgb24 color, alpha) = ResolveColor(brush.Color);
                properties.Set("color", "#" + color.ToHex(), null);
            }

            if (before.Transparency != brush.Transparency || alpha < 1.0)
            {
                double opacity = (1.0 - brush.Transparency.ToFraction()) * alpha;
                double transparency = Math.Round((1.0 - opacity) * 255.0, MidpointRounding.AwayFromZero);
                properties.Set("transparency", FormatDecimal(Math.Clamp(transparency, 0.0, 255.0)), null);
            }

            if (before.Tip != brush.Tip)
            {
                properties.Set("tip", brush.Tip == InkTip.Rectangle ? "rectangle" : "ellipse", null);
            }

            if (before.IsHighlighter != brush.IsHighlighter)
            {
                properties.Set("rasterOp", brush.IsHighlighter ? "maskPen" : "copyPen", null);
            }

            SetFlag("ignorePressure", before.IgnorePressure, brush.IgnorePressure);
            SetFlag("antiAliased", before.AntiAliased, brush.AntiAliased);
            SetFlag("fitToCurve", before.FitToCurve, brush.FitToCurve);
            SetEffect(properties, before, brush);

            string id = NewId(brush.Id, "br", 0);
            _ = _definitions.Append('<').Append(_definitionsPrefix).Append("brush");
            AppendAttribute(_definitions, "xml:id", id);
            _ = _definitions.Append('>');
            properties.AppendTo(_definitions, _definitionsPrefix);
            _ = _definitions.Append("</").Append(_definitionsPrefix).Append("brush>");
            return id;

            void SetFlag(string name, bool old, bool value)
            {
                if (old != value)
                {
                    properties.Set(name, value ? "true" : "false", null);
                }
            }
        }

        // The tokens are the ones BrushPropertyMapper reads. An unknown effect without a token has nothing to write.
        private static void SetEffect(BrushProperties properties, InkBrush before, InkBrush brush)
        {
            if (before.Effect == brush.Effect && (brush.Effect != InkEffect.Unknown || string.Equals(before.RawEffect, brush.RawEffect, StringComparison.Ordinal)))
            {
                return;
            }

            string? token = brush.Effect switch
            {
                InkEffect.Bronze => "bronze",
                InkEffect.Galaxy => "galaxy",
                InkEffect.Gold => "gold",
                InkEffect.Lava => "lava",
                InkEffect.Ocean => "ocean",
                InkEffect.RainbowGlitter => "rainbow",
                InkEffect.RoseGold => "rosegold",
                InkEffect.Silver => "silver",
                InkEffect.Unknown => brush.RawEffect,
                _ => null,
            };
            if (!string.IsNullOrEmpty(token))
            {
                properties.Set("inkEffects", token, null);
                return;
            }

            properties.Remove("inkEffects");
            properties.Remove("anchorX");
            properties.Remove("anchorY");
            properties.Remove("scaleFactor");
        }

        private (Rgb24 Color, double Alpha) ResolveColor(ColorSpec spec)
        {
            if (spec.Kind == ColorKind.Srgb && spec.Transforms.Count == 0)
            {
                return (spec.Srgb, 1.0);
            }

            ColorF color = ColorResolver.Resolve(spec, _colors, _reporter);
            return (Quantization.ToRgb24(color), Math.Clamp(color.A, 0.0, 1.0));
        }

        // The wanted identifier when it is free, else the prefix with the first free number.
        private string NewId(string? wanted, string prefix, int first)
        {
            if (wanted is not null && IsPlainIdentifier(wanted) && _ids.Add(wanted))
            {
                return wanted;
            }

            int number = _nextNumbers.GetValueOrDefault(prefix, first);
            string id;
            do
            {
                id = prefix + number.ToString(CultureInfo.InvariantCulture);
                number++;
            }
            while (!_ids.Add(id));
            _nextNumbers[prefix] = number;
            return id;
        }
    }

    // The properties of a brush that is being written, in order; they start as those of the definition it derives from.
    private sealed class BrushProperties
    {
        private readonly List<(string Name, string Value, string? Units)> _items = [];

        public BrushProperties(InkBrushDefinition? basis)
        {
            if (basis is not null)
            {
                foreach (InkBrushProperty property in basis.EffectiveProperties)
                {
                    _items.Add((property.Name, property.Value, property.Units));
                }
            }
        }

        // Replaces the property where it stands, or adds it at the end.
        public void Set(string name, string value, string? units)
        {
            int index = _items.FindIndex(item => string.Equals(item.Name, name, StringComparison.Ordinal));
            if (index < 0)
            {
                _items.Add((name, value, units));
            }
            else
            {
                _items[index] = (name, value, units);
            }
        }

        public void Remove(string name)
        {
            _ = _items.RemoveAll(item => string.Equals(item.Name, name, StringComparison.Ordinal));
        }

        public void AppendTo(StringBuilder output, string prefix)
        {
            foreach ((string name, string value, string? units) in _items)
            {
                _ = output.Append('<').Append(prefix).Append("brushProperty");
                AppendAttribute(output, "name", name);
                AppendAttribute(output, "value", value);
                if (units is not null)
                {
                    AppendAttribute(output, "units", units);
                }

                _ = output.Append("/>");
            }
        }
    }
}
