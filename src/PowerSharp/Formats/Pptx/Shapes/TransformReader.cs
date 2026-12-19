// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>A transform that <see cref="TransformReader"/> read, with what the element held beyond it.</summary>
/// <param name="Transform">The transform as the element declares it.</param>
/// <param name="Preserved">
/// The payloads that the read recorded for the element: attributes that no mapper reads and children that are not one of the four of the schema. They are also on the node that was
/// the target of the recorder, which owns them in the model; the writer of that node must not write them a second time. Empty when no recorder was given or nothing was kept.
/// </param>
internal readonly record struct TransformRead(DeclaredTransform Transform, ImmutableArray<PreservedPayload> Preserved);

/// <summary>A group transform that <see cref="TransformReader"/> read, with what the element held beyond it.</summary>
/// <param name="Transform">The transform as the element declares it.</param>
/// <param name="Preserved">The payloads that the read recorded for the element, as for <see cref="TransformRead"/>.</param>
internal readonly record struct GroupTransformRead(DeclaredGroupTransform Transform, ImmutableArray<PreservedPayload> Preserved);

/// <summary>
/// Reads the transform of a shape: <c>a:xfrm</c> of <c>p:spPr</c> (<c>CT_Transform2D</c>), <c>p:xfrm</c> of a graphic frame and <c>a:xfrm</c> of <c>p:grpSpPr</c>
/// (<c>CT_GroupTransform2D</c>) into the declared transforms of the model (spec 09 section 5.4, SR-SHP-040 to SR-SHP-044 and SR-SHP-046, FR-SHP-050 to FR-SHP-052).
/// </summary>
/// <remarks>
/// <para>
/// <b>Components.</b> <c>rot</c> (<c>ST_Angle</c>), <c>flipH</c> and <c>flipV</c> are declared when the attribute is there and valid, otherwise <see langword="null"/>; the rotation is kept as
/// read, so a negative angle or one of a full turn or more stays as it is (SR-SHP-044). <c>a:off</c> and <c>a:chOff</c> hold two <c>ST_Coordinate</c> values (an integer or a universal
/// measure), <c>a:ext</c> and <c>a:chExt</c> two <c>ST_PositiveCoordinate</c> values (integers). An element that is not there leaves its component <see langword="null"/>; a second element of
/// the same name is not one of the schema and is preserved. A missing or unreadable <c>x</c>, <c>y</c>, <c>cx</c> or <c>cy</c> is reported with PS0410 and reads as 0, so the component is still
/// declared.
/// </para>
/// <para>
/// <b>Range.</b> A coordinate outside its simple type is clamped to the nearest bound and reported with PS0909 (SR-SHP-046), where the generic value reader of chapter 04 would report PS0411; the
/// models validate their components, so the reader clamps before it creates them.
/// </para>
/// <para>
/// <b>Partial and absent transforms.</b> A transform without <c>a:off</c> or without <c>a:ext</c> is kept as declared and reported with PS0903 (SR-SHP-043); a group transform also reports PS0903
/// when it declares only one of <c>a:chOff</c> and <c>a:chExt</c> (the specification is silent about the child space; both missing is valid and reads as not declared). An absent transform is
/// not an element to read: whoever walks <c>p:spPr</c>, <c>p:grpSpPr</c> or the graphic frame calls <see cref="ReportAbsent"/> at its end, which reports PS0903 for a shape that is not a placeholder
/// (SR-SHP-042).
/// </para>
/// <para>
/// <b>Wiring.</b> The readers of <c>p:spPr</c> and <c>p:grpSpPr</c> (chapter 10 and S09.03) call <see cref="ReadTransform"/> and <see cref="ReadGroupTransform"/> and store the result on the
/// shape through <see cref="ShapeTransformTable"/>, and <see cref="CreateGraphicFrameReader"/> builds the seam reader of the <c>p:xfrm</c> of a graphic frame around the delegate that stores the result.
/// </para>
/// </remarks>
internal static class TransformReader
{
    private const string A = PptxNames.DrawingMl;

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly object s_owner = new();

    private static readonly Func<string, string, bool> s_isKnownAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "rot" or "flipH" or "flipV";

