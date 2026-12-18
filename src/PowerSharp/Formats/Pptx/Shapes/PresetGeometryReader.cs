// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>Preset geometry that <see cref="PresetGeometryReader"/> read, with what the element held beyond it.</summary>
/// <param name="Geometry">The geometry as the element declares it.</param>
/// <param name="Preserved">
/// The payloads that the read recorded for <c>a:prstGeom</c> itself: attributes other than <c>prst</c> that no mapper reads, and children that are not the first <c>a:avLst</c>. They are also on the node that was the
/// target of the recorder, which owns them in the model; the writer of that node must not write them a second time. Empty when no recorder was given or nothing was kept.
/// </param>
/// <param name="AdjustmentListPreserved">
/// The payloads that the read recorded inside <c>a:avLst</c>: its own attributes and the children that are not a valid <c>a:gd</c> (a <c>gd</c> with a name or formula that is not usable, one beyond the guide limit, and
/// any other element), anchored among the <c>a:gd</c> that the geometry holds. They are on the same node as <see cref="Preserved"/>; empty under the same conditions.
/// </param>
internal readonly record struct PresetGeometryRead(
    PresetGeometry Geometry,
    ImmutableArray<PreservedPayload> Preserved,
    ImmutableArray<PreservedPayload> AdjustmentListPreserved);

/// <summary>
/// Reads <c>a:prstGeom</c> (<c>CT_PresetGeometry2D</c>, ECMA-376 Part 1 section 20.1.9.18) into <see cref="PresetGeometry"/>: the preset by its token and the adjust values declared in <c>a:avLst</c> (spec 09
/// section 3.5, SR-SHP-050, SR-SHP-051, FR-SHP-087, FR-SHP-101).
/// </summary>
/// <remarks>
/// <para>
/// <b>Preset.</b> <c>prst</c> maps through the 187-entry token table (<see cref="PresetShapeTokens"/>), ordinally and case-sensitively. A token that is not in the schema, an empty one included, reads as
/// <see cref="PresetShape.Unknown"/> with the token kept as <see cref="PresetGeometry.RawToken"/> and is reported with PS0906 (FR-SHP-087); the evaluator draws it as <c>rect</c>. A missing <c>prst</c> (it is required) is
/// reported with PS0410 and reads as <see cref="PresetShape.Rectangle"/>, which is also what the writer then writes.
/// </para>
/// <para>
/// <b>Adjust values.</b> Every <c>a:gd</c> of the first <c>a:avLst</c> with a name and a formula that parses becomes a declared <see cref="GeometryGuide"/>, in file order, repeated names included (the last one wins in
/// evaluation, FR-SHP-083). The formula keeps the text of the file (<see cref="GuideFormula.OriginalText"/>), so a formula that is not <c>val</c> is written back verbatim; it is evaluated by
/// <see cref="GeometryEvaluator"/> with the built-in guides only (SR-SHP-051). A formula that refers to anything else is kept and reported with PS0907 at the read, as the evaluation reports it, and evaluates to 0.
/// A <c>gd</c> without a name or with a formula that does not parse (an unknown operator, a wrong operand count, a literal out of range, FR-SHP-101) is reported with PS0907 naming the guide and the position of the
/// token, and is not declared; the adjust value then has its default, and the element stays in the file as a preserved child of <c>a:avLst</c>. More declared adjust values than <c>MaxGeometryGuides</c>
/// (spec 09 section 8, FR-SHP-303) are not declared either: they are preserved the same way and reported once with PS0907.
/// </para>
/// <para>
/// <b>Preservation.</b> With a recorder, the attributes of <c>a:prstGeom</c> and <c>a:avLst</c> that no mapper reads, a second <c>a:avLst</c>, every other child (in any namespace), and what the geometry cannot hold
/// of <c>a:avLst</c> go to the current target of the recorder, at <c>BeforeChild(k)</c> where k counts the mapped children before them (a frame of the element for <c>a:prstGeom</c>, one of <c>a:avLst</c> for the list).
/// <see cref="PresetGeometryRead.Preserved"/> and <see cref="PresetGeometryRead.AdjustmentListPreserved"/> tell them apart. Unknown attributes of an <c>a:gd</c> are dropped: a guide is a value of the model, not a
/// node that can hold payloads.
/// </para>
/// <para>
/// <b>Wiring.</b> The model has no geometry slot on <see cref="Shape"/> yet: the reader of <c>p:spPr</c> (chapter 10) calls <see cref="IsPresetGeometry"/> on each child and <see cref="Read"/> on a match, and puts the
/// result in <see cref="ShapeGeometryTable"/>.
/// </para>
/// </remarks>
internal static class PresetGeometryReader
{
    private const string A = PptxNames.DrawingMl;

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly object s_owner = new();

