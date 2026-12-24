// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

// p:style of p:sp, p:cxnSp and p:pic, and the a:style of the object defaults of a theme, which is the same CT_ShapeStyle (spec 08 section
// 5.4, SR-THM-040 to SR-THM-042). What is not one of the four references stays on the style node.
internal static class ShapeStyleMapper
{
    private const string ElementName = "style";
    private const string IndexAttribute = "idx";

    private static readonly PptxElementHandlerTable s_noRows = new([]);
    private static readonly object s_owner = new();

    private static readonly (string, string)[] s_slots =
        [(PptxNames.DrawingMl, "lnRef"), (PptxNames.DrawingMl, "fillRef"), (PptxNames.DrawingMl, "effectRef"), (PptxNames.DrawingMl, "fontRef")];

    private static readonly string[] s_collections = ["none", "major", "minor"];

    public static void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        seams.RegisterChild(ShapeElementKind.Sp, ElementName, Read)
            .RegisterChild(ShapeElementKind.CxnSp, ElementName, Read)
            .RegisterChild(ShapeElementKind.Pic, ElementName, Read);
    }

    public static void Register(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        _ = seams.RegisterChild(ShapeElementKind.Sp, ElementName, Write)
            .RegisterChild(ShapeElementKind.CxnSp, ElementName, Write)
            .RegisterChild(ShapeElementKind.Pic, ElementName, Write);
    }

    // Plans the preserved content of the styles of a tree, before the root of the part is written.
    public static void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            Plan(emitter, shape);
        }
    }

    // Plans the preserved content of the style of one shape.
    public static void Plan(PreservedXmlEmitter emitter, Shape shape)
    {
        if (ShapeStyleReference.Of(shape) is { HasPreserved: true } style)
        {
            _ = emitter.Plan(style);
        }
    }

    // Reads the element that the reader is on as a style and leaves the reader on its end tag.
    public static ShapeStyleReference ReadStyle(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder)
    {
        var walk = new Walk(context, reader, recorder);
        return walk.Read();
    }

    private static bool Read(ShapeReadServices services, PptxPartReader reader, Shape shape)
    {
        // A second p:style of a shape is kept as it is.
        if (ShapeStyleReference.Of(shape) is not null)
        {
            return false;
        }

        ShapeStyleReference style = ReadStyle(services.Context, reader, services.Recorder);
        switch (shape)
        {
            case AutoShape auto:
                auto.Style = style;
                break;
            case Connector connector:
                connector.Style = style;
                break;
            case PictureFrame picture:
                picture.Style = style;
                break;
            default:
                return false;
        }

        return true;
    }

    private static bool Write(ShapeWriteServices services, Shape shape)
    {
        if (ShapeStyleReference.Of(shape) is not { } style)
        {
            return false;
        }

        WriteStyle(services, "p", style);
        return true;
    }

    // Writes a style element, whose content was planned before.
    public static void WriteStyle(ShapeWriteServices services, string prefix, ShapeStyleReference style)
    {
        PptxXmlWriter writer = services.Writer;
        List<PreservedPayload> own = [.. style.Preserved];
        writer.StartElement(prefix, ElementName);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_slots);
        WriteReference(writer, children, style, 0, "lnRef", style.Line);
        WriteReference(writer, children, style, 1, "fillRef", style.Fill);
        WriteReference(writer, children, style, 2, "effectRef", style.Effect);
        if (!children.Contains(3) && (style.Absent & StyleReferenceParts.Font) == 0)
        {
            children.Before(3, counting: true);
            writer.StartElement("a", "fontRef");
            writer.WriteAttribute(IndexAttribute, style.UnknownCollection ?? s_collections[(int)style.Font.Collection]);
            WriteColor(writer, style.Font.Color);
            writer.EndElement();
            children.After(counting: true);
        }

        children.Finish();
        writer.EndElement();
    }

    // The bit of StyleReferenceParts of a slot is its position.
    private static void WriteReference(
        PptxXmlWriter writer,
        PreservedChildWriter children,
        ShapeStyleReference style,
        int slot,
        string name,
        StyleMatrixReference reference)
    {
        if (children.Contains(slot) || ((int)style.Absent & (1 << slot)) != 0)
        {
            return;
        }

        children.Before(slot, counting: true);
        writer.StartElement("a", name);
        writer.WriteAttribute(IndexAttribute, reference.Index.ToString(CultureInfo.InvariantCulture));
        WriteColor(writer, reference.Color);
        writer.EndElement();
        children.After(counting: true);
    }

    private static void WriteColor(PptxXmlWriter writer, ColorSpec? color)
    {
        if (color is not null)
        {
            DrawingColorWriter.WriteChoice(writer, color, addMissingLastColor: false);
        }
    }

    // The state of one read of a style element.
    private sealed class Walk
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PreservedXmlRecorder _recorder;
        private readonly ShapeChildTracker _tracker = new();
        private readonly PptxValueReader _values;
        private readonly ShapeStyleReference _style = new();
        private StyleReferenceParts _read;

        public Walk(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder)
        {
            _context = context;
            _reader = reader;
            _recorder = recorder;
            _values = new PptxValueReader(context, reader);
        }

        public ShapeStyleReference Read()
        {
            _ = _reader.MoveToElement();
            // The style is a property of the shape, not a node of the shape list: a block around it stays one of the shape, which is why the
            // alternate-content preserver of the shape list is not entered.
            using (_recorder.Enter(_style, _tracker.KnownBefore))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, _) => false);
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, s_owner, OnChild);
            }

            _style.Absent = (StyleReferenceParts.Line | StyleReferenceParts.Fill | StyleReferenceParts.Effect | StyleReferenceParts.Font) & ~_read;
            return _style;
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            StyleReferenceParts part = string.Equals(child.Namespace, PptxNames.DrawingMl, StringComparison.Ordinal)
                ? child.LocalName switch
                {
                    "lnRef" => StyleReferenceParts.Line,
                    "fillRef" => StyleReferenceParts.Fill,
                    "effectRef" => StyleReferenceParts.Effect,
                    "fontRef" => StyleReferenceParts.Font,
                    _ => StyleReferenceParts.None,
                }
                : StyleReferenceParts.None;

            // A repeated reference is kept as it is.
            bool known = part != StyleReferenceParts.None && (_read & part) == 0;
            if (known)
            {
                _read |= part;
                ReadReference(part);
            }
            else
            {
                _recorder.OnUnhandledChild(in child, reader);
            }

            _tracker.Add(known);
        }

        private void ReadReference(StyleReferenceParts part)
        {
            if (part == StyleReferenceParts.Font)
            {
                _ = _values.TryReadString(IndexAttribute, out string? token, required: true);
                int collection = Array.IndexOf(s_collections, token);
                _style.Font = new FontReference((ThemeFontCollectionIndex)Math.Max(collection, 0), ReadColor());
                _style.UnknownCollection = collection < 0 ? token : null;
                return;
            }

            // ST_StyleMatrixColumnIndex is an unsigned integer; the model holds an int, and the largest of them is past every list anyway.
            _ = _values.TryReadInteger(IndexAttribute, 0, uint.MaxValue, out long index, required: true);
            var reference = new StyleMatrixReference((int)Math.Clamp(index, 0, int.MaxValue), ReadColor());
            if (part == StyleReferenceParts.Line)
            {
                _style.Line = reference;
            }
            else if (part == StyleReferenceParts.Fill)
            {
                _style.Fill = reference;
            }
            else
            {
                _style.Effect = reference;
            }
        }

        private ColorSpec? ReadColor()
        {
            return DrawingColorReader.ReadChoice(_reader, _values, _recorder);
        }
    }
}
