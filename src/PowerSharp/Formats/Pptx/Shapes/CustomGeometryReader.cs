// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>The children of <c>a:custGeom</c> that a file declared, including the empty ones, so that the writer can put back what the file had (<see cref="CustomGeometryWriter"/>, T09.04.03).</summary>
[Flags]
internal enum CustomGeometryChildren
{
    /// <summary>None of the children.</summary>
    None = 0,

    /// <summary><c>a:avLst</c>.</summary>
    AdjustList = 1,

    /// <summary><c>a:gdLst</c>.</summary>
    GuideList = 2,

    /// <summary><c>a:ahLst</c>.</summary>
    HandleList = 4,

    /// <summary><c>a:cxnLst</c>.</summary>
    SiteList = 8,

    /// <summary><c>a:rect</c>.</summary>
    TextRect = 16,

    /// <summary><c>a:pathLst</c>.</summary>
    PathList = 32,
}

/// <summary>The attributes of an <c>a:path</c> that a file wrote, also the ones with their default value (SR-SHP-058).</summary>
[Flags]
internal enum DeclaredPathAttributes
{
    /// <summary>None of the attributes.</summary>
    None = 0,

    /// <summary><c>w</c>.</summary>
    Width = 1,

    /// <summary><c>h</c>.</summary>
    Height = 2,

    /// <summary><c>fill</c>, with a token of <c>ST_PathFillMode</c>. A token outside the type is not declared: it is a preserved attribute of the path.</summary>
    Fill = 4,

    /// <summary><c>stroke</c>.</summary>
    Stroke = 8,

    /// <summary><c>extrusionOk</c>.</summary>
    ExtrusionOk = 16,
}

/// <summary>The elements of custom geometry that hold preserved payloads of their own.</summary>
internal enum CustomGeometryElement
{
    /// <summary><c>a:custGeom</c> itself.</summary>
    Geometry,

    /// <summary><c>a:avLst</c>.</summary>
    AdjustList,

    /// <summary><c>a:gdLst</c>.</summary>
    GuideList,

    /// <summary><c>a:ahLst</c>.</summary>
    HandleList,

    /// <summary><c>a:cxnLst</c>.</summary>
    SiteList,

    /// <summary><c>a:rect</c>.</summary>
    TextRect,

    /// <summary><c>a:pathLst</c>.</summary>
    PathList,

    /// <summary>One <c>a:path</c>; the index is its position in <see cref="CustomGeometry.Paths"/>.</summary>
    Path,
}

/// <summary>The payloads that the read recorded for one element of custom geometry.</summary>
/// <param name="Element">The element.</param>
/// <param name="Index">The position of the path in <see cref="CustomGeometry.Paths"/> for <see cref="CustomGeometryElement.Path"/>, else 0.</param>
/// <param name="Payloads">
/// The attributes that no mapper reads and the children that are not modeled, in the order the recorder kept them, each anchored among the children of the element that the geometry holds
/// (<c>BeforeChild(k)</c> counts the modeled children before it: guides, handles, sites, paths or commands). They are also on the node that was the target of the recorder.
/// </param>
internal readonly record struct CustomGeometryPreserved(CustomGeometryElement Element, int Index, ImmutableArray<PreservedPayload> Payloads);

/// <summary>Custom geometry that <see cref="CustomGeometryReader"/> read, with what the file declared beyond the model.</summary>
/// <param name="Geometry">The geometry as the element declares it.</param>
/// <param name="Children">The children of <c>a:custGeom</c> that the file had, the empty ones included.</param>
/// <param name="PathAttributes">For each path of <paramref name="Geometry"/>, in order, the attributes that the file wrote; the writer omits the others at their default.</param>
/// <param name="LimitExceeded">
/// <see langword="true"/> when the element has more guides, path commands, paths, connection sites or handles than <c>MaxGeometryGuides</c>, <c>MaxGeometryPathCommands</c>, <c>MaxGeometryPaths</c>, <c>MaxGeometryConnectionSites</c> or <c>MaxGeometryHandles</c> allow (FR-SHP-303): the geometry holds the first ones up to
/// the limit, the rest are preserved, and the owner of the shape evaluates the shape as empty geometry.
/// </param>
/// <param name="Preserved">
/// The payloads that the read recorded, by element (those of <see cref="CustomGeometryElement.Geometry"/>, the lists and the paths); empty when no recorder was given or nothing was kept. The node that was the
/// target of the recorder owns them in the model; the writer of that node must not write them a second time.
/// </param>
internal readonly record struct CustomGeometryRead(
    CustomGeometry Geometry,
    CustomGeometryChildren Children,
    ImmutableArray<DeclaredPathAttributes> PathAttributes,
    bool LimitExceeded,
    ImmutableArray<CustomGeometryPreserved> Preserved)
{
    /// <summary>Gets the payloads that were kept for one element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="index">The position of the path for <see cref="CustomGeometryElement.Path"/>, else 0.</param>
    /// <returns>The payloads, empty when none were kept.</returns>
    public ImmutableArray<PreservedPayload> PreservedOf(CustomGeometryElement element, int index = 0)
    {
        if (!Preserved.IsDefault)
        {
            foreach (CustomGeometryPreserved entry in Preserved)
            {
                if (entry.Element == element && entry.Index == index)
                {
                    return entry.Payloads;
                }
            }
        }

        return [];
    }
}

