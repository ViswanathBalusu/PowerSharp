// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>Puts the DrawingML of a shape in the place of its binary description, and restores shape identifiers (FR-PPT-287, FR-PPT-291).</summary>
/// <remarks>
/// <para>
/// [MS-PPT] leaves it to the application what the checksum of a shape counts (RoundTripShapeCheckSumForCustomLayouts12Atom), and PowerPoint uses the DrawingML of files that
/// have none. What tells an edit by an older program is the binary shape itself. PowerPoint compares it with the DrawingML: the frame is always the one of the binary shape,
/// a changed text replaces the text, and a changed fill or line drops the DrawingML as a whole.
/// </para>
/// <para>The package stays among the unmapped properties of the shape, from which a PPT save takes it (FR-PPT-290).</para>
/// </remarks>
/// <param name="payloads">The reader of payloads.</param>
/// <param name="presentation">The presentation.</param>
/// <param name="reporter">The reporter of the load.</param>
/// <param name="packages">Gets what becomes of the packages.</param>
internal sealed class ShapeRoundTripMapper(RoundTripPayloads payloads, Presentation presentation, DiagnosticsReporter reporter, ShapePackageStates packages)
{
    // Colors of the binary format are whole bytes, and a transformed theme color is rounded more than once on its way there.
    private const int ColorTolerance = 8;

    private static readonly DiagnosticsReporter s_silent = new(DiagnosticsSinks.Null);

    private bool _keeps;