    private static readonly Func<string, string, bool> s_isKnownGeometryAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && name is "prst";

    private static readonly Func<string, string, bool> s_isKnownListAttribute = static (_, _) => false;

    /// <summary>Tells whether the reader is on the <c>a:prstGeom</c> element.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the reader is on the start tag of <c>a:prstGeom</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsPresetGeometry(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element
            && string.Equals(reader.LocalName, "prstGeom", StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, A, StringComparison.Ordinal);
    }

    /// <summary>Reads the <c>a:prstGeom</c> that the reader is on (SR-SHP-050).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="recorder">The recorder of the part, whose current target keeps what the element has beyond the geometry; <see langword="null"/> to drop it.</param>
    /// <returns>The geometry and the payloads that were kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static PresetGeometryRead Read(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder = null)
    {
        var walk = new Walk(context, reader, recorder);
        return walk.Read();
    }

    // The de-duplication key of a diagnostic of one element or attribute: the reporter keeps one diagnostic for each code and key of a part, and each place is its own.
    private static string Key(string what, DiagnosticLocation location)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{what}:{location.Line}:{location.Column}");
    }

    // The state of one read of a:prstGeom.
    private sealed class Walk
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PreservedXmlRecorder? _recorder;
        private readonly ShapeChildTracker _tracker = new();
        private readonly ShapeChildTracker _guideTracker = new();
        private readonly List<GeometryGuide> _guides = [];
        private readonly long _limit;
        private bool _hasList;
        private bool _limitReported;
        private int _listStart;
        private int _listEnd;

        public Walk(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(reader);
            _context = context;
            _reader = reader;
            _recorder = recorder;
            _limit = context.Scope.Limits.MaxGeometryGuides;
        }

        public PresetGeometryRead Read()
        {
            _ = _reader.MoveToElement();
            if (_reader.NodeType != XmlNodeType.Element)
            {
                throw new ArgumentException("The reader must be on the start tag of the element.", "reader");
            }

            (PresetShape preset, string? rawToken) = ReadPreset();

            ImmutableArray<PreservedPayload> geometryKept = [];
            ImmutableArray<PreservedPayload> listKept = [];
            if (_recorder is null)
            {
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
            }
            else
            {
                PreservedContent content = _recorder.Target.Preserved;
                int before = content.Count;
                _listStart = _listEnd = -1;
                using (_recorder.Enter(_recorder.Target, _tracker.KnownBefore))
                {
                    _ = _recorder.RecordUnknownAttributes(s_isKnownGeometryAttribute);
                    _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
                }

                (geometryKept, listKept) = Split(content, before, _listStart, _listEnd);
            }

            return new PresetGeometryRead(new PresetGeometry(preset, _guides, rawToken), geometryKept, listKept);
        }

        private (PresetShape Preset, string? RawToken) ReadPreset()
        {
            string? token = _reader.GetAttribute("prst");
            if (token is null)
            {
                _ = new PptxValueReader(_context, _reader).TryReadString("prst", out _, required: true);
                return (PresetShape.Rectangle, null);
            }

            if (PresetShapeTokens.TryParse(token, out PresetShape preset))
            {
                return (preset, null);
            }

            DiagnosticLocation location = _reader.CurrentLocation("prst");
            _context.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownPresetGeometryOrTextWarp, location, default, Key("prst", location));
            return (PresetShape.Unknown, token);
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool known = false;
            if (!_hasList && string.Equals(child.Namespace, A, StringComparison.Ordinal) && string.Equals(child.LocalName, "avLst", StringComparison.Ordinal))
            {
                _hasList = true;
                ReadList();
                known = true;
            }

            if (!known)
            {
                _recorder?.OnUnhandledChild(in child, reader);
            }

            _tracker.Add(known);
        }

        // The reader is on a:avLst: the guides are read as the children of the list, with a frame of their own so that what is kept is anchored among them.
        private void ReadList()
        {
            _ = _reader.MoveToElement();
            if (_recorder is null)
            {
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnListChild);
                return;
            }

            PreservedContent content = _recorder.Target.Preserved;
            _listStart = content.Count;
            using (_recorder.Enter(_recorder.Target, _guideTracker.KnownBefore))
            {
                _ = _recorder.RecordUnknownAttributes(s_isKnownListAttribute);
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnListChild);
            }

            _listEnd = content.Count;
        }

        private void OnListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool known = string.Equals(child.Namespace, A, StringComparison.Ordinal) && string.Equals(child.LocalName, "gd", StringComparison.Ordinal) && TryReadGuide();
            if (!known)
            {
                _recorder?.OnUnhandledChild(in child, reader);
            }

            _guideTracker.Add(known);
        }

        // The reader is on a:gd. Returns whether the guide was declared.
        private bool TryReadGuide()
        {
            string? name = _reader.GetAttribute("name");
            string? formulaText = _reader.GetAttribute("fmla");
            if (_guides.Count >= _limit)
            {
                ReportLimit();
                return false;
            }

            if (string.IsNullOrEmpty(name))
            {
                ReportInvalid(name ?? string.Empty, formulaText is null ? "the guide has no name" : "the guide has an empty name", "name");
                return false;
            }

            if (formulaText is null)
            {
                ReportInvalid(name, "the guide has no formula", "fmla");
                return false;
            }

            if (!GuideFormula.TryParseCore(formulaText, out GuideFormula? formula, out GuideFormula.ParseError error))
            {
                ReportInvalid(name, error.Reason, string.Create(CultureInfo.InvariantCulture, $"token {error.Token}, position {error.Position}"));
                return false;
            }

            ReportNotBuiltIn(name, formula);
            _guides.Add(new GeometryGuide(name, formula));
            return true;
        }

        // An adjust value sees the built-in guides only (SR-SHP-051); the evaluator reports the same when it computes the value, here it is reported at the read.
        private void ReportNotBuiltIn(string name, GuideFormula formula)
        {
            string? bad = NotBuiltIn(formula.A) ?? NotBuiltIn(formula.B.GetValueOrDefault()) ?? NotBuiltIn(formula.C.GetValueOrDefault());
            if (bad is not null)
            {
                ReportInvalid(name, "an adjust value may refer to the built-in guides only; it evaluates to 0", bad);
            }
        }

        private static string? NotBuiltIn(GeometryValue value)
        {
            return value.GuideName is { } guide && !BuiltInGuides.TryFind(guide, out _) ? guide : null;
        }

        private void ReportInvalid(string guide, string reason, string reference)
        {
            DiagnosticLocation location = _reader.CurrentLocation();
            string guideText = MessageText.Sanitize(guide);
            string referenceText = MessageText.Sanitize(reference);
            _context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.InvalidGeometry,
                location,
                [
                    new KeyValuePair<string, string>("guide", guideText),
                    new KeyValuePair<string, string>("reference", referenceText),
                    new KeyValuePair<string, string>("reason", MessageText.Sanitize(reason)),
                ],
                Key(string.Concat("gd:", referenceText), location));
        }

        private void ReportLimit()
        {
            if (_limitReported)
            {
                return;
            }

            _limitReported = true;
            DiagnosticLocation location = _reader.CurrentLocation();
            string reason = string.Create(
                CultureInfo.InvariantCulture,
                $"the geometry declares more than the limit of {_limit} adjust values; the rest are preserved and not evaluated");
            _context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.InvalidGeometry,
                location,
                [
                    new KeyValuePair<string, string>("guide", "(whole geometry)"),
                    new KeyValuePair<string, string>("reference", "MaxGeometryGuides"),
                    new KeyValuePair<string, string>("reason", reason),
                ],
                Key("limit", location));
        }

        // The payloads that the target gained since before, with those between listStart and listEnd (the list of adjust values) apart from the others.
        private static (ImmutableArray<PreservedPayload> Geometry, ImmutableArray<PreservedPayload> List) Split(PreservedContent content, int before, int listStart, int listEnd)
        {
            if (content.Count <= before)
            {
                return ([], []);
            }

            ImmutableArray<PreservedPayload>.Builder geometry = ImmutableArray.CreateBuilder<PreservedPayload>();
            ImmutableArray<PreservedPayload>.Builder list = ImmutableArray.CreateBuilder<PreservedPayload>();
            for (int i = before; i < content.Count; i++)
            {
                (listStart >= 0 && i >= listStart && i < listEnd ? list : geometry).Add(content[i]);
            }

            return (geometry.ToImmutable(), list.ToImmutable());
        }
    }
}