/// <summary>
/// Reads <c>a:custGeom</c> (<c>CT_CustomGeometry2D</c>, ECMA-376 Part 1 section 20.1.9.8) into <see cref="CustomGeometry"/> (spec 09 section 3.5, SR-SHP-052 to SR-SHP-059, TR-SHP-003).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <c>a:avLst</c>, <c>a:gdLst</c>, <c>a:ahLst</c>, <c>a:cxnLst</c>, <c>a:rect</c> and <c>a:pathLst</c> map to the members of <see cref="CustomGeometry"/>, the first of each kind and in any order.
/// An <c>a:gd</c> keeps the text of its formula (<see cref="GuideFormula.OriginalText"/>, SR-SHP-053); <c>a:ahXY</c> and <c>a:ahPolar</c> map to <see cref="XYHandle"/> and <see cref="PolarHandle"/> (SR-SHP-054,
/// SR-SHP-055), <c>a:cxn</c> to <see cref="ConnectionSite"/> (SR-SHP-056), <c>a:rect</c> to <see cref="GeometryTextRect"/> (SR-SHP-057), <c>a:path</c> to <see cref="GeometryPath"/> with <c>w</c> and <c>h</c> as
/// <c>ST_PositiveCoordinate</c> (0 when absent), <c>fill</c> normal, <c>stroke</c> and <c>extrusionOk</c> true when absent (SR-SHP-058), and its commands to <see cref="PathCommand"/> in order (SR-SHP-059). Every
/// <c>ST_AdjCoordinate</c> and <c>ST_AdjAngle</c> attribute is a <see cref="GeometryValue"/>: an integer is a literal (an angle in 60,000ths of a degree), anything else is the name of a guide.
/// </para>
/// <para>
/// <b>Malformed content</b> is reported with PS0907 and the rest of the shape loads (FR-SHP-101, FR-SHP-120, TR-SHP-003):
/// </para>
/// <list type="bullet">
/// <item><description>an <c>a:gd</c> without a name or formula, or with a formula that does not parse (unknown operator, wrong operand count, a literal beyond 2^40, FR-SHP-101), is not declared and stays in the file as a preserved child of its list;</description></item>
/// <item><description>a reference to a name that is neither built in nor defined, to the guide itself, to a later guide (which is also how a cycle shows), or from an adjust value to anything but a built-in guide, is kept and evaluates to 0 (FR-SHP-120); it is reported at the read as the evaluation will report it;</description></item>
/// <item><description>a literal that the model cannot hold (beyond 2^40, or beyond 32 bits for an angle) is limited to the bound, a value with an empty text or a name that is not printable ASCII reads as 0;</description></item>
/// <item><description>an element whose required attributes are missing (<c>a:rect</c>, <c>a:cxn</c>, <c>a:arcTo</c>) is not modeled and stays in the file as a preserved child of its container; one whose required children are wrong (a command or handle whose <c>a:pt</c> or <c>a:pos</c> children are missing, repeated or without <c>x</c> or <c>y</c>) is reported and dropped, because its children have been read when that is known;</description></item>
/// <item><description>a missing <c>a:pathLst</c> (required) is reported and the geometry has no path;</description></item>
/// <item><description>a token of <c>fill</c> outside <c>ST_PathFillMode</c> is reported with PS1002, reads as normal, and the attribute stays in the file as a preserved attribute of the path.</description></item>
/// </list>
/// <para>
/// <b>Limits</b> (FR-SHP-303). Adjust values and guides count together against <c>MaxGeometryGuides</c>, path commands against <c>MaxGeometryPathCommands</c>, paths against <c>MaxGeometryPaths</c>, connection sites against
/// <c>MaxGeometryConnectionSites</c> and adjust handles against <c>MaxGeometryHandles</c> (<see cref="ResourceLimits"/>). The definitions beyond the limit are preserved, not modeled, reported once for each limit with PS0907, and
/// <see cref="CustomGeometryRead.LimitExceeded"/> tells the owner to evaluate the shape as empty geometry.
/// </para>
/// <para>
/// <b>Preservation.</b> With a recorder, the attributes of each element that no mapper reads and its children that are not modeled (other elements, a second list of a kind, malformed ones, definitions beyond the limit)
/// go to the current target of the recorder, at <c>BeforeChild(k)</c> where k counts the modeled children of that element before them; <see cref="CustomGeometryRead.Preserved"/> tells which element each belongs to.
/// What lies inside a guide, a handle, a site, a command or a point (unknown attributes, unknown children) is on the target too, with the path of the element (<see cref="ValueElementContent"/>), and not in that list.
/// </para>
/// <para>
/// <b>Wiring.</b> The reader of <c>p:spPr</c> (chapter 10) calls <see cref="IsCustomGeometry"/> on each child and <see cref="Read"/> on a match, and puts the result in <see cref="ShapeGeometryTable"/> with
/// <see cref="ShapeGeometryTable.SetRead(Shape, CustomGeometryRead)"/>; <see cref="CustomGeometryWriter"/> (T09.04.03) writes it back.
/// </para>
/// </remarks>
internal static class CustomGeometryReader
{
    private const string A = PptxNames.DrawingMl;

    // The paths of the lists whose elements keep their other content (ValueElementContent).
    internal const string HandleList = GeometryElementContent.Custom + "/ahLst";
    internal const string SiteList = GeometryElementContent.Custom + "/cxnLst";
    internal const string PathList = GeometryElementContent.Custom + "/pathLst";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly object s_owner = new();

    private static readonly string[] s_guideAttributes = ["name", "fmla"];

    private static readonly string[] s_xyAttributes = ["gdRefX", "minX", "maxX", "gdRefY", "minY", "maxY"];

    private static readonly string[] s_polarAttributes = ["gdRefR", "minR", "maxR", "gdRefAng", "minAng", "maxAng"];

    private static readonly string[] s_siteAttributes = ["ang"];

    private static readonly string[] s_arcAttributes = ["wR", "hR", "stAng", "swAng"];