    /// <summary>Reads the <c>a:xfrm</c> of a shape or the <c>p:xfrm</c> of a graphic frame that the reader is on (SR-SHP-040).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="recorder">The recorder of the part, whose current target keeps what the element has beyond the transform; <see langword="null"/> to drop it.</param>
    /// <returns>The transform and the payloads that were kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static TransformRead ReadTransform(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder = null)
    {
        var walk = new Walk(context, reader, recorder, isGroup: false);
        ImmutableArray<PreservedPayload> kept = walk.Read();
        var transform = new DeclaredTransform(walk.Offset, walk.Extent, walk.Rotation, walk.FlipHorizontal, walk.FlipVertical);
        return new TransformRead(transform, kept);
    }

    /// <summary>Reads the <c>a:xfrm</c> of <c>p:grpSpPr</c> that the reader is on, with its child coordinate space (SR-SHP-041).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="recorder">The recorder of the part, whose current target keeps what the element has beyond the transform; <see langword="null"/> to drop it.</param>
    /// <returns>The transform and the payloads that were kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static GroupTransformRead ReadGroupTransform(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder = null)
    {
        var walk = new Walk(context, reader, recorder, isGroup: true);
        ImmutableArray<PreservedPayload> kept = walk.Read();
        var transform = new DeclaredGroupTransform(
            walk.Offset,
            walk.Extent,
            walk.ChildOffset,
            walk.ChildExtent,
            walk.Rotation,
            walk.FlipHorizontal,
            walk.FlipVertical);
        return new GroupTransformRead(transform, kept);
    }

    /// <summary>
    /// Reports PS0903 for a shape that has no transform (SR-SHP-042): the effective frame of a shape that is not a placeholder is zero-sized at (0, 0); a placeholder inherits its frame and is
    /// not reported. Call it when the walk over the shape properties ends without an <c>a:xfrm</c>, or when the shape has no shape properties.
    /// </summary>
    /// <param name="reader">The reader of the part, which locates the diagnostic.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when PS0903 was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
    public static bool ReportAbsent(PptxPartReader reader, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.Placeholder is not null)
        {
            return false;
        }

