// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Xml;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>A reference to a brush in a resource dictionary: the value <c>{StaticResource B1}</c> of the <c>Fill</c> or <c>Stroke</c> of a <c>Path</c> (FR-XPS-047).</summary>
internal sealed class XpsBrushReference : IXpsBrush
{
    /// <summary>Creates a reference.</summary>
    /// <param name="key">The key of the resource: a valid XML name without a colon.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid XML name without a colon.</exception>
    public XpsBrushReference(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!XpsNameAllocator.IsName(key))
        {
            throw new ArgumentException("A resource key is a valid XML name without a colon.", nameof(key));
        }

        Key = key;
        ReferenceValue = XpsResourceDictionaryWriter.FormatReference(key);
    }

    /// <summary>Gets the key of the resource.</summary>
    public string Key { get; }

    /// <inheritdoc/>
    public string ReferenceValue { get; }

    /// <inheritdoc/>
    public void Write(XmlWriter xml, string ns)
    {
        throw new InvalidOperationException("A reference is the value of an attribute; it has no element.");
    }

    /// <inheritdoc/>
    public void WriteProperty(XmlWriter xml, string ns, string property)
    {
        throw new InvalidOperationException("A reference is the value of an attribute; it has no property element.");
    }

    /// <inheritdoc/>
    public void WriteResource(XmlWriter xml, string ns, string keyNamespace, string key)
    {
        throw new InvalidOperationException("A reference is not a resource.");
    }
}

/// <summary>
/// The names and markup of resource dictionaries (spec 28 FR-XPS-029, FR-XPS-047; ECMA-388, resource dictionaries): the namespace of <c>x:Key</c>, the form of a reference, and the
/// <c>FixedPage.Resources</c> element of a page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Local dictionary.</b> A page writes the brushes that it uses more than once (<see cref="XpsPageBrushResources"/>) as the entries of <c>FixedPage.Resources</c> with the keys <c>B1</c>, <c>B2</c>, … in the
/// order of first use, and a <c>Path</c> refers to one as <c>Fill="{StaticResource B1}"</c>. The property element comes before the root canvas, as the schema has it, so the page writer takes a callback
/// (<see cref="FixedPageWriter.Begin"/>) that <see cref="XpsPageBrushResources.Write"/> serves.
/// </para>
/// <para>
/// <b>Remote dictionary.</b> With <c>ReuseSharedContent</c> a sub-list that the document draws more than once is a <c>VisualBrush</c> entry (key <c>S1</c>, <c>S2</c>, … in order of first use) of one remote
/// dictionary part (<see cref="XpsSharedContent"/>), which each page that uses it names as <c>Source</c> of the <c>ResourceDictionary</c> of its <c>FixedPage.Resources</c>; the page has a required-resource
/// relationship to the part (FR-XPS-016, <see cref="XpsRelationships.ForPage"/>). The entry is painted on a rectangle.
/// </para>
/// <para>
/// <b>Key namespace.</b> The attribute <c>x:Key</c> has the namespace <c>&lt;base&gt;/resourcedictionary-key</c>, where the base is the variant's (<see cref="XpsRelationships.TypeBase"/>), declared as <c>xmlns:x</c> on the
/// dictionary element.
/// </para>
/// </remarks>
internal static class XpsResourceDictionaryWriter
{
    /// <summary>The first letter of the key of a brush in the local dictionary of a page.</summary>
    public const string PageKeyPrefix = "B";

    /// <summary>The first letter of the key of a shared sub-list in the remote dictionary.</summary>
    public const string SharedKeyPrefix = "S";

    /// <summary>Gets the namespace of the <c>x:Key</c> attribute of a variant.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns><c>http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key</c> for MS XPS, <c>http://schemas.openxps.org/oxps/v1.0/resourcedictionary-key</c> for OpenXPS.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not defined.</exception>
    public static string KeyNamespace(XpsVariant variant)
    {
        return XpsRelationships.TypeBase(variant) + "/resourcedictionary-key";
    }