    /// <summary>Reads the DrawingML of a shape.</summary>
    /// <param name="source">The binary shape.</param>
    /// <param name="binary">What the binary shape became.</param>
    /// <returns>The shape, with the frame of the binary one, or <see langword="null"/> when the binary one counts.</returns>
    internal Shape? Read(OfficeArtShape source, Shape binary)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binary);
        if (binary is OleObjectFrame
            || !source.Properties.TryGetComplex(PropertyIds.MetroBlob, out ReadOnlyMemory<byte> content)
            || MetroBlobReader.Read(payloads, presentation, content, source.Container.Offset) is not { Shape: { } shape, Overhang: var overhang })
        {
            return null;
        }

        DeclaredTransform? described = shape.DeclaredTransform;
        switch (binary, shape)
        {
            case (GroupShape before, GroupShape after):
                after.DeclaredGroupTransform = before.DeclaredGroupTransform is { } space && after.DeclaredGroupTransform is { } own
                    ? own with { Offset = space.Offset, Extent = space.Extent, Rotation = space.Rotation }
                    : before.DeclaredGroupTransform;
                break;
            case (GroupShape { DeclaredGroupTransform: { } group }, _):
                shape.DeclaredTransform = GetFrame(
                    new DeclaredTransform(group.Offset, group.Extent, group.Rotation, group.FlipHorizontal, group.FlipVertical),
                    shape.DeclaredTransform,
                    overhang);
                break;
            case (_, GroupShape):
                // A picture of a group; the space of its children is the one of the DrawingML.
                break;
            default:
                shape.DeclaredTransform = GetFrame(binary.DeclaredTransform, shape.DeclaredTransform, overhang);
                break;
        }

        // With an overhang, the package describes a binary shape that is a larger picture, which a save does not write again.
        _keeps = overhang is null && IsNear(described, shape.DeclaredTransform);
        return shape;
    }

    /// <summary>Notes that the shape of the last <see cref="Read"/> is part of the page now, so that a save can keep its package while nobody changes it.</summary>
    /// <param name="shape">The shape.</param>
    internal void Accept(Shape shape)
    {
        payloads.Use.Shapes++;
        if (_keeps)
        {
            packages.Accept(shape);
        }
    }

    /// <summary>Notes that the binary shape counts instead of the one of the last <see cref="Read"/>.</summary>
    /// <param name="shape">What the binary shape became.</param>
    internal void Refuse(Shape shape)
    {
        packages.Refuse(shape);
    }

    /// <summary>Reads the DrawingML of a background.</summary>
    /// <param name="source">The background shape.</param>
    /// <returns>The background, or <see langword="null"/> when the binary one counts.</returns>
    internal SlideBackground? ReadBackground(OfficeArtShape source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Properties.TryGetComplex(PropertyIds.MetroBlob, out ReadOnlyMemory<byte> content)
            ? MetroBlobReader.Read(payloads, presentation, content, source.Container.Offset)?.Background
            : null;
    }

    /// <summary>Tells whether the binary shape still has the fill and line of the DrawingML, and reports PS2211 when not.</summary>
    /// <param name="source">The binary shape.</param>
    /// <param name="blips">The pictures of the file.</param>
    /// <param name="isPlaceholder">Whether the binary shape is a placeholder.</param>
    /// <param name="shape">The shape of the DrawingML, in the tree of its page.</param>
    /// <param name="page">The page.</param>
    /// <returns>Whether the DrawingML counts.</returns>
    internal bool Matches(OfficeArtShape source, Pictures.BlipStoreReader blips, bool isPlaceholder, Shape shape, SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(page);

        // The binary shape of an effect or a graphic frame is a picture or a group, whose own fill says nothing.
        if (shape is not (AutoShape or Connector) || source.Is(OfficeArtShapeFlags.Group) || source.Properties.GetUInt32(PropertyIds.Picture, 0) != 0)
        {
            return true;
        }

        var context = new ShapeFormatContext(source.Properties, source.ShapeType, isPlaceholder, blips, s_silent);
        EffectiveTheme theme = page.GetEffectiveTheme();
        EffectiveShapeFormat format = shape.GetEffectiveFormat();
        if (IsSame(FillMapper.Map(context).Fill, format.Fill.Value, theme) && IsSame(LineMapper.Map(context)?.Fill, format.Line.Fill.Value, theme))
        {
            return true;
        }

        DocumentReports.Report(reporter, DiagnosticDescriptors.RoundTripRecordOrMetroBlobChecksum, source.Container.Offset, "metroBlob");
        return false;
    }

    /// <summary>Compares the text of the DrawingML with the binary text, and gives it the links of the latter.</summary>
    /// <param name="text">The text of the DrawingML.</param>
    /// <param name="binary">The binary text.</param>
    /// <returns>Whether both say the same.</returns>
    internal static bool TryMergeText(TextBody text, TextBody binary)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(binary);
        if (text.Paragraphs.Count != binary.Paragraphs.Count)
        {
            return false;
        }

        for (int i = 0; i < text.Paragraphs.Count; i++)
        {
            string now = TextOf(binary.Paragraphs[i]);
            string before = TextOf(text.Paragraphs[i]);
            if (!string.Equals(before, now, StringComparison.Ordinal) && !IsStandIn(before, now.Length))
            {
                return false;
            }
        }

        for (int i = 0; i < text.Paragraphs.Count; i++)
        {
            CopyCharacters(TextOf(binary.Paragraphs[i]), text.Paragraphs[i]);
            CopyLinks(binary.Paragraphs[i], text.Paragraphs[i]);
        }

        return true;
    }

    /// <summary>Restores the identifiers that the shapes of a page had in DrawingML, where they are unique on the page.</summary>
    /// <param name="shapes">The shapes with the identifiers.</param>
    /// <param name="tree">The shapes of the page.</param>
    internal static void RestoreIds(IReadOnlyList<(Shape Shape, uint Id)> shapes, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(tree);
        if (shapes.Count == 0)
        {
            return;
        }

        var wanted = new Dictionary<uint, int>();
        var changing = new HashSet<Shape>(ReferenceEqualityComparer.Instance);
        foreach ((Shape shape, uint id) in shapes)
        {
            wanted[id] = wanted.GetValueOrDefault(id) + 1;
            _ = changing.Add(shape);
        }

        foreach (Shape shape in ShapeCollection.ListSubtrees(tree.Shapes))
        {
            if (!changing.Contains(shape) && wanted.TryGetValue(shape.Id, out int count))
            {
                wanted[shape.Id] = count + 1;
            }
        }

        foreach ((Shape shape, uint id) in shapes)
        {
            if (wanted[id] == 1)
            {
                shape.SetIdFromFile(id);
            }
        }
    }

    /// <summary>Reads the identifier that a shape had in DrawingML.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="records">The round-trip records of the shape.</param>
    /// <returns>The identifier, or <see langword="null"/>.</returns>
    internal static uint? ReadId(RecordReader reader, IReadOnlyList<RecordEntry> records)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(records);
        foreach (RecordEntry record in records)
        {
            if (record.Header.Type == (ushort)RecordType.RoundTripShapeId12Atom && reader.TryGetBody(record, sizeof(uint), out ReadOnlySequence<byte> body))
            {
                uint id = DocumentReports.ReadUInt32(body, 0);
                return id == 0 ? null : id;
            }
        }

        return null;
    }

    // The binary frame counts, because an older program can have moved the shape. The numbers of the DrawingML are the same frame before it was rounded.
    private static DeclaredTransform? GetFrame(DeclaredTransform? binary, DeclaredTransform? read, MetroOverhang? overhang)
    {
        if (binary is not { Offset: { } offset, Extent: { } extent })
        {
            return read;
        }

        if (overhang is { } sides)
        {
            (Length left, Length width) = RemoveOverhang(offset.X, extent.Width, sides.Left, sides.Right);
            (Length top, Length height) = RemoveOverhang(offset.Y, extent.Height, sides.Top, sides.Bottom);

            // The picture shows the shape as it is turned, so its own rotation comes on top.
            binary = binary with
            {
                Offset = new Point2D(left, top),
                Extent = new Size2D(width, height),
                Rotation = (binary.Rotation ?? default) == default ? read?.Rotation : binary.Rotation,
                FlipHorizontal = binary.FlipHorizontal ?? read?.FlipHorizontal,
                FlipVertical = binary.FlipVertical ?? read?.FlipVertical,
            };
        }

        return read is { Offset: { } readOffset, Extent: { } readExtent }
            && IsNear(binary.Offset!.Value.X, readOffset.X)
            && IsNear(binary.Offset.Value.Y, readOffset.Y)
            && IsNear(binary.Extent!.Value.Width, readExtent.Width)
            && IsNear(binary.Extent.Value.Height, readExtent.Height)
                ? binary with { Offset = readOffset, Extent = readExtent }
                : binary;
    }

    private static (Length Start, Length Size) RemoveOverhang(Length start, Length size, double before, double after)
    {
        double part = 1 + after - before;
        if (!(part > 0))
        {
            return (start, size);
        }

        double inner = size.Emu / part;
        return (new Length((long)Math.Round(start.Emu - (before * inner))), new Length((long)Math.Round(inner)));
    }

    private static bool IsNear(DeclaredTransform? described, DeclaredTransform? used)
    {
        return described is { Offset: { } offset, Extent: { } extent } && used is { Offset: { } usedOffset, Extent: { } usedExtent }
            ? offset == usedOffset
                && extent == usedExtent
                && (described.Rotation ?? default) == (used.Rotation ?? default)
                && (described.FlipHorizontal ?? false) == (used.FlipHorizontal ?? false)
                && (described.FlipVertical ?? false) == (used.FlipVertical ?? false)
            : described is null && used is null;
    }

    // Two master units.
    private static bool IsNear(Length a, Length b)
    {
        return Math.Abs(a.Emu - b.Emu) <= 3176;
    }

    private static bool IsSame(Fill? binary, Fill read, EffectiveTheme theme)
    {
        return (binary, read) switch
        {
            (NoFill, SolidFill) or (SolidFill, NoFill) => false,
            (SolidFill before, SolidFill after) => IsSame(Quantization.ToRgb24(theme.Resolve(before.Color)), Quantization.ToRgb24(theme.Resolve(after.Color))),
            _ => true,
        };
    }

    private static bool IsSame(Rgb24 a, Rgb24 b)
    {
        return Math.Abs(a.R - b.R) <= ColorTolerance && Math.Abs(a.G - b.G) <= ColorTolerance && Math.Abs(a.B - b.B) <= ColorTolerance;
    }

    // Where the text is a binary shape above a picture of the effects, the DrawingML has a line or space for each of its characters.
    private static bool IsStandIn(string text, int length)
    {
        return text.Length == length && text.AsSpan().IndexOfAnyExcept("_ ￼") < 0;
    }

    private static void CopyCharacters(string source, Paragraph paragraph)
    {
        int position = 0;
        foreach (InlineItem item in paragraph.Items)
        {
            int length = LengthOf(item);
            if (item is Run run)
            {
                string text = source.Substring(position, length);
                if (!string.Equals(text, run.Text, StringComparison.Ordinal))
                {
                    run.Text = text;
                }
            }

            position += length;
        }
    }

    // A field counts as one character, whatever it shows.
    private static string TextOf(Paragraph paragraph)
    {
        var text = new System.Text.StringBuilder();
        foreach (InlineItem item in paragraph.Items)
        {
            _ = item switch
            {
                Run run => text.Append(run.Text),
                LineBreak => text.Append('\v'),
                _ => text.Append('\uFFFC'),
            };
        }

        return text.ToString();
    }

    private static void CopyLinks(Paragraph from, Paragraph to)
    {
        int position = 0;
        int next = 0;
        int end = 0;
        RunProperties? source = null;
        foreach (InlineItem item in to.Items)
        {
            while (end <= position && next < from.Items.Count)
            {
                InlineItem part = from.Items[next++];
                end += LengthOf(part);
                source = PropertiesOf(part);
            }

            if (PropertiesOf(item) is { } target)
            {
                target.ClickHyperlink = source?.ClickHyperlink;
                target.HoverHyperlink = source?.HoverHyperlink;
            }

            position += LengthOf(item);
        }
    }

    private static int LengthOf(InlineItem item)
    {
        return item is Run run ? run.Text.Length : 1;
    }

    private static RunProperties? PropertiesOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            _ => null,
        };
    }
}
