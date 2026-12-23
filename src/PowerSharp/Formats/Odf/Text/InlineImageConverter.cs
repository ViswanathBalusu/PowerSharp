// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Objects;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>
/// Turns images that stand in the text like characters into pictures of their own beside the text shape (FR-ODP-259, T23.10.05), because text in the model has no
/// images. The place is estimated from the characters in front, since no font is loaded while a file is read: a character is half its size wide and a line 1.2
/// times its size high. PS2325 is reported.
/// </summary>
internal sealed class InlineImageConverter
{
    private const double CharacterWidth = 0.5;
    private const double LineHeight = 1.2;
    private const double DefaultSize = 18;

    // The insets of a text body that declares none (ECMA-376 Part 1, 21.1.2.1.1).
    private const long DefaultSideInset = 91_440;
    private const long DefaultTopInset = 45_720;

    private readonly List<Entry> _entries = [];
    private OdfPageContext? _page;
    private OdfDrawingReader? _drawing;

    /// <summary>Sets where the pictures of the text that comes next go.</summary>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements, or <see langword="null"/> where a picture cannot stand beside the text; the frame is preserved then.</param>
    public void Begin(OdfPageContext? page, OdfDrawingReader? drawing)
    {
        _page = page;
        _drawing = drawing;
        _entries.Clear();
    }

    /// <summary>Reads a frame in a paragraph when it holds an image.</summary>
    /// <param name="reader">The reader, on the start tag of an inline element.</param>
    /// <param name="sink">The place in the text.</param>
    /// <returns><see langword="true"/> when the element was consumed, the reader being on the node after it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool TryRead(XmlReader reader, OdfInlineSink sink)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(sink);
        if (_page is not { } page || _drawing is not { } drawing || !OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "frame"))
        {
            return false;
        }

        DiagnosticLocation location = page.Part.Locate(reader) ?? new DiagnosticLocation(PartName: page.Part.PartName);
        string xml = reader.ReadOuterXml();
        using XmlReader inner = OdfObjectReader.CreateReader(xml, page.Part);
        _ = inner.MoveToContent();
        if (!HoldsImage(xml, page.Part))
        {
            sink.Add(sink.PreserveElement(inner));
            return true;
        }

        bool offset = OdfNamespaces.GetAttribute(inner, OdfNamespace.Text, "anchor-type") is "paragraph" or "char";
        OdfDrawingItem item = FrameReader.Read(inner, page, drawing);
        page.Part.Scope.Diagnostics.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.text.image");
        _entries.Add(new Entry(item, sink.Target, sink.TextLength, offset));
        return true;
    }

    /// <summary>Places the pictures of a text body, now that all of its text and its shape are known, and adds them to the page.</summary>
    /// <param name="body">The text.</param>
    /// <param name="shape">The shape of the text.</param>
    /// <param name="page">The page.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Complete(TextBody body, Shape shape, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(page);
        if (_entries.Count == 0)
        {
            return;
        }

        Point2D origin = shape.DeclaredTransform?.Offset ?? default;
        Size2D size = shape.DeclaredTransform?.Extent ?? default;
        foreach (Entry entry in _entries)
        {
            Shape picture = entry.Item.Shape;
            if (picture.DeclaredTransform is { Extent: { } extent } transform)
            {
                Point2D place = GetPosition(body, entry.Paragraph, entry.TextLength, size);
                Point2D own = entry.HasOffset ? transform.Offset ?? default : default;
                picture.DeclaredTransform = transform with { Offset = new Point2D(Bound(origin.X.Emu + (Int128)place.X.Emu + own.X.Emu), Bound(origin.Y.Emu + (Int128)place.Y.Emu + own.Y.Emu)), Extent = extent };
            }

            page.Floating.Add(entry.Item);
        }

        _entries.Clear();
    }

    /// <summary>Estimates where a character of a text is, from the top left corner of the shape. Text is taken as if it began at the left and at the top.</summary>
    /// <param name="body">The text.</param>
    /// <param name="paragraph">The paragraph of the character.</param>
    /// <param name="textLength">The number of characters of the paragraph in front of it.</param>
    /// <param name="size">The size of the shape.</param>
    /// <returns>The left end of the character and the top of its line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> or <paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public static Point2D GetPosition(TextBody body, Paragraph paragraph, int textLength, Size2D size)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(paragraph);
        long left = body.Properties.InsetLeft?.Emu ?? DefaultSideInset;
        long right = body.Properties.InsetRight?.Emu ?? DefaultSideInset;
        long width = Math.Max(size.Width.Emu - left - right, 1);
        double y = body.Properties.InsetTop?.Emu ?? DefaultTopInset;
        foreach (Paragraph other in body.Paragraphs)
        {
            double points = SizeOf(other);
            int columns = (int)Math.Clamp(width / (points * CharacterWidth * Length.EmuPerPoint), 1, int.MaxValue);
            double line = points * LineHeight * Length.EmuPerPoint;
            if (ReferenceEquals(other, paragraph))
            {
                double x = left + (textLength % columns * points * CharacterWidth * Length.EmuPerPoint);
                return new Point2D(Round(x), Round(y + (textLength / columns * line)));
            }

            int length = 0;
            foreach (Run run in other.Runs)
            {
                length += run.Text.Length;
            }

            y += Math.Max(((long)length + columns - 1) / columns, 1) * line;
        }

        return new Point2D(new Length(left), Round(y));
    }

    private static double SizeOf(Paragraph paragraph)
    {
        foreach (Run run in paragraph.Runs)
        {
            if (run.Properties.Size is { } size && size > Length.Zero)
            {
                return size.Emu / (double)Length.EmuPerPoint;
            }
        }

        return DefaultSize;
    }

    // The frame of an image has the image as its child; an image deeper inside belongs to a text box or an object.
    private static bool HoldsImage(string xml, OdfPartContext part)
    {
        using XmlReader reader = OdfObjectReader.CreateReader(xml, part);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1 && OdfNamespaces.Identify(reader.NamespaceURI) is OdfNamespace.Draw or OdfNamespace.Table)
            {
                return OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "image");
            }
        }

        return false;
    }

    private static Length Round(double emu)
    {
        return Bound((Int128)Math.Round(emu, MidpointRounding.AwayFromZero));
    }

    private static Length Bound(Int128 emu)
    {
        return new Length((long)Int128.Clamp(emu, Length.MinCoordinate.Emu, Length.MaxCoordinate.Emu));
    }

    private sealed record Entry(OdfDrawingItem Item, Paragraph Paragraph, int TextLength, bool HasOffset);
}