    /// <summary>Formats the value that refers to a resource: <c>{StaticResource key}</c>.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value of a <c>Fill</c> or <c>Stroke</c> attribute.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static string FormatReference(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return "{StaticResource " + key + "}";
    }

    /// <summary>Formats the key of the <paramref name="number"/>-th entry: the prefix and the number from 1.</summary>
    /// <param name="prefix"><see cref="PageKeyPrefix"/> or <see cref="SharedKeyPrefix"/>.</param>
    /// <param name="number">The number, from 1.</param>
    /// <returns>For example <c>B3</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is below 1.</exception>
    public static string FormatKey(string prefix, int number)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return prefix + number.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Starts the <c>ResourceDictionary</c> element: the declaration of <c>xmlns:x</c> and, for a page that uses a remote dictionary, its <c>Source</c>. The caller writes the entries and ends the element.
    /// </summary>
    /// <param name="xml">The writer.</param>
    /// <param name="variant">The variant.</param>
    /// <param name="ns">The namespace of the markup (<see cref="XpsRelationships.TypeBase"/>).</param>
    /// <param name="source">The part name of the remote dictionary, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="ns"/> is <see langword="null"/>.</exception>
    public static void StartDictionary(XmlWriter xml, XpsVariant variant, string ns, string? source)
    {
        StartDictionary(xml, KeyNamespace(variant), ns, source);
    }

    /// <summary>Starts the <c>ResourceDictionary</c> element with the namespace of its keys.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="keyNamespace">The namespace of <c>x:Key</c>.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <param name="source">The part name of the remote dictionary, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="ns"/> is <see langword="null"/>.</exception>
    public static void StartDictionary(XmlWriter xml, string keyNamespace, string ns, string? source)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        xml.WriteStartElement("ResourceDictionary", ns);
        xml.WriteAttributeString("xmlns", "x", null, keyNamespace);
        if (source is not null)
        {
            xml.WriteAttributeString("Source", source);
        }
    }
}

/// <summary>
/// The brushes that a page uses more than once, and the keys they get in <c>FixedPage.Resources</c> (spec 28 FR-XPS-047): a brush that occurs once is written where it is used.
/// </summary>
/// <remarks>
/// <para>
/// <b>Counting.</b> <see cref="Scan"/> walks the commands of a page, the sub-lists that it draws included (each use of a sub-list counts, as the page emitter inlines it), and counts the paints of fills, strokes and glyph
/// runs that become a brush element: a linear or radial gradient that <see cref="XpsBrushWriter.Plan"/> keeps as a gradient, and a visible pattern. Equal paints (<see cref="Paint.Equals(Paint?)"/>) are the same brush. Rectangle
/// gradients are canvases, solid colors are attributes and islands are images, so none of them is a resource. Content that a clip with an empty path hides is not counted; the tiles of patterns are not looked into
/// (their content is written inside the brush). A brush that a content handler writes itself is counted all the same, so a key can stay unused, which does no harm.
/// </para>
/// <para>
/// <b>Keys.</b> The brushes with two or more uses get <c>B1</c>, <c>B2</c>, … in the order of their first use, so the numbers have no gaps. The scan is final: <see cref="Scan"/> returns a frozen plan.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes <c>FixedPage.Resources</c> when there is a shared brush or a remote dictionary to name, and nothing otherwise. The entries are brush elements with <c>x:Key</c>, written by the page
/// emitter on the display list that was scanned (<see cref="XpsPageEmitter.CreateBrush"/>), so that a pattern entry holds its tile.
/// </para>
/// </remarks>
internal sealed class XpsPageBrushResources
{
    private readonly string _element;
    private readonly string _keyNamespace;
    private readonly List<Paint> _shared = [];
    private readonly Dictionary<Paint, string> _keys = [];