    private static readonly string[] s_pointAttributes = ["x", "y"];

    private static readonly Func<string, string, bool> s_isKnownNone = static (_, _) => false;

    private static readonly Func<string, string, bool> s_isKnownRectAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && name is "l" or "t" or "r" or "b";

    /// <summary>Tells whether the reader is on the <c>a:custGeom</c> element.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the reader is on the start tag of <c>a:custGeom</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsCustomGeometry(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element
            && string.Equals(reader.LocalName, "custGeom", StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, A, StringComparison.Ordinal);
    }

    /// <summary>Reads the <c>a:custGeom</c> that the reader is on (SR-SHP-052).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="recorder">The recorder of the part, whose current target keeps what the element has beyond the geometry; <see langword="null"/> to drop it.</param>
    /// <returns>The geometry and what was kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static CustomGeometryRead Read(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder = null)
    {
        var walk = new Walk(context, reader, recorder);
        return walk.Read();
    }

    // The de-duplication key of a diagnostic of one element or attribute: the reporter keeps one diagnostic for each code and key of a part, and each place is its own.
    private static string Key(string what, DiagnosticLocation location)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{what}:{location.Line}:{location.Column}");
    }

    // An optional sign and at least one ASCII digit: the shape of an integer literal.
    private static bool IsIntegerText(ReadOnlySpan<char> token)
    {
        int start = token[0] is '-' or '+' ? 1 : 0;
        if (start == token.Length)
        {
            return false;
        }

        for (int i = start; i < token.Length; i++)
        {
            if (!char.IsAsciiDigit(token[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseFill(string text, out PathFillMode mode)
    {
        switch (text)
        {
            case "none":
                mode = PathFillMode.None;
                return true;
            case "norm":
                mode = PathFillMode.Normal;
                return true;
            case "lighten":
                mode = PathFillMode.Lighten;
                return true;
            case "lightenLess":
                mode = PathFillMode.LightenLess;
                return true;
            case "darken":
                mode = PathFillMode.Darken;
                return true;
            case "darkenLess":
                mode = PathFillMode.DarkenLess;
                return true;
            default:
                mode = PathFillMode.Normal;
                return false;
        }
    }

    private enum Outcome
    {
        // The model holds the child.
        Known,

        // The reader is still on the start tag of the child: it can be kept as raw XML.
        Unknown,

        // The child was read and found malformed: it is reported and gone.
        Dropped,
    }

    // Where the reader is in the walk: the element whose children are dispatched, and the known children among them so far.
    private sealed class Container
    {
        public Container(CustomGeometryElement kind)
        {
            Kind = kind;
        }

        public CustomGeometryElement Kind { get; }

        public ShapeChildTracker Tracker { get; } = new();
    }

    // The state of one read of a:custGeom.
    private sealed class Walk
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PreservedXmlRecorder? _recorder;
        private readonly PptxValueReader _values;
        private readonly long _guideLimit;
        private readonly long _commandLimit;
        private readonly long _pathLimit;
        private readonly long _siteLimit;
        private readonly long _handleLimit;
        private readonly Func<string, string, bool> _isKnownPathAttribute;
        private readonly Stack<Container> _stack = new();
        private readonly List<GeometryGuide> _adjusts = [];
        private readonly List<GeometryGuide> _guides = [];
        private readonly List<AdjustHandle> _handles = [];
        private readonly List<ConnectionSite> _sites = [];
        private readonly List<GeometryPath> _paths = [];
        private readonly List<DeclaredPathAttributes> _pathAttributes = [];
        private readonly List<PathCommand> _commands = [];
        private readonly List<GeometryPoint> _points = [];
        private readonly List<(CustomGeometryElement Kind, int Index)> _scopes = [];
        private readonly List<int> _owner = [];
        private readonly HashSet<string> _reportedNames = new(StringComparer.Ordinal);
        private readonly PreservedContent? _content;
        private readonly int _before;
        private DiagnosticLocation _location;
        private GeometryTextRect? _textRect;
        private CustomGeometryChildren _children;
        private long _guideCount;
        private long _commandCount;
        private bool _guideLimitReported;
        private bool _commandLimitReported;
        private bool _pathLimitReported;
        private bool _siteLimitReported;
        private bool _handleLimitReported;
        private bool _limitExceeded;
        private bool _keepFill;
        private int _childIndex;
        private string _childName = string.Empty;
        private int _pathIndex;
        private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);
        private string _pointName = "pt";
        private string? _pointOwner;
        private int _pointElements;
        private bool _pointsValid;

        public Walk(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(reader);
            _context = context;
            _reader = reader;
            _recorder = recorder;
            _values = new PptxValueReader(context, reader);
            _guideLimit = context.Scope.Limits.MaxGeometryGuides;
            _commandLimit = context.Scope.Limits.MaxGeometryPathCommands;
            _pathLimit = context.Scope.Limits.MaxGeometryPaths;
            _siteLimit = context.Scope.Limits.MaxGeometryConnectionSites;
            _handleLimit = context.Scope.Limits.MaxGeometryHandles;
            _isKnownPathAttribute = IsKnownPathAttribute;
            _location = reader.CurrentLocation();
            if (recorder is not null)
            {
                _content = recorder.Target.Preserved;
                _before = _content.Count;
            }
        }

        public CustomGeometryRead Read()
        {
            _ = _reader.MoveToElement();
            if (_reader.NodeType != XmlNodeType.Element)
            {
                throw new ArgumentException("The reader must be on the start tag of the element.", "reader");
            }

            _location = _reader.CurrentLocation();
            ReadContainer(CustomGeometryElement.Geometry, 0);

            if ((_children & CustomGeometryChildren.PathList) == 0)
            {
                ReportAt(_location, "custom geometry", "pathLst", "the required a:pathLst is missing, so the geometry has no path", "pathLst");
            }

            if (!_limitExceeded)
            {
                Analyze();
            }

            var geometry = new CustomGeometry(_adjusts, _guides, _handles, _sites, _textRect, _paths) { ExceedsLimit = _limitExceeded };
            return new CustomGeometryRead(geometry, _children, [.. _pathAttributes], _limitExceeded, BuildPreserved());
        }

        // ---- the walk ----

        // The reader is on an element whose children are dispatched to OnChild; the element keeps its own frame so that what is kept is anchored among its modeled children.
        private void ReadContainer(CustomGeometryElement kind, int index)
        {
            _ = _reader.MoveToElement();
            var container = new Container(kind);
            int scope = _scopes.Count;
            _scopes.Add((kind, index));
            int start = _content is null ? 0 : _content.Count - _before;
            _stack.Push(container);
            if (_recorder is null)
            {
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
            }
            else
            {
                using (_recorder.Enter(_recorder.Target, container.Tracker.KnownBefore))
                {
                    _ = _recorder.RecordUnknownAttributes(KnownAttributesOf(kind));
                    _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
                }
            }

            _ = _stack.Pop();
            if (_content is not null)
            {
                Claim(start, _content.Count - _before, scope);
            }
        }

        private Func<string, string, bool> KnownAttributesOf(CustomGeometryElement kind)
        {
            return kind switch
            {
                CustomGeometryElement.TextRect => s_isKnownRectAttribute,
                CustomGeometryElement.Path => _isKnownPathAttribute,
                _ => s_isKnownNone,
            };
        }

        private bool IsKnownPathAttribute(string namespaceUri, string name)
        {
            return namespaceUri.Length == 0 && (name is "w" or "h" or "stroke" or "extrusionOk" || (name == "fill" && !_keepFill));
        }

        // The payloads in [start, end) that no inner element claimed belong to the scope.
        private void Claim(int start, int end, int scope)
        {
            while (_owner.Count < end)
            {
                _owner.Add(-1);
            }

            for (int i = start; i < end; i++)
            {
                if (_owner[i] < 0)
                {
                    _owner[i] = scope;
                }
            }
        }

        private ImmutableArray<CustomGeometryPreserved> BuildPreserved()
        {
            if (_content is null || _content.Count <= _before)
            {
                return [];
            }

            var lists = new ImmutableArray<PreservedPayload>.Builder?[_scopes.Count];
            for (int i = 0; i < _content.Count - _before; i++)
            {
                // What a guide, a handle, a site or a command holds is found by the path of that element.
                if (_content[_before + i].Element is not null)
                {
                    continue;
                }

                int scope = i < _owner.Count && _owner[i] >= 0 ? _owner[i] : 0;
                (lists[scope] ??= ImmutableArray.CreateBuilder<PreservedPayload>()).Add(_content[_before + i]);
            }

            ImmutableArray<CustomGeometryPreserved>.Builder result = ImmutableArray.CreateBuilder<CustomGeometryPreserved>();
            for (int scope = 0; scope < lists.Length; scope++)
            {
                if (lists[scope] is { } payloads)
                {
                    result.Add(new CustomGeometryPreserved(_scopes[scope].Kind, _scopes[scope].Index, payloads.ToImmutable()));
                }
            }

            return result.ToImmutable();
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            Container container = _stack.Peek();
            _childIndex = child.ChildIndex;
            _childName = child.LocalName;
            Outcome outcome = string.Equals(child.Namespace, A, StringComparison.Ordinal) ? Dispatch(container.Kind, child.LocalName) : Outcome.Unknown;
            if (outcome == Outcome.Unknown)
            {
                _recorder?.OnUnhandledChild(in child, reader);
            }

            container.Tracker.Add(outcome == Outcome.Known);
        }

        private Outcome Dispatch(CustomGeometryElement kind, string name)
        {
            switch (kind)
            {
                case CustomGeometryElement.Geometry:
                    return DispatchGeometryChild(name);
                case CustomGeometryElement.AdjustList:
                    return name == "gd" ? ReadGuide(adjust: true) : Outcome.Unknown;
                case CustomGeometryElement.GuideList:
                    return name == "gd" ? ReadGuide(adjust: false) : Outcome.Unknown;
                case CustomGeometryElement.HandleList:
                    return name switch
                    {
                        "ahXY" => ReadXYHandle(),
                        "ahPolar" => ReadPolarHandle(),
                        _ => Outcome.Unknown,
                    };
                case CustomGeometryElement.SiteList:
                    return name == "cxn" ? ReadSite() : Outcome.Unknown;
                case CustomGeometryElement.PathList:
                    return name == "path" ? ReadPath() : Outcome.Unknown;
                case CustomGeometryElement.Path:
                    return ReadCommand(name);
                default:
                    return Outcome.Unknown;
            }
        }

        private Outcome DispatchGeometryChild(string name)
        {
            switch (name)
            {
                case "avLst" when (_children & CustomGeometryChildren.AdjustList) == 0:
                    return ReadList(CustomGeometryChildren.AdjustList, CustomGeometryElement.AdjustList);
                case "gdLst" when (_children & CustomGeometryChildren.GuideList) == 0:
                    return ReadList(CustomGeometryChildren.GuideList, CustomGeometryElement.GuideList);
                case "ahLst" when (_children & CustomGeometryChildren.HandleList) == 0:
                    return ReadList(CustomGeometryChildren.HandleList, CustomGeometryElement.HandleList);
                case "cxnLst" when (_children & CustomGeometryChildren.SiteList) == 0:
                    return ReadList(CustomGeometryChildren.SiteList, CustomGeometryElement.SiteList);
                case "pathLst" when (_children & CustomGeometryChildren.PathList) == 0:
                    return ReadList(CustomGeometryChildren.PathList, CustomGeometryElement.PathList);
                case "rect" when (_children & CustomGeometryChildren.TextRect) == 0:
                    return ReadTextRect();
                default:
                    return Outcome.Unknown;
            }
        }

        private Outcome ReadList(CustomGeometryChildren flag, CustomGeometryElement element)
        {
            _children |= flag;
            ReadContainer(element, 0);
            return Outcome.Known;
        }

        // ---- guides ----

        private Outcome ReadGuide(bool adjust)
        {
            string? name = _reader.GetAttribute("name");
            string? formulaText = _reader.GetAttribute("fmla");
            if (_guideCount >= _guideLimit)
            {
                _limitExceeded = true;
                ReportLimit(ref _guideLimitReported, _guideLimit, "adjust values and guides", "MaxGeometryGuides");
                return Outcome.Unknown;
            }

            if (string.IsNullOrEmpty(name))
            {
                ReportElement(name ?? string.Empty, "name", formulaText is null ? "the guide has no name" : "the guide has an empty name");
                return Outcome.Unknown;
            }

            if (formulaText is null)
            {
                ReportElement(name, "fmla", "the guide has no formula");
                return Outcome.Unknown;
            }

            if (!GuideFormula.TryParseCore(formulaText, out GuideFormula? formula, out GuideFormula.ParseError error))
            {
                ReportElement(name, string.Create(CultureInfo.InvariantCulture, $"token {error.Token}, position {error.Position}"), error.Reason);
                return Outcome.Unknown;
            }

            (adjust ? _adjusts : _guides).Add(new GeometryGuide(name, formula));
            _guideCount++;
            if (_recorder is not null)
            {
                string list = adjust ? GeometryElementContent.Custom + "/avLst/gd" : GeometryElementContent.Custom + "/gdLst/gd";
                ValueElementContent.ReadLeaf(_recorder, _reader, ValueElementContent.Key(list, name, _seen), s_guideAttributes);
            }

            return Outcome.Known;
        }

        // ---- handles, sites, text rectangle ----

        private Outcome ReadXYHandle()
        {
            if (_handles.Count >= _handleLimit)
            {
                return ExceedHandleLimit();
            }

            string? guideX = ReadName("gdRefX");
            GeometryValue? minX = ReadOptionalValue("minX", angle: false);
            GeometryValue? maxX = ReadOptionalValue("maxX", angle: false);
            string? guideY = ReadName("gdRefY");
            GeometryValue? minY = ReadOptionalValue("minY", angle: false);
            GeometryValue? maxY = ReadOptionalValue("maxY", angle: false);
            if (!TryReadOnePoint(ElementPath(HandleList, "ahXY", _handles.Count), s_xyAttributes, out GeometryPoint position))
            {
                return Outcome.Dropped;
            }

            _handles.Add(new XYHandle(position, guideX, minX, maxX, guideY, minY, maxY));
            return Outcome.Known;
        }

        private Outcome ReadPolarHandle()
        {
            if (_handles.Count >= _handleLimit)
            {
                return ExceedHandleLimit();
            }

            string? guideRadius = ReadName("gdRefR");
            GeometryValue? minRadius = ReadOptionalValue("minR", angle: false);
            GeometryValue? maxRadius = ReadOptionalValue("maxR", angle: false);
            string? guideAngle = ReadName("gdRefAng");
            GeometryValue? minAngle = ReadOptionalValue("minAng", angle: true);
            GeometryValue? maxAngle = ReadOptionalValue("maxAng", angle: true);
            if (!TryReadOnePoint(ElementPath(HandleList, "ahPolar", _handles.Count), s_polarAttributes, out GeometryPoint position))
            {
                return Outcome.Dropped;
            }

            _handles.Add(new PolarHandle(position, guideRadius, minRadius, maxRadius, guideAngle, minAngle, maxAngle));
            return Outcome.Known;
        }

        private Outcome ReadSite()
        {
            if (_sites.Count >= _siteLimit)
            {
                _limitExceeded = true;
                ReportLimit(ref _siteLimitReported, _siteLimit, "connection sites", "MaxGeometryConnectionSites");
                return Outcome.Unknown;
            }

            if (!TryReadRequiredValue("ang", angle: true, out GeometryValue angle))
            {
                return Outcome.Unknown;
            }

            if (!TryReadOnePoint(ElementPath(SiteList, "cxn", _sites.Count), s_siteAttributes, out GeometryPoint position))
            {
                return Outcome.Dropped;
            }

            _sites.Add(new ConnectionSite(angle, position));
            return Outcome.Known;
        }

        // The element is kept as it is: nothing of it was read yet.
        private Outcome ExceedHandleLimit()
        {
            _limitExceeded = true;
            ReportLimit(ref _handleLimitReported, _handleLimit, "adjust handles", "MaxGeometryHandles");
            return Outcome.Unknown;
        }

        private Outcome ReadTextRect()
        {
            bool ok = TryReadRequiredValue("l", angle: false, out GeometryValue left)
                & TryReadRequiredValue("t", angle: false, out GeometryValue top)
                & TryReadRequiredValue("r", angle: false, out GeometryValue right)
                & TryReadRequiredValue("b", angle: false, out GeometryValue bottom);
            if (!ok)
            {
                return Outcome.Unknown;
            }

            _children |= CustomGeometryChildren.TextRect;
            _textRect = new GeometryTextRect(left, top, right, bottom);
            ReadContainer(CustomGeometryElement.TextRect, 0);
            return Outcome.Known;
        }

        // ---- paths ----

        private Outcome ReadPath()
        {
            if (_paths.Count >= _pathLimit)
            {
                _limitExceeded = true;
                ReportLimit(ref _pathLimitReported, _pathLimit, "paths", "MaxGeometryPaths");
                return Outcome.Unknown;
            }

            int index = _paths.Count;
            _pathIndex = index;
            DeclaredPathAttributes declared = DeclaredPathAttributes.None;
            long width = 0;
            long height = 0;
            PathFillMode fill = PathFillMode.Normal;
            bool stroke = true;
            bool extrusionOk = true;

            if (_values.TryReadCoordinate("w", CoordinateType.PositiveCoordinate, out Length w))
            {
                width = w.Emu;
                declared |= DeclaredPathAttributes.Width;
            }

            if (_values.TryReadCoordinate("h", CoordinateType.PositiveCoordinate, out Length h))
            {
                height = h.Emu;
                declared |= DeclaredPathAttributes.Height;
            }

            _keepFill = false;
            if (_reader.GetAttribute("fill") is { } fillText)
            {
                if (TryParseFill(fillText, out PathFillMode mode))
                {
                    fill = mode;
                    declared |= DeclaredPathAttributes.Fill;
                }
                else
                {
                    FillReader.ReportUnknownToken(_context, _reader, "fill");
                    _keepFill = true;
                }
            }

            if (_values.TryReadBoolean("stroke", out bool strokeValue))
            {
                stroke = strokeValue;
                declared |= DeclaredPathAttributes.Stroke;
            }

            if (_values.TryReadBoolean("extrusionOk", out bool extrusionValue))
            {
                extrusionOk = extrusionValue;
                declared |= DeclaredPathAttributes.ExtrusionOk;
            }

            _commands.Clear();
            ReadContainer(CustomGeometryElement.Path, index);
            _paths.Add(new GeometryPath(width, height, fill, stroke, extrusionOk, _commands));
            _pathAttributes.Add(declared);
            return Outcome.Known;
        }

        private Outcome ReadCommand(string name)
        {
            if (name is not ("moveTo" or "lnTo" or "arcTo" or "quadBezTo" or "cubicBezTo" or "close"))
            {
                return Outcome.Unknown;
            }

            if (_commandCount >= _commandLimit)
            {
                _limitExceeded = true;
                ReportLimit(ref _commandLimitReported, _commandLimit, "path commands", "MaxGeometryPathCommands");
                return Outcome.Unknown;
            }

            PathCommand? command;
            string? path = _recorder is null ? null : ElementPath(GeometryElementContent.At(PathList, "path", _pathIndex), name, _commands.Count);
            switch (name)
            {
                case "close":
                    ReadLeaf(path);
                    command = new CloseCommand();
                    break;
                case "arcTo":
                    bool ok = TryReadRequiredValue("wR", angle: false, out GeometryValue wr)
                        & TryReadRequiredValue("hR", angle: false, out GeometryValue hr)
                        & TryReadRequiredValue("stAng", angle: true, out GeometryValue start)
                        & TryReadRequiredValue("swAng", angle: true, out GeometryValue swing);
                    if (!ok)
                    {
                        return Outcome.Unknown;
                    }

                    ReadLeaf(path, s_arcAttributes);
                    command = new ArcToCommand(wr, hr, start, swing);
                    break;
                default:
                    int need = name switch
                    {
                        "quadBezTo" => 2,
                        "cubicBezTo" => 3,
                        _ => 1,
                    };

                    if (!TryReadPoints(path, [], "pt", need))
                    {
                        return Outcome.Dropped;
                    }

                    command = name switch
                    {
                        "moveTo" => new MoveToCommand(_points[0]),
                        "lnTo" => new LineToCommand(_points[0]),
                        "quadBezTo" => new QuadraticBezierToCommand(_points[0], _points[1]),
                        _ => new CubicBezierToCommand(_points[0], _points[1], _points[2]),
                    };
                    break;
            }

            _commands.Add(command);
            _commandCount++;
            return Outcome.Known;
        }

        // ---- points ----

        private string? ElementPath(string list, string element, int index)
        {
            return _recorder is null ? null : GeometryElementContent.At(list, element, index);
        }

        private void ReadLeaf(string? path, params string[] known)
        {
            if (path is not null)
            {
                ValueElementContent.ReadLeaf(_recorder, _reader, path, known);
            }
        }

        private bool TryReadOnePoint(string? path, string[] known, out GeometryPoint point)
        {
            if (TryReadPoints(path, known, "pos", 1))
            {
                point = _points[0];
                return true;
            }

            point = default;
            return false;
        }

        // Reads the children of the current element that are named elementName as points; true when there are exactly `need` and each is valid.
        // The other attributes of the element, its other children and what the points hold are kept at its path.
        private bool TryReadPoints(string? path, string[] known, string elementName, int need)
        {
            int before = _content?.Count ?? 0;
            if (path is not null)
            {
                ValueElementContent.ReadAttributes(_recorder, path, known);
                _ = _reader.MoveToElement();
            }

            _pointOwner = path;
            bool ok = ReadPoints(elementName, need);
            if (!ok && _content is not null)
            {
                // The element is not in the model, and the next one takes its path.
                for (int i = _content.Count - 1; i >= before; i--)
                {
                    if (_content[i].Element is not null)
                    {
                        _content.RemoveAt(i);
                    }
                }
            }

            return ok;
        }

        private bool ReadPoints(string elementName, int need)
        {
            _points.Clear();
            _pointName = elementName;
            _pointElements = 0;
            _pointsValid = true;
            _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnPointChild);
            if (_pointElements != need)
            {
                string reason = string.Create(
                    CultureInfo.InvariantCulture,
                    $"the element has {_pointElements} a:{elementName} children; it needs exactly {need}, so it is not modeled");
                ReportElement(Subject(), "a:" + elementName, reason);
                return false;
            }

            return _pointsValid;
        }

        private void OnPointChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (!string.Equals(child.Namespace, A, StringComparison.Ordinal) || !string.Equals(child.LocalName, _pointName, StringComparison.Ordinal))
            {
                if (_pointOwner is not null)
                {
                    ValueElementContent.ReadChild(_recorder, _pointOwner, _pointElements);
                }

                return;
            }

            _pointElements++;
            bool ok = TryReadRequiredValue("x", angle: false, out GeometryValue x) & TryReadRequiredValue("y", angle: false, out GeometryValue y);
            if (!ok)
            {
                _pointsValid = false;
                return;
            }

            if (_points.Count < 3)
            {
                _points.Add(new GeometryPoint(x, y));
            }

            if (_pointOwner is not null)
            {
                ReadLeaf(GeometryElementContent.At(_pointOwner, _pointName, _pointElements - 1), s_pointAttributes);
            }
        }

        // ---- values ----

        // A required ST_AdjCoordinate or ST_AdjAngle attribute; false and reported when it is missing.
        private bool TryReadRequiredValue(string attribute, bool angle, out GeometryValue value)
        {
            string? text = _reader.GetAttribute(attribute);
            if (text is null)
            {
                value = default;
                ReportElement(Subject(), attribute, "the required attribute is missing, so the element is not modeled");
                return false;
            }

            value = ParseValue(text, attribute, angle);
            return true;
        }

        private GeometryValue? ReadOptionalValue(string attribute, bool angle)
        {
            string? text = _reader.GetAttribute(attribute);
            return text is null ? null : ParseValue(text, attribute, angle);
        }

        // An ST_GeomGuideName attribute: the name of an adjust value, or null when it is absent or unusable.
        private string? ReadName(string attribute)
        {
            string? text = _reader.GetAttribute(attribute);
            if (text is null)
            {
                return null;
            }

            string name = text.Trim(' ', '\t', '\r', '\n');
            if (name.Length == 0)
            {
                ReportElement(Subject(), attribute, "the guide name is empty; no adjust value is bound");
                return null;
            }

            foreach (char c in name)
            {
                if (c is < '!' or > '~')
                {
                    ReportElement(Subject(), attribute, "the guide name has a character other than printable ASCII; no adjust value is bound");
                    return null;
                }
            }

            return name;
        }

        // An integer is a literal and anything else a guide name (ST_AdjCoordinate, ST_AdjAngle). A value the model cannot hold is limited or 0, and reported.
        private GeometryValue ParseValue(string text, string attribute, bool angle)
        {
            ReadOnlySpan<char> token = text.AsSpan().Trim(" \t\r\n");
            if (token.IsEmpty)
            {
                ReportElement(Subject(), attribute, "the value is empty; 0 is used");
                return default;
            }

            if (GeometryValue.TryParseOperand(token, out GeometryValue value, out string? reason))
            {
                if (angle && value.IsLiteral && value.Literal is < int.MinValue or > int.MaxValue)
                {
                    ReportElement(Subject(), attribute, "the angle literal is beyond 32 bits (ST_Angle); it is limited to the bound");
                    return GeometryValue.Of(value.Literal < 0 ? int.MinValue : int.MaxValue);
                }

                return value;
            }

            if (IsIntegerText(token))
            {
                ReportElement(Subject(), attribute, "the literal is beyond 2^40, which the model can hold; it is limited to the bound");
                long bound = angle ? int.MaxValue : GeometryValue.MaxLiteralMagnitude;
                return GeometryValue.Of(token[0] == '-' ? -bound : bound);
            }

            ReportElement(Subject(), attribute, reason + "; 0 is used");
            return default;
        }

        // ---- diagnostics ----

        private string Subject()
        {
            return _stack.Peek().Kind switch
            {
                CustomGeometryElement.Path => string.Create(CultureInfo.InvariantCulture, $"path {_pathIndex}, command {_childIndex} ({_childName})"),
                CustomGeometryElement.HandleList => string.Create(CultureInfo.InvariantCulture, $"handle {_childIndex} ({_childName})"),
                CustomGeometryElement.SiteList => string.Create(CultureInfo.InvariantCulture, $"connection site {_childIndex}"),
                CustomGeometryElement.PathList => string.Create(CultureInfo.InvariantCulture, $"path {_pathIndex}"),
                CustomGeometryElement.Geometry when _childName == "rect" => "text rectangle",
                _ => "custom geometry",
            };
        }

        // PS0907 at the place of the reader: the subject (a guide or an element) is the argument "guide".
        private void ReportElement(string subject, string reference, string reason)
        {
            DiagnosticLocation location = _reader.CurrentLocation();
            ReportAt(location, subject, reference, reason, string.Concat(subject, "/", reference));
        }

        private void ReportAt(DiagnosticLocation location, string subject, string reference, string reason, string key)
        {
            string referenceText = MessageText.Sanitize(reference);
            _context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.InvalidGeometry,
                location,
                [
                    new KeyValuePair<string, string>("guide", MessageText.Sanitize(subject)),
                    new KeyValuePair<string, string>("reference", referenceText),
                    new KeyValuePair<string, string>("reason", MessageText.Sanitize(reason)),
                ],
                Key(key, location));
        }

        private void ReportLimit(ref bool reported, long limit, string what, string limitName)
        {
            if (reported)
            {
                return;
            }

            reported = true;
            string reason = string.Create(
                CultureInfo.InvariantCulture,
                $"the geometry declares more than the limit of {limit} {what}; the rest are preserved and the geometry is evaluated as empty");
            ReportAt(_reader.CurrentLocation(), "(whole geometry)", limitName, reason, "limit:" + limitName);
        }

        // ---- references (FR-SHP-120) ----

        // The guides and every value of the geometry are checked against the names that the geometry defines, as the evaluation will check them.
        private void Analyze()
        {
            var program = GuideProgram.Compile(_adjusts, _guides);
            foreach (GuideIssue issue in program.Issues)
            {
                string guide = program.GetName(issue.Formula);
                (string reason, string kind) = issue.Kind switch
                {
                    GuideIssueKind.SelfReference => ("the guide refers to itself; it evaluates to 0", "self"),
                    GuideIssueKind.ForwardReference => ("the guide refers to a guide defined after it, which is also how a cycle shows; it evaluates to 0", "forward"),
                    GuideIssueKind.NotBuiltIn => ("an adjust value may refer to built-in guides only; it evaluates to 0", "notBuiltIn"),
                    _ => ("the guide refers to a name that is neither built in nor defined; it evaluates to 0", "unknown"),
                };

                ReportAt(
                    _location,
                    guide,
                    issue.Reference,
                    reason,
                    string.Create(CultureInfo.InvariantCulture, $"{kind}:{issue.Formula}:{issue.Reference}"));
            }

            for (int i = 0; i < _handles.Count; i++)
            {
                CheckHandle(program, _handles[i], i);
            }

            for (int i = 0; i < _sites.Count; i++)
            {
                string subject = string.Create(CultureInfo.InvariantCulture, $"connection site {i}");
                CheckValue(program, _sites[i].Angle, subject);
                CheckPoint(program, _sites[i].Position, subject);
            }

            if (_textRect is { } rect)
            {
                CheckValue(program, rect.Left, "text rectangle");
                CheckValue(program, rect.Top, "text rectangle");
                CheckValue(program, rect.Right, "text rectangle");
                CheckValue(program, rect.Bottom, "text rectangle");
            }

            for (int p = 0; p < _paths.Count; p++)
            {
                IReadOnlyList<PathCommand> commands = _paths[p].Commands;
                for (int c = 0; c < commands.Count; c++)
                {
                    CheckCommand(program, commands[c], p, c);
                }
            }
        }

        private void CheckHandle(GuideProgram program, AdjustHandle handle, int index)
        {
            string subject = string.Create(CultureInfo.InvariantCulture, $"handle {index}");
            CheckPoint(program, handle.Position, subject);
            switch (handle)
            {
                case XYHandle xy:
                    CheckOptional(program, xy.MinX, subject);
                    CheckOptional(program, xy.MaxX, subject);
                    CheckOptional(program, xy.MinY, subject);
                    CheckOptional(program, xy.MaxY, subject);
                    break;
                case PolarHandle polar:
                    CheckOptional(program, polar.MinRadius, subject);
                    CheckOptional(program, polar.MaxRadius, subject);
                    CheckOptional(program, polar.MinAngle, subject);
                    CheckOptional(program, polar.MaxAngle, subject);
                    break;
            }
        }

        private void CheckCommand(GuideProgram program, PathCommand command, int path, int index)
        {
            // The text of the place is built only when a name is unknown.
            switch (command)
            {
                case MoveToCommand move:
                    CheckPoint(program, move.Point, path, index);
                    break;
                case LineToCommand line:
                    CheckPoint(program, line.Point, path, index);
                    break;
                case ArcToCommand arc:
                    CheckValue(program, arc.WidthRadius, path, index);
                    CheckValue(program, arc.HeightRadius, path, index);
                    CheckValue(program, arc.StartAngle, path, index);
                    CheckValue(program, arc.SwingAngle, path, index);
                    break;
                case QuadraticBezierToCommand quad:
                    CheckPoint(program, quad.Control, path, index);
                    CheckPoint(program, quad.End, path, index);
                    break;
                case CubicBezierToCommand cubic:
                    CheckPoint(program, cubic.Control1, path, index);
                    CheckPoint(program, cubic.Control2, path, index);
                    CheckPoint(program, cubic.End, path, index);
                    break;
            }
        }

        private void CheckPoint(GuideProgram program, GeometryPoint point, int path, int index)
        {
            CheckValue(program, point.X, path, index);
            CheckValue(program, point.Y, path, index);
        }

        private void CheckValue(GuideProgram program, GeometryValue value, int path, int index)
        {
            if (value.GuideName is { } name && !program.TryGetSlot(name, out _) && _reportedNames.Add(name))
            {
                ReportUnknown(name, string.Create(CultureInfo.InvariantCulture, $"path {path}, command {index}"));
            }
        }

        private void CheckPoint(GuideProgram program, GeometryPoint point, string subject)
        {
            CheckValue(program, point.X, subject);
            CheckValue(program, point.Y, subject);
        }

        private void CheckOptional(GuideProgram program, GeometryValue? value, string subject)
        {
            if (value is { } present)
            {
                CheckValue(program, present, subject);
            }
        }

        private void CheckValue(GuideProgram program, GeometryValue value, string subject)
        {
            if (value.GuideName is { } name && !program.TryGetSlot(name, out _) && _reportedNames.Add(name))
            {
                ReportUnknown(name, subject);
            }
        }

        // One report per name and geometry: a path of thousands of points that uses a misspelled name reports it once.
        private void ReportUnknown(string name, string subject)
        {
            ReportAt(_location, subject, name, "the name is neither a built-in guide nor defined in the geometry; it evaluates to 0", "unknown:" + name);
        }
    }
}
