// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Protection;

namespace PowerSharp.Formats.Odf.Settings;

/// <summary>Reads <c>office:settings</c> into the view and print settings and the read-only recommendation (FR-ODP-326).</summary>
/// <remarks>
/// <para>
/// ODF defines the tree and no item names; these are the ones that LibreOffice 26.8 writes. From the first view: the guides (<c>SnapLinesDrawing</c>), the grid
/// (<c>GridCoarseWidth</c>, <c>GridCoarseHeight</c>), <c>IsSnapToGrid</c>, <c>IsSnapToObjectFrame</c> and a zoom in percent (<c>ZoomType</c> 0). From
/// the configuration: <c>LoadReadonly</c>, what is printed (<c>IsPrintDrawing</c>, <c>IsPrintNotes</c>, <c>IsPrintHandout</c>, <c>IsPrintOutline</c>),
/// <c>PrintQuality</c>, <c>IsPrintHiddenPages</c>, <c>IsPrintFitPage</c> and <c>SlidesPerHandout</c>.
/// </para>
/// <para>
/// Every item that the model does not hold stays in the tree, which is kept with <see cref="Presentation.Settings"/>, one payload for each set, and
/// <see cref="Preserved"/> gives it to the writer: among others the visible area, the visible grid, the selected page and snap points.
/// </para>
/// </remarks>
internal sealed class OdfSettingsReader
{
    private const string PartName = "settings.xml";
    private const string ViewSettingsName = "view-settings";
    private const string ConfigurationSettingsName = "configuration-settings";
    private const int MaxDepth = OdfSettingsWriter.MaxConfigDepth;

    // An editor shows a handful of guides; a longer list is damage.
    private const int MaxGuides = 1_000;

    private readonly OdfPartContext _part;
    private readonly Presentation _presentation;