    private XpsPageBrushResources(string element, string keyNamespace)
    {
        _element = element;
        _keyNamespace = keyNamespace;
    }

    /// <summary>Gets the number of brushes that are written as resources.</summary>
    public int Count => _shared.Count;

    /// <summary>Gets the brushes that are written as resources, in the order of their keys.</summary>
    public IReadOnlyList<Paint> Brushes => _shared;

    /// <summary>Counts the brushes of a page and gives the keys.</summary>
    /// <param name="page">The page.</param>
    /// <param name="variant">The variant, which decides the namespace of <c>x:Key</c>.</param>
    /// <param name="drawnOtherwise">Tells which paints are never written as brushes on this page, because an island draws them.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not defined.</exception>
    public static XpsPageBrushResources Scan(DisplayList page, XpsVariant variant, Func<Paint, bool>? drawnOtherwise = null)
    {
        return Collect(page, drawnOtherwise, new XpsPageBrushResources("FixedPage.Resources", XpsResourceDictionaryWriter.KeyNamespace(variant)));
    }

    /// <summary>Counts the brushes of a page for WPF, which are resources of its outer canvas (<see cref="FixedPageWriter.BeginXaml"/>).</summary>
    /// <param name="page">The page.</param>
    /// <param name="drawnOtherwise">Tells which paints are never written as brushes on this page.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static XpsPageBrushResources ScanXaml(DisplayList page, Func<Paint, bool>? drawnOtherwise)
    {
        return Collect(page, drawnOtherwise, new XpsPageBrushResources("Canvas.Resources", FixedPageWriter.XamlLanguageNamespace));
    }

    private static XpsPageBrushResources Collect(DisplayList page, Func<Paint, bool>? drawnOtherwise, XpsPageBrushResources resources)
    {
        ArgumentNullException.ThrowIfNull(page);
        var counts = new Dictionary<Paint, int>();
        var order = new List<Paint>();
        XpsContentScanner.Scan(
            page,
            paint =>
            {
                if (!IsBrush(paint) || drawnOtherwise?.Invoke(paint) == true)
                {
                    return;
                }

                if (counts.TryGetValue(paint, out int count))
                {
                    counts[paint] = count + 1;
                }
                else
                {
                    counts[paint] = 1;
                    order.Add(paint);
                }
            },
            onDrawList: null);

        foreach (Paint paint in order)
        {
            if (counts[paint] > 1)
            {
                resources._shared.Add(paint);
                resources._keys.Add(paint, XpsResourceDictionaryWriter.FormatKey(XpsResourceDictionaryWriter.PageKeyPrefix, resources._shared.Count));
            }
        }

        return resources;
    }