        reader.Report(DiagnosticDescriptors.MissingOrPartialTransform, default, Key("absent", reader.CurrentLocation()));
        return true;
    }

    /// <summary>Creates the reader of the <c>p:xfrm</c> of a graphic frame for <see cref="ShapeTreeSeams.RegisterChild"/> (SR-SHP-040).</summary>
    /// <param name="accept">Takes the shape and what was read; it stores the transform where the model has its slot.</param>
    /// <returns>The reader, which takes every <c>p:xfrm</c> it is called for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="accept"/> is <see langword="null"/>.</exception>
    public static ShapeChildReader CreateGraphicFrameReader(Action<Shape, TransformRead> accept)
    {
        ArgumentNullException.ThrowIfNull(accept);
        return (services, reader, shape) =>
        {
            accept(shape, ReadTransform(services.Context, reader, services.Recorder));
            return true;
        };
    }

    // The de-duplication key of a diagnostic of one element or attribute: the reporter keeps one diagnostic for each code and key of a part, and each place is its own.
    private static string Key(string what, DiagnosticLocation location)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{what}:{location.Line}:{location.Column}");
    }

    // Reads one coordinate attribute: a value outside the range of its simple type is clamped and reported with PS0909 (SR-SHP-046); every other fault is reported by the value reader.
    private static Length ReadCoordinate(PptxPartReader reader, PptxValueReader values, string attribute, CoordinateType type)
    {
        string? text = reader.GetAttribute(attribute);
        ValueParseResult<Length> parsed = OoxmlValues.ParseCoordinate(text, type, ParseStrictness.Lenient);
        if (parsed.Status == ValueParseStatus.Clamped)
        {
            reader.Report(DiagnosticDescriptors.CoordinateOutsideItsSimpleTypeRange, default, Key(attribute, reader.CurrentLocation()));
            return parsed.Value;
        }

        _ = values.TryParseCoordinate(text, attribute, type, out Length value, required: true, isAttribute: true);
        return value;
    }

    // The state of one read of a transform element.
    private sealed class Walk
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PreservedXmlRecorder? _recorder;
        private readonly bool _isGroup;
        private readonly ShapeChildTracker _tracker = new();
        private readonly PptxValueReader _values;

        public Walk(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder, bool isGroup)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(reader);
            _context = context;
            _reader = reader;
            _recorder = recorder;
            _isGroup = isGroup;
            _values = new PptxValueReader(context, reader);
        }

        public Point2D? Offset { get; private set; }

        public Size2D? Extent { get; private set; }

        public Point2D? ChildOffset { get; private set; }

        public Size2D? ChildExtent { get; private set; }

        public Angle? Rotation { get; private set; }

        public bool? FlipHorizontal { get; private set; }

        public bool? FlipVertical { get; private set; }

        // Reads the element the reader is on; returns the payloads that the recorder added for it.
        public ImmutableArray<PreservedPayload> Read()
        {
            _ = _reader.MoveToElement();
            DiagnosticLocation location = _reader.CurrentLocation();
            ReadAttributes();

            ImmutableArray<PreservedPayload> kept = [];
            if (_recorder is null)
            {
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
            }
            else
            {
                PreservedContent content = _recorder.Target.Preserved;
                int before = content.Count;
                using (_recorder.Enter(_recorder.Target, _tracker.KnownBefore))
                {
                    _ = _recorder.RecordUnknownAttributes(s_isKnownAttribute);
                    _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
                }

                kept = Since(content, before);
            }

            if (IsPartial())
            {
                _context.Scope.Diagnostics.Report(DiagnosticDescriptors.MissingOrPartialTransform, location, default, Key("partial", location));
            }

            return kept;
        }

        private bool IsPartial()
        {
            if (Offset is null || Extent is null)
            {
                return true;
            }

            return _isGroup && (ChildOffset is null) != (ChildExtent is null);
        }

        private void ReadAttributes()
        {
            if (_values.TryReadAngle("rot", AngleType.Angle, out Angle rotation))
            {
                Rotation = rotation;
            }

            if (_values.TryReadBoolean("flipH", out bool flipH))
            {
                FlipHorizontal = flipH;
            }

            if (_values.TryReadBoolean("flipV", out bool flipV))
            {
                FlipVertical = flipV;
            }
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool known = false;
            if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
            {
                switch (child.LocalName)
                {
                    case "off" when Offset is null:
                        Offset = ReadPoint();
                        known = true;
                        break;
                    case "ext" when Extent is null:
                        Extent = ReadSize();
                        known = true;
                        break;
                    case "chOff" when _isGroup && ChildOffset is null:
                        ChildOffset = ReadPoint();
                        known = true;
                        break;
                    case "chExt" when _isGroup && ChildExtent is null:
                        ChildExtent = ReadSize();
                        known = true;
                        break;
                    default:
                        break;
                }
            }

            if (!known)
            {
                _recorder?.OnUnhandledChild(in child, reader);
            }

            _tracker.Add(known);
        }

        private Point2D ReadPoint()
        {
            Length x = ReadCoordinate(_reader, _values, "x", CoordinateType.Coordinate);
            Length y = ReadCoordinate(_reader, _values, "y", CoordinateType.Coordinate);
            return new Point2D(x, y);
        }

        private Size2D ReadSize()
        {
            Length width = ReadCoordinate(_reader, _values, "cx", CoordinateType.PositiveCoordinate);
            Length height = ReadCoordinate(_reader, _values, "cy", CoordinateType.PositiveCoordinate);
            return new Size2D(width, height);
        }

        // The payloads that the content of the target gained since count.
        private static ImmutableArray<PreservedPayload> Since(PreservedContent content, int before)
        {
            if (content.Count <= before)
            {
                return [];
            }

            ImmutableArray<PreservedPayload>.Builder builder = ImmutableArray.CreateBuilder<PreservedPayload>(content.Count - before);
            for (int i = before; i < content.Count; i++)
            {
                builder.Add(content[i]);
            }

            return builder.MoveToImmutable();
        }
    }
}