    /// <summary>Initializes the reader.</summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="part">The context of the part, or <see langword="null"/> to create one for <c>settings.xml</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfSettingsReader(OdfReadContext document, OdfPartContext? part = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _part = part ?? new OdfPartContext(document, OdfStyleSource.Styles, PartName);
        _presentation = document.Presentation;
    }

    /// <summary>Reads the element.</summary>
    /// <param name="reader">The reader, on the start tag of <c>office:settings</c>. It ends on the node after the element.</param>
    /// <param name="slidesPerHandout">The number of slides that the handout master shows, for a document that prints handouts and does not say how many; 0 when it is unknown.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">What is preserved is larger than <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public void Read(XmlReader reader, int slidesPerHandout = 0)
    {
        ArgumentNullException.ThrowIfNull(reader);
        DiagnosticLocation? location = _part.Locate(reader);
        long bytes = 0;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (ReadNode(child, 0) is not { Kind: OdfConfigKind.Set, Name: { } name } set)
            {
                return;
            }

            set = LocalName(name) switch
            {
                ViewSettingsName => ApplyView(set, location),
                ConfigurationSettingsName => ApplyConfiguration(set, slidesPerHandout, location),
                _ => set,
            };
            if (set.Children is not { Count: > 0 })
            {
                return;
            }

            PreservedPayload payload = ToPayload(set);
            bytes += payload.ByteSize;
            long limit = _part.Scope.Limits.MaxPreservedBytesPerPart;
            if (bytes > limit)
            {
                _part.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxPreservedBytesPerPart, limit, bytes, location);
            }

            _presentation.Settings.Preserved.Add(payload);
            ReportPreserved(location);
        });
    }

    /// <summary>Gets the items that were read from <c>settings.xml</c> and have no equivalent in the model, for <see cref="OdfSettingsWriter.WriteSettings"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="scope">The scope of the operation.</param>
    /// <returns>The sets, in document order.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IReadOnlyList<OdfConfigNode> Preserved(Presentation presentation, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(scope);
        var sets = new List<OdfConfigNode>();
        if (!presentation.Settings.HasPreserved)
        {
            return sets;
        }

        foreach (PreservedPayload payload in presentation.Settings.Preserved)
        {
            if (payload.Format == PreservedFormat.Odf && payload.Kind == PreservedKind.Element
                && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Config && !string.IsNullOrEmpty(payload.Text))
            {
                using XmlReader reader = OdfPayloadXml.Open(payload, scope);
                if (reader.NodeType == XmlNodeType.Element && ReadTree(reader, 0) is { } set)
                {
                    sets.Add(set);
                }
            }
        }

        return sets;
    }

    // Producers name the sets with the prefix ooo:, whatever it is bound to.
    private static string LocalName(string name)
    {
        return name[(name.IndexOf(':', StringComparison.Ordinal) + 1)..];
    }

    private OdfConfigNode? ReadNode(XmlReader reader, int depth)
    {
        _part.Scope.Cancellation.ThrowIfCancellationRequested();
        return ReadTree(reader, depth);
    }

    // A node with everything below it, or null for an element that is no configuration node or is deeper than any producer nests them. The reader ends on the node after it.
    private static OdfConfigNode? ReadTree(XmlReader reader, int depth)
    {
        OdfConfigKind? kind = OdfNamespaces.Identify(reader.NamespaceURI) != OdfNamespace.Config || depth > MaxDepth
            ? null
            : reader.LocalName switch
            {
                "config-item" => OdfConfigKind.Item,
                "config-item-set" => OdfConfigKind.Set,
                "config-item-map-indexed" => OdfConfigKind.MapIndexed,
                "config-item-map-named" => OdfConfigKind.MapNamed,
                "config-item-map-entry" => OdfConfigKind.MapEntry,
                _ => null,
            };
        string? name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Config, "name");
        if (kind is not { } node || (node != OdfConfigKind.MapEntry && string.IsNullOrEmpty(name)))
        {
            reader.Skip();
            return null;
        }

        if (node == OdfConfigKind.Item)
        {
            string? type = OdfNamespaces.GetAttribute(reader, OdfNamespace.Config, "type");
            return OdfConfigNode.Item(name!, string.IsNullOrEmpty(type) ? "string" : type, ReadValue(reader));
        }

        var children = new List<OdfConfigNode>();
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (ReadTree(child, depth + 1) is { } read)
            {
                children.Add(read);
            }
        });
        return new OdfConfigNode(node, name, Children: children);
    }

    private static string ReadValue(XmlReader reader)
    {
        var text = new StringBuilder();
        bool empty = reader.IsEmptyElement;
        int depth = reader.Depth;
        _ = reader.Read();
        while (!empty && !reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
            {
                _ = text.Append(reader.Value);
            }

            _ = reader.Read();
        }

        if (!empty && !reader.EOF)
        {
            _ = reader.Read();
        }

        return text.ToString();
    }

    private static PreservedPayload ToPayload(OdfConfigNode set)
    {
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment, NewLineHandling = NewLineHandling.Entitize }))
        {
            OdfSettingsWriter.WriteNode(writer, set, 0);
        }

        return PreservedPayload.CreateXml(
            PreservedFormat.Odf, PreservedKind.Element, PreservedAnchor.PartLevel, OdfNamespaces.UriOf(OdfNamespace.Config), "config-item-set", text.ToString(), OdfNamespaces.PrefixOf(OdfNamespace.Config));
    }

    private void ReportPreserved(DiagnosticLocation? location)
    {
        _part.Scope.Diagnostics.Report(DiagnosticDescriptors.SettingsPreservedWithoutModelEquivalent, location, deduplicationKey: "odf.settings");
    }

    // The view settings: the first view of the map, whose items replace the entry without those that the model holds.
    private OdfConfigNode ApplyView(OdfConfigNode set, DiagnosticLocation? location)
    {
        var children = new List<OdfConfigNode>(set.Children!);
        int views = children.FindIndex(static node => node is { Kind: OdfConfigKind.MapIndexed, Name: "Views" });
        if (views < 0 || children[views].Children is not { Count: > 0 } entries || entries[0].Children is not { } first)
        {
            return set;
        }

        var items = new ItemSet(first, _part, location);
        ApplyGuides(items, location);
        if (items.TryPeek("GridCoarseWidth", out string width) && items.TryPeek("GridCoarseHeight", out string height)
            && TryHundredths(width, out Length gridWidth) && TryHundredths(height, out Length gridHeight) && gridWidth > Length.Zero && gridHeight > Length.Zero)
        {
            _presentation.ViewProperties.GridSpacing = new Size2D(gridWidth, gridHeight);
            items.Remove("GridCoarseWidth");
            items.Remove("GridCoarseHeight");
        }

        if (items.TakeFlag("IsSnapToGrid") is { } grid)
        {
            SlideView().SnapToGrid = grid;
        }

        if (items.TakeFlag("IsSnapToObjectFrame") is { } frames)
        {
            SlideView().SnapToObjects = frames;
        }

        if (items.TryPeek("ZoomType", out string zoomType) && zoomType.Trim() == "0"
            && items.TryPeek("ZoomFactor", out string zoom) && OdfNumber.TryParseInt64(zoom, out long percent) && percent is > 0 and <= 10_000)
        {
            SlideView().ScaleX = new Rational(percent, 100);
            SlideView().ScaleY = new Rational(percent, 100);
            items.Remove("ZoomType");
            items.Remove("ZoomFactor");
        }

        // The name of the view alone says nothing.
        var kept = new List<OdfConfigNode>();
        if (items.Left.Exists(static node => node.Name != "ViewId"))
        {
            kept.Add(entries[0] with { Children = items.Left });
        }

        for (int i = 1; i < entries.Count; i++)
        {
            kept.Add(entries[i]);
        }

        if (kept.Count == 0)
        {
            children.RemoveAt(views);
        }
        else
        {
            children[views] = children[views] with { Children = kept };
        }

        return set with { Children = children };
    }

    private CommonSlideViewProperties SlideView()
    {
        return _presentation.ViewProperties.Slide ??= new CommonSlideViewProperties();
    }

    // SnapLinesDrawing: V<x>, H<y> and P<x>,<y>, one after the other, in hundredths of a millimeter. The model has no snap points, so they stay.
    private void ApplyGuides(ItemSet items, DiagnosticLocation? location)
    {
        if (!items.TryPeek("SnapLinesDrawing", out string lines) || lines.Length == 0)
        {
            return;
        }

        var points = new StringBuilder();
        int count = 0;
        int position = 0;
        while (position < lines.Length)
        {
            char kind = lines[position];
            int end = position + 1;
            while (end < lines.Length && lines[end] is not ('V' or 'H' or 'P'))
            {
                end++;
            }

            ReadOnlySpan<char> value = lines.AsSpan(position + 1, end - position - 1);
            if (kind == 'P')
            {
                _ = points.Append(lines, position, end - position);
            }
            else if (kind is 'V' or 'H' && count < MaxGuides && TryHundredths(value, out Length at))
            {
                _ = SlideView().Guides.AddLoaded(kind == 'V' ? DrawingGuideOrientation.Vertical : DrawingGuideOrientation.Horizontal, at, null, null, null, false);
                count++;
            }
            else
            {
                OdfValueSupport.ReportInvalid(_part.Scope, "SnapLinesDrawing", location);
                if (count >= MaxGuides)
                {
                    break;
                }
            }

            position = end;
        }

        items.Remove("SnapLinesDrawing");
        if (points.Length > 0)
        {
            items.Left.Add(OdfConfigNode.Item("SnapLinesDrawing", "string", points.ToString()));
        }
    }

    private static bool TryHundredths(ReadOnlySpan<char> text, out Length value)
    {
        value = default;
        if (!OdfNumber.TryParseInt64(text, out long hundredths) || hundredths is < int.MinValue or > int.MaxValue)
        {
            return false;
        }

        value = Length.FromHundredthsOfMillimeter(hundredths);
        return value.IsCoordinate;
    }

    private OdfConfigNode ApplyConfiguration(OdfConfigNode set, int slidesPerHandout, DiagnosticLocation? location)
    {
        var items = new ItemSet(set.Children!, _part, location);
        if (items.TakeFlag("LoadReadonly") == true)
        {
            _ = DocSecurityMapper.SetReadOnlyRecommended(_presentation.Properties, true);
        }

        PrintSettings print = _presentation.Print;
        ApplyWhat(items, print, slidesPerHandout);
        if (items.TryPeek("PrintQuality", out string quality))
        {
            PrintColorMode? mode = quality.Trim() switch
            {
                "0" => PrintColorMode.Color,
                "1" => PrintColorMode.Grayscale,
                "2" => PrintColorMode.BlackAndWhite,
                _ => null,
            };
            if (mode is not null)
            {
                print.ColorMode = mode;
                items.Remove("PrintQuality");
            }
        }

        print.PrintHiddenSlides = items.TakeFlag("IsPrintHiddenPages") ?? print.PrintHiddenSlides;
        print.ScaleToFitPaper = items.TakeFlag("IsPrintFitPage") ?? print.ScaleToFitPaper;
        return set with { Children = items.Left };
    }

    // The model prints one thing and ODF can print several: then the first one counts and the flags stay.
    private static void ApplyWhat(ItemSet items, PrintSettings print, int slidesPerHandout)
    {
        bool drawing = items.PeekFlag("IsPrintDrawing") == true;
        bool notes = items.PeekFlag("IsPrintNotes") == true;
        bool handout = items.PeekFlag("IsPrintHandout") == true;
        bool outline = items.PeekFlag("IsPrintOutline") == true;
        if (handout && items.TryPeek("SlidesPerHandout", out string text) && OdfNumber.TryParseInt64(text, out long slides) && slides is > 0 and <= int.MaxValue)
        {
            slidesPerHandout = (int)slides;
        }

        print.What = drawing ? PrintWhat.Slides : handout ? HandoutOf(slidesPerHandout) : notes ? PrintWhat.Notes : outline ? PrintWhat.Outline : print.What;
        int count = (drawing ? 1 : 0) + (notes ? 1 : 0) + (handout ? 1 : 0) + (outline ? 1 : 0);
        if (count == 1)
        {
            items.Remove("IsPrintDrawing");
            items.Remove("IsPrintNotes");
            items.Remove("IsPrintHandout");
            items.Remove("IsPrintOutline");
            if (handout)
            {
                items.Remove("SlidesPerHandout");
            }
        }
    }

    // The handout of the model with room for that many slides.
    private static PrintWhat HandoutOf(int slides)
    {
        return slides switch
        {
            1 => PrintWhat.Handouts1,
            2 => PrintWhat.Handouts2,
            3 => PrintWhat.Handouts3,
            4 => PrintWhat.Handouts4,
            <= 0 or 5 or 6 => PrintWhat.Handouts6,
            _ => PrintWhat.Handouts9,
        };
    }

    /// <summary>The items of a set by name, from which the mapped ones are taken.</summary>
    private sealed class ItemSet
    {
        private readonly OdfPartContext _part;
        private readonly DiagnosticLocation? _location;

        public ItemSet(IReadOnlyList<OdfConfigNode> items, OdfPartContext part, DiagnosticLocation? location)
        {
            Left = [.. items];
            _part = part;
            _location = location;
        }

        public List<OdfConfigNode> Left { get; }

        public bool TryPeek(string name, out string value)
        {
            foreach (OdfConfigNode node in Left)
            {
                if (node.Kind == OdfConfigKind.Item && string.Equals(node.Name, name, StringComparison.Ordinal))
                {
                    value = node.Value ?? string.Empty;
                    return true;
                }
            }

            value = string.Empty;
            return false;
        }

        public bool? PeekFlag(string name)
        {
            return TryPeek(name, out string text) && OdfBoolean.TryRead(text, _part.Scope, name, _location, out bool flag) ? flag : null;
        }

        public bool? TakeFlag(string name)
        {
            bool? flag = PeekFlag(name);
            if (flag is not null)
            {
                Remove(name);
            }

            return flag;
        }

        public void Remove(string name)
        {
            _ = Left.RemoveAll(node => node.Kind == OdfConfigKind.Item && string.Equals(node.Name, name, StringComparison.Ordinal));
        }
    }
}