    /// <summary>Tells whether a paint is written as a brush element, which a resource can hold.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns><see langword="true"/> for a gradient that XPS draws as a gradient brush and for a pattern that draws something.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static bool IsBrush(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return paint.Kind switch
        {
            PaintKind.LinearGradient or PaintKind.RadialGradient => XpsBrushWriter.Plan(paint).Outcome == XpsBrushOutcome.Gradient,
            PaintKind.Pattern => XpsPatternWriter.IsVisible((PatternPaint)paint),
            _ => false,
        };
    }

    /// <summary>Gets the key of a shared brush.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="key">The key, <c>B1</c> and so on.</param>
    /// <returns><see langword="true"/> when the brush is a resource.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public bool TryGetKey(Paint paint, out string key)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (_keys.TryGetValue(paint, out string? found))
        {
            key = found;
            return true;
        }

        key = string.Empty;
        return false;
    }

    /// <summary>Writes the <c>FixedPage.Resources</c> property element of the page: the brushes with their keys, and the <c>Source</c> of the remote dictionary.</summary>
    /// <param name="xml">The writer, with the attributes of the page written and no child element yet.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <param name="display">The display list that was scanned.</param>
    /// <param name="content">The content handler of the page, for the commands inside the tile of a pattern.</param>
    /// <param name="images">The resolver of the image parts, for the tiles that are images.</param>
    /// <param name="remoteSource">The part name of the remote dictionary that the page uses (<see cref="XpsSharedContent.PartName"/>), or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when the element was written; <see langword="false"/> when the page has no resources.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/>, <paramref name="ns"/> or <paramref name="display"/> is <see langword="null"/>.</exception>
    public bool Write(
        XmlWriter xml,
        string ns,
        DisplayList display,
        XpsContentHandler? content = null,
        XpsImageSourceResolver? images = null,
        string? remoteSource = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        ArgumentNullException.ThrowIfNull(display);
        if (_shared.Count == 0 && remoteSource is null)
        {
            return false;
        }

        xml.WriteStartElement(_element, ns);
        XpsResourceDictionaryWriter.StartDictionary(xml, _keyNamespace, ns, remoteSource);
        var fragment = FixedPageWriter.CreateFragment(xml, ns);
        var entries = new XpsPageEmitter(fragment, content, images: images);
        entries.Attach(display);
        foreach (Paint paint in _shared)
        {
            IXpsBrush brush = entries.CreateBrush(paint)
                ?? throw new InvalidOperationException("The paint " + paint.Kind + " is not a brush; it cannot be a resource.");
            brush.WriteResource(xml, ns, _keyNamespace, _keys[paint]);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
        return true;
    }
}

/// <summary>A sub-list that the shared dictionary holds: its key and the rectangle it is painted on.</summary>
/// <param name="Key">The key of the <c>VisualBrush</c> entry: <c>S1</c> and so on.</param>
/// <param name="Bounds">The rectangle, in the space of the sub-list, that holds everything the sub-list draws (and the viewport of the brush); empty when the sub-list draws nothing.</param>
internal readonly record struct XpsSharedReference(string Key, RectangleF Bounds)
{
    /// <summary>Gets a value that tells whether the sub-list draws nothing, so that no rectangle is painted.</summary>
    public bool IsEmpty => Bounds.IsEmpty;
}

/// <summary>
/// The sub-lists that a document draws more than once, as <c>VisualBrush</c> entries of one remote resource dictionary part (spec 28 FR-XPS-029, SR-XPS-014), when <c>ReuseSharedContent</c> is set.
/// </summary>
/// <remarks>
/// <para>
/// <b>Counting.</b> <see cref="CountUses"/> adds the uses of the sub-lists on a page (<see cref="XpsContentScanner"/>: each <c>DrawList</c> that is drawn, nested ones included). A sub-list is identified by what
/// the identity function says (spec 28 says "used more than once in the document", and a display list has no identity of its sub-lists across pages): by default a sub-list of one display list, so that the count is per
/// page; the exporter can pass a function that names equal content on different pages the same (for example a master page). The counts are final when the first page is emitted, and they need every page scanned before,
/// which holds display lists longer than the page loop of spec 28 section 6.2 does; that is the caller's decision.
/// </para>
/// <para>
/// <b>Entries.</b> <see cref="TryReference"/> makes the entry when it is asked for the first time, so that the keys <c>S1</c>, <c>S2</c>, … follow the order of first use and the sub-list is written while its display list is
/// still alive: the entry is <c>&lt;VisualBrush x:Key Viewbox Viewport ViewboxUnits ViewportUnits TileMode="None"&gt;</c> over the rectangle that holds the content (<see cref="XpsSubListBounds"/>, grown by
/// <see cref="Margin"/>), with a canvas of the commands of the sub-list in its own space. Viewbox and viewport are the same rectangle, so the brush does not scale; the page paints the rectangle in the canvas of the
/// transform of the <c>DrawList</c>. Sub-lists inside an entry are inlined (an entry cannot refer to an entry that is written later). The dictionary lives in memory until <see cref="WriteTo"/>.
/// </para>
/// <para>The instance is not thread-safe.</para>
/// </remarks>
internal sealed class XpsSharedContent : IDisposable
{
    /// <summary>The distance, in points, by which the rectangle of an entry exceeds the bounds of its content: room for anti-aliasing, miter joins and the width of a hairline.</summary>
    public const float Margin = 2f;