/// <summary>
/// The geometry of the shapes of one part, keyed by shape: the model has no geometry slot on <see cref="Shape"/> yet, so the reader of <c>p:spPr</c> puts what <see cref="PresetGeometryReader"/> (and later the reader
/// of custom geometry, <see cref="CustomGeometryReader"/>) read here and the writer takes it from here (T09.05.02, T09.04.03), the same way <see cref="ShapeTransformTable"/> holds transforms. Each entry also keeps the geometry as it was read and the payloads
/// that its elements kept, so that an unchanged geometry is written as read. Not thread-safe: one table belongs to one read or write of a part.
/// </summary>
internal sealed class ShapeGeometryTable
{
    private readonly Dictionary<Shape, Entry> _entries = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number of shapes with an entry.</summary>
    public int Count => _entries.Count;

    /// <summary>Records the preset geometry that was read for a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="read">What the reader returned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public void SetRead(Shape shape, PresetGeometryRead read)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _entries[shape] = new Entry(
            read.Geometry,
            read.Geometry,
            read.Preserved.IsDefault ? [] : read.Preserved,
            read.AdjustmentListPreserved.IsDefault ? [] : read.AdjustmentListPreserved);
    }

    /// <summary>Records the custom geometry that was read for a shape (<see cref="CustomGeometryReader"/>).</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="read">What the reader returned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public void SetRead(Shape shape, CustomGeometryRead read)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _entries[shape] = new Entry(read.Geometry, read.Geometry, [], [], read);
    }

    /// <summary>Gets what <see cref="CustomGeometryReader"/> returned for a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="read">What the reader returned, or the default value.</param>
    /// <returns><see langword="true"/> when custom geometry was read for the shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool TryGetCustomRead(Shape shape, out CustomGeometryRead read)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (_entries.TryGetValue(shape, out Entry? entry) && entry.CustomRead is { } found)
        {
            read = found;
            return true;
        }

        read = default;
        return false;
    }

    /// <summary>
    /// Records what the read of <c>p:spPr</c> kept for the element itself (<see cref="GeometryMapping"/>): its attributes other than <c>bwMode</c> and the children that nobody read, apart from the geometry and the
    /// transform. The shape holds the payloads too; they go back into <c>p:spPr</c>. The shape has an entry from now on, whether or not it has geometry, which tells a shape whose <c>p:spPr</c> was read from one that was not.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="preserved">The payloads, in the order of the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public void SetPropertiesRead(Shape shape, ImmutableArray<PreservedPayload> preserved)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ImmutableArray<PreservedPayload> own = preserved.IsDefault ? [] : preserved;
        _entries[shape] = _entries.TryGetValue(shape, out Entry? entry) ? entry with { PropertiesPreserved = own } : new Entry(null, null, [], [], null, own);
    }

    /// <summary>Sets the geometry of a shape, keeping what the read recorded for it.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="geometry">The geometry, or <see langword="null"/> to write none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public void Set(Shape shape, ShapeGeometry? geometry)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _entries[shape] = _entries.TryGetValue(shape, out Entry? entry) ? entry with { Geometry = geometry } : new Entry(geometry, null, [], []);
    }

    /// <summary>Gets the geometry of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The geometry, or <see langword="null"/> when the shape has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public ShapeGeometry? Get(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _entries.TryGetValue(shape, out Entry? entry) ? entry.Geometry : null;
    }

    /// <summary>Gets everything the table holds for a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="entry">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the shape has an entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool TryGetEntry(Shape shape, [NotNullWhen(true)] out Entry? entry)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _entries.TryGetValue(shape, out entry);
    }

    /// <summary>Moves the entry of a shape to another, as <see cref="NonVisualPropertiesReader.TransferPreservation"/> does when a staging shape is replaced.</summary>
    /// <param name="from">The shape that has the entry.</param>
    /// <param name="to">The shape that takes it over.</param>
    /// <exception cref="ArgumentNullException"><paramref name="from"/> or <paramref name="to"/> is <see langword="null"/>.</exception>
    public void Transfer(Shape from, Shape to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (_entries.Remove(from, out Entry? entry))
        {
            _entries[to] = entry;
        }
    }

    /// <summary>What the table holds for one shape.</summary>
    /// <param name="Geometry">The geometry of the shape, or <see langword="null"/>.</param>
    /// <param name="ReadGeometry">The geometry as it was read, or <see langword="null"/> when none was read.</param>
    /// <param name="Preserved">The payloads that the geometry element kept; the shape holds them.</param>
    /// <param name="AdjustmentListPreserved">The payloads that the adjust value list kept, anchored among its guides; the shape holds them.</param>
    /// <param name="CustomRead">
    /// What <see cref="CustomGeometryReader"/> returned for the shape, or <see langword="null"/> when no custom geometry was read: the children and path attributes that the file declared, for the writer of custom
    /// geometry (<see cref="CustomGeometryWriter"/>), and the payloads that its elements kept, which the shape holds.
    /// </param>
    /// <param name="PropertiesPreserved">
    /// The payloads that <c>p:spPr</c> itself kept (<see cref="SetPropertiesRead"/>): attributes other than <c>bwMode</c> and children that no reader took, which the shape holds; default when the element was not read.
    /// </param>
    internal sealed record Entry(
        ShapeGeometry? Geometry,
        ShapeGeometry? ReadGeometry,
        ImmutableArray<PreservedPayload> Preserved,
        ImmutableArray<PreservedPayload> AdjustmentListPreserved,
        CustomGeometryRead? CustomRead = null,
        ImmutableArray<PreservedPayload> PropertiesPreserved = default);
}