    private readonly string _ns;
    private readonly string _keyNamespace;
    private readonly Func<DisplayList, SubListId, object>? _identity;
    private readonly Dictionary<object, int> _counts = [];
    private readonly Dictionary<object, XpsSharedReference> _entries = [];
    private MemoryStream? _buffer;
    private XmlWriter? _xml;
    private bool _completed;

    /// <summary>Creates the shared content of a document.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="partName">The part name of the dictionary (<see cref="XpsPartNames.ResourceDictionary"/>).</param>
    /// <param name="identity">
    /// Names a sub-list of a page so that equal sub-lists of different pages get the same name (equal by <see cref="object.Equals(object?)"/>), or <see langword="null"/> for the identity within one display list.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is not a part in the dictionaries folder.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not defined.</exception>
    public XpsSharedContent(XpsVariant variant, string partName, Func<DisplayList, SubListId, object>? identity = null)
    {
        ArgumentNullException.ThrowIfNull(partName);
        if (!partName.StartsWith(XpsPartNames.DictionariesFolder + "/", StringComparison.Ordinal) || !partName.EndsWith(".dict", StringComparison.Ordinal))
        {
            throw new ArgumentException("The part name must be a .dict part in " + XpsPartNames.DictionariesFolder + ".", nameof(partName));
        }

        _ns = XpsRelationships.TypeBase(variant);
        _keyNamespace = XpsResourceDictionaryWriter.KeyNamespace(variant);
        _identity = identity;
        PartName = partName;
    }

    /// <summary>Gets the part name of the dictionary, which pages name as the <c>Source</c> of their resources and relate to.</summary>
    public string PartName { get; }

    /// <summary>Gets the number of entries made so far.</summary>
    public int EntryCount => _entries.Count;

    /// <summary>Counts the uses of the sub-lists that a page draws.</summary>
    /// <param name="page">The page.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An entry was made already: the counts are final.</exception>
    public void CountUses(DisplayList page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_entries.Count != 0)
        {
            throw new InvalidOperationException("The uses are counted before the first entry is made.");
        }

        XpsContentScanner.Scan(
            page,
            onPaint: null,
            onDrawList: id =>
            {
                object key = KeyOf(page, id);
                _counts[key] = _counts.TryGetValue(key, out int count) ? count + 1 : 1;
            });
    }

    /// <summary>Tells whether a sub-list is drawn more than once in the document, as far as the uses were counted.</summary>
    /// <param name="page">The display list that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <returns><see langword="true"/> for two uses or more.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public bool IsShared(DisplayList page, SubListId id)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _counts.TryGetValue(KeyOf(page, id), out int count) && count > 1;
    }

    /// <summary>Tells whether a page draws a sub-list that is shared, so that it names the remote dictionary.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when at least one drawn <c>DrawList</c> is shared.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public bool UsesSharedContent(DisplayList page)
    {
        ArgumentNullException.ThrowIfNull(page);
        bool uses = false;
        XpsContentScanner.Scan(page, onPaint: null, onDrawList: id => uses |= IsShared(page, id));
        return uses;
    }

    /// <summary>Gets the entry of a sub-list, making it when it is asked for the first time.</summary>
    /// <param name="page">The display list that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <param name="content">The content handler, for the commands of the sub-list.</param>
    /// <param name="images">The resolver of the image parts.</param>
    /// <param name="reference">The key and the rectangle.</param>
    /// <returns><see langword="false"/> when the sub-list is not shared (it is drawn inline).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The part was written or the instance disposed.</exception>
    public bool TryReference(DisplayList page, SubListId id, XpsContentHandler? content, XpsImageSourceResolver? images, out XpsSharedReference reference)
    {
        ArgumentNullException.ThrowIfNull(page);
        ObjectDisposedException.ThrowIf(_completed, this);
        reference = default;
        object name = KeyOf(page, id);
        if (!_counts.TryGetValue(name, out int count) || count < 2)
        {
            return false;
        }

        if (_entries.TryGetValue(name, out reference))
        {
            return true;
        }

        RectangleF? bounds = XpsSubListBounds.Compute(page, id);
        string key = XpsResourceDictionaryWriter.FormatKey(XpsResourceDictionaryWriter.SharedKeyPrefix, _entries.Count + 1);
        if (bounds is not { } found)
        {
            reference = new XpsSharedReference(key, default);
            _entries.Add(name, reference);
            return true;
        }

        RectangleF area = found.Inflate(Margin, Margin);
        WriteEntry(page, id, key, area, content, images);
        reference = new XpsSharedReference(key, area);
        _entries.Add(name, reference);
        return true;
    }

    /// <summary>Writes the dictionary part: <c>ResourceDictionary</c> with the entries that were made.</summary>
    /// <param name="output">The stream of the part (<see cref="XpsPackageWriter.BeginDictionary"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No entry has a rectangle: there is nothing to write (<see cref="HasPart"/>), or the part was written.</exception>
    public void WriteTo(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_completed || _xml is null || _buffer is null)
        {
            throw new InvalidOperationException("The shared dictionary has no entry with content, or was written already.");
        }

        _xml.WriteEndElement();
        _xml.Flush();
        _completed = true;
        _buffer.Position = 0;
        _buffer.CopyTo(output);
    }

    /// <summary>Gets a value that tells whether the dictionary has anything to write (an entry that draws something).</summary>
    public bool HasPart => !_completed && _xml is not null;

    /// <summary>Releases the buffer.</summary>
    public void Dispose()
    {
        _xml?.Dispose();
        _buffer?.Dispose();
        _xml = null;
        _buffer = null;
        _completed = true;
    }

    private object KeyOf(DisplayList page, SubListId id)
    {
        return _identity is null ? (page, id) : _identity(page, id);
    }

    private static string Rectangle(RectangleF area)
    {
        return XpsNumberFormat.Coordinate(area.X) + "," + XpsNumberFormat.Coordinate(area.Y) + "," + XpsNumberFormat.Coordinate(area.Width) + "," + XpsNumberFormat.Coordinate(area.Height);
    }

    private void WriteEntry(DisplayList page, SubListId id, string key, RectangleF area, XpsContentHandler? content, XpsImageSourceResolver? images)
    {
        string rectangle = Rectangle(area);
        XmlWriter xml = Start();
        xml.WriteStartElement("VisualBrush", _ns);
        xml.WriteAttributeString("x", "Key", _keyNamespace, key);
        xml.WriteAttributeString("Viewbox", rectangle);
        xml.WriteAttributeString("Viewport", rectangle);
        xml.WriteAttributeString("ViewboxUnits", "Absolute");
        xml.WriteAttributeString("ViewportUnits", "Absolute");
        xml.WriteAttributeString("TileMode", "None");
        xml.WriteStartElement("VisualBrush.Visual", _ns);
        var fragment = FixedPageWriter.CreateFragment(xml, _ns);
        var emitter = new XpsPageEmitter(fragment, content, images: images);
        fragment.StartCanvas();
        emitter.EmitSubList(page, id);
        fragment.EndCanvas();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    // The writer of the dictionary, with the root element started.
    private XmlWriter Start()
    {
        if (_xml is not null)
        {
            return _xml;
        }

        _buffer = new MemoryStream();
        _buffer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"u8);
        _xml = SafeXml.CreateWriter(_buffer, new SafeXmlWriterOptions(WriteDeclaration: false));
        _xml.WriteStartElement("ResourceDictionary", _ns);
        _xml.WriteAttributeString("xmlns", _ns);
        _xml.WriteAttributeString("xmlns", "x", null, _keyNamespace);
        return _xml;
    }
}

/// <summary>
/// Walks the commands of a display list the way the page emitter does, to find out what it will write (the scan that precedes the page: resources go before the content in the markup).
/// </summary>
/// <remarks>
/// A <c>DrawList</c> is expanded for every use, to the depth and the command count that the emitter allows (<see cref="XpsPageEmitter.MaxSubListDepth"/>, <see cref="XpsPageEmitter.MaxCommands"/>); a page that exceeds a limit
/// stops the scan, and the emitter then refuses the page. Commands inside a clip with an empty path are skipped, as the emitter skips them.
/// </remarks>
internal static class XpsContentScanner
{
    /// <summary>Walks a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="onPaint">Called with the paint of every fill, stroke and glyph run that is drawn, or <see langword="null"/>.</param>
    /// <param name="onDrawList">Called with the sub-list of every <c>DrawList</c> that is drawn (before its commands), or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static void Scan(DisplayList page, Action<Paint>? onPaint, Action<SubListId>? onDrawList)
    {
        ArgumentNullException.ThrowIfNull(page);
        var walker = new Walker(page, onPaint, onDrawList);
        walker.Run(page.Commands, page.Payloads, 0);
    }

    private sealed class Walker(DisplayList page, Action<Paint>? onPaint, Action<SubListId>? onDrawList)
    {
        private readonly List<bool> _clips = [];
        private int _hidden;
        private long _budget = XpsPageEmitter.MaxCommands;

        public void Run(ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth)
        {
            int floor = _clips.Count;
            foreach (Command command in commands)
            {
                if (--_budget < 0)
                {
                    return;
                }

                switch (command.Opcode)
                {
                    case Opcode.PushClip:
                        {
                            bool empty = page.Resources[command.AsPushClip().Path].IsEmpty;
                            _clips.Add(empty);
                            if (empty)
                            {
                                _hidden++;
                            }

                            break;
                        }

                    case Opcode.PushClipGlyphs:
                        _clips.Add(false);
                        break;
                    case Opcode.PopClip:
                        if (_clips.Count > floor)
                        {
                            if (_clips[^1])
                            {
                                _hidden--;
                            }

                            _clips.RemoveAt(_clips.Count - 1);
                        }

                        break;
                    case Opcode.FillPath when _hidden == 0:
                        onPaint?.Invoke(page.Resources[command.AsFillPath().Paint]);
                        break;
                    case Opcode.StrokePath when _hidden == 0:
                        onPaint?.Invoke(page.Resources[command.AsStrokePath().Paint]);
                        break;
                    case Opcode.DrawGlyphRun when _hidden == 0:
                        {
                            DrawGlyphRunView run = command.AsDrawGlyphRun(payloads);
                            if (run.FillPaint is { } fill)
                            {
                                onPaint?.Invoke(page.Resources[fill]);
                            }

                            if (run.StrokePaint is { } stroke)
                            {
                                onPaint?.Invoke(page.Resources[stroke]);
                            }

                            break;
                        }

                    case Opcode.DrawList when _hidden == 0 && depth < XpsPageEmitter.MaxSubListDepth:
                        {
                            DrawListView view = command.AsDrawList(payloads);
                            onDrawList?.Invoke(view.SubList);
                            SubList subList = page.Resources.SubLists[view.SubList];
                            Run(subList.Commands, subList.Payloads, depth + 1);
                            break;
                        }
                }
            }

            // A stream that is not balanced is the emitter's to refuse; the scan leaves the scopes it opened.
            while (_clips.Count > floor)
            {
                if (_clips[^1])
                {
                    _hidden--;
                }

                _clips.RemoveAt(_clips.Count - 1);
            }
        }
    }
}

/// <summary>
/// The rectangle that holds everything a sub-list draws, in the space of the sub-list (the viewport of its shared <c>VisualBrush</c>, <see cref="XpsSharedContent"/>).
/// </summary>
/// <remarks>
/// The bounds are conservative: the union of the bounds of every path, stroke (grown by half its width times the miter limit, at least 1), image, glyph run and nested sub-list under the transforms of the commands. Clips
/// and layers are ignored, so a clipped drawing may have a larger rectangle than it needs, never a smaller one.
/// </remarks>
internal static class XpsSubListBounds
{
    /// <summary>Computes the bounds of a sub-list.</summary>
    /// <param name="page">The display list that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <returns>The bounds, or <see langword="null"/> when the sub-list draws nothing (or its bounds are not finite).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static RectangleF? Compute(DisplayList page, SubListId id)
    {
        ArgumentNullException.ThrowIfNull(page);
        var state = new State(page);
        SubList subList = page.Resources.SubLists[id];
        state.Walk(subList.Commands, subList.Payloads, Matrix3x2.Identity, 0);
        return state.Result is { } bounds && bounds.IsFinite ? bounds : null;
    }

    private sealed class State(DisplayList page)
    {
        private bool _any;
        private RectangleF _union;
        private long _budget = XpsPageEmitter.MaxCommands;

        public RectangleF? Result => _any ? _union : null;

        public void Walk(ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 outer, int depth)
        {
            var stack = new List<Matrix3x2> { outer };
            foreach (Command command in commands)
            {
                if (--_budget < 0)
                {
                    return;
                }

                Matrix3x2 current = stack[^1];
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        stack.Add(Matrix3x2.Multiply(command.AsPushTransform(payloads).Transform, current));
                        break;
                    case Opcode.PopTransform:
                        if (stack.Count > 1)
                        {
                            stack.RemoveAt(stack.Count - 1);
                        }

                        break;
                    case Opcode.FillPath:
                        Add(page.Resources[command.AsFillPath().Path].Bounds, current, 0f);
                        break;
                    case Opcode.StrokePath:
                        {
                            StrokePathView view = command.AsStrokePath();
                            StrokeStyle style = page.Resources[view.Stroke];
                            float reach = style.IsHairline ? 1f : Math.Max(1f, style.Width * Math.Max(1f, style.MiterLimit) / 2f);
                            Add(page.Resources[view.Path].Bounds, current, reach);
                            break;
                        }

                    case Opcode.DrawImage:
                        Add(new RectangleF(0f, 0f, 1f, 1f), Matrix3x2.Multiply(command.AsDrawImage(payloads).Transform, current), 0f);
                        break;
                    case Opcode.DrawGlyphRun:
                        {
                            DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                            if (page.Resources[view.GlyphRun] is GlyphRun run)
                            {
                                // A stroked run, and the synthetic bold that is drawn as an outline stroke, reach past the outline.
                                Add(GlyphRunGeometry.GetOutline(run).Bounds, current, view.HasStroke ? 2f : 1f);
                            }

                            break;
                        }

                    case Opcode.DrawList when depth < XpsPageEmitter.MaxSubListDepth:
                        {
                            DrawListView view = command.AsDrawList(payloads);
                            SubList subList = page.Resources.SubLists[view.SubList];
                            Walk(subList.Commands, subList.Payloads, Matrix3x2.Multiply(view.Transform, current), depth + 1);
                            break;
                        }
                }
            }
        }

        private void Add(RectangleF bounds, Matrix3x2 transform, float grow)
        {
            if (!bounds.IsFinite || (bounds.Width < 0f) || (bounds.Height < 0f))
            {
                return;
            }

            RectangleF mapped = Affine.TransformBounds(bounds, transform).Inflate(grow, grow);
            if (!mapped.IsFinite)
            {
                return;
            }

            _union = _any ? RectangleF.Union(_union, mapped) : mapped;
            _any = true;
        }
    }
}
