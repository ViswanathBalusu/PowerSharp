// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Hashes what the drawing of the shapes of a master or layout on a page depends on (FR-SCN-261): the shapes as they are saved, which names
/// images by their content, what they inherit (the themes of the drawn page and the default and master text styles) and the fonts of the text.
/// </summary>
/// <remarks>
/// Inherited values are hashed where they are declared, so that a change of any of them changes the hash. The content of charts and
/// SmartArt parts and the definitions of table styles are not hashed, which only matters to a cache that outlives a session.
/// </remarks>
internal static class ContentHasher
{
    private const string PartName = "/hash.xml";

    /// <summary>Gets the hash of the content of <paramref name="source"/> as drawn on <paramref name="page"/>.</summary>
    internal static UInt128 Hash(SlideBase source, SlideBase page, EffectiveTheme pageTheme, IFontProvider fonts)
    {
        var hash = new XxHash128();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        AddShapes(hash, source, scope);
        AddInherited(hash, source, page, scope);
        AddFonts(hash, source, pageTheme, fonts);
        return hash.GetCurrentHashAsUInt128();
    }

    /// <summary>Gets the hash of the font faces that the texts of a page ask for, and of those that stand for families that are missing.</summary>
    internal static UInt128 HashFonts(SlideBase source, EffectiveTheme pageTheme, IFontProvider fonts)
    {
        var hash = new XxHash128();
        AddFonts(hash, source, pageTheme, fonts);
        return hash.GetCurrentHashAsUInt128();
    }

    /// <summary>
    /// Gets the hash of what every page depends on in the presentation itself, for a cache that outlives a session: the slide size, the default text style, the table styles, and the settings of text.
    /// </summary>
    internal static UInt128 HashPresentation(Presentation presentation)
    {
        var hash = new XxHash128();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        KinsokuSettings? kinsoku = presentation.Kinsoku;
        Add(hash, FormattableString.Invariant($"{presentation.SlideSize.Width.Emu} {presentation.SlideSize.Height.Emu} {presentation.Settings.EffectiveRightToLeft} {kinsoku is null}"));
        foreach (string? text in new[] { presentation.TextOptions.DefaultLanguage, kinsoku?.Language, kinsoku?.InvalidLineStartChars, kinsoku?.InvalidLineEndChars })
        {
            Add(hash, text ?? string.Empty);
        }

        AddXml(hash, scope, (writer, emitter) =>
        {
            foreach (ModelNode node in ListStyleMapper.NodesOf(presentation.DefaultTextStyle))
            {
                _ = emitter.Plan(node);
            }

            var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            emitter.StartRoot(writer, "root", namespaces);
            DefaultTextStyleMapper.Write(writer, presentation, emitter);
        });
        AddXml(hash, scope, (writer, _) => TableStylesPartWriter.Write(writer, presentation));
        return hash.GetCurrentHashAsUInt128();
    }

    /// <summary>Gets the hash of the colors that the scheme slots have on a page: the color scheme seen through the color map.</summary>
    internal static UInt128 HashColors(EffectiveTheme theme)
    {
        var hash = new XxHash128();
        Span<byte> bytes = stackalloc byte[16];
        foreach (SchemeColor slot in Enum.GetValues<SchemeColor>())
        {
            // phClr has no color of its own.
            if (slot == SchemeColor.PlaceholderColor || theme.GetSchemeColor(slot) is null)
            {
                continue;
            }

            ColorF color = theme.Resolve(ColorSpec.FromScheme(slot));
            BinaryPrimitives.WriteInt32LittleEndian(bytes, BitConverter.SingleToInt32Bits(color.R));
            BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], BitConverter.SingleToInt32Bits(color.G));
            BinaryPrimitives.WriteInt32LittleEndian(bytes[8..], BitConverter.SingleToInt32Bits(color.B));
            BinaryPrimitives.WriteInt32LittleEndian(bytes[12..], BitConverter.SingleToInt32Bits(color.A));
            Add(hash, slot.ToString());
            hash.Append(bytes);
        }

        return hash.GetCurrentHashAsUInt128();
    }

    private static void AddShapes(XxHash128 hash, SlideBase source, OperationScope scope)
    {
        SourcePage? loaded = null;
        _ = source.Shapes.Shapes.Count > 0 && (source.HomePresentation.SourcePackage?.Pages.TryGetValue(source, out loaded) ?? false);
        using var canonical = CanonicalNodeWriter.ForSave(loaded?.Readers, scope);
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, CheckCharacters = false }))
        {
            // In document order; a group brings its children with it.
            foreach (Shape shape in source.Shapes.Shapes)
            {
                canonical.Write(writer, shape);
            }
        }

        hash.Append(output.GetBuffer().AsSpan(0, (int)output.Length));
    }

    private static void AddInherited(XxHash128 hash, SlideBase source, SlideBase page, OperationScope scope)
    {
        SlideLayout? layout = page is Slide slide ? slide.Layout : page as SlideLayout;
        SlideMaster? master = page as SlideMaster ?? layout?.Master ?? source as SlideMaster;
        if (master is not null)
        {
            AddXml(hash, scope, (writer, emitter) => ThemePartWriter.Write(writer, emitter, master.Theme));
            AddPictures(hash, master.Theme.Formats);
        }

        foreach (ThemeOverride? themeOverride in new[] { layout?.ThemeOverride, (page as Slide)?.ThemeOverride })
        {
            if (themeOverride is not null)
            {
                Add(hash, "override");
                AddXml(hash, scope, (writer, emitter) => ThemePartWriter.WriteOverride(writer, emitter, themeOverride));
                if (themeOverride.Formats is { } formats)
                {
                    AddPictures(hash, formats);
                }
            }
        }

        AddXml(hash, scope, (writer, emitter) =>
        {
            ListStyle[] styles = master is null
                ? [source.HomePresentation.DefaultTextStyle]
                : [source.HomePresentation.DefaultTextStyle, master.TitleStyle, master.BodyStyle, master.OtherStyle];
            foreach (ModelNode node in styles.SelectMany(ListStyleMapper.NodesOf))
            {
                _ = emitter.Plan(node);
            }

            var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            emitter.StartRoot(writer, "root", namespaces);
            DefaultTextStyleMapper.Write(writer, source.HomePresentation, emitter);
            if (master is not null)
            {
                ListStyleMapper.Write(writer, "p", "titleStyle", master.TitleStyle, emitter);
                ListStyleMapper.Write(writer, "p", "bodyStyle", master.BodyStyle, emitter);
                ListStyleMapper.Write(writer, "p", "otherStyle", master.OtherStyle, emitter);
            }
        });
    }

    private static void AddXml(XxHash128 hash, OperationScope scope, Action<PptxXmlWriter, PreservedXmlEmitter> write)
    {
        using var output = new MemoryStream();
        using (var writer = new PptxXmlWriter(output, scope, PartName))
        {
            write(writer, new PreservedXmlEmitter(scope, readContext: null, PartName));
            writer.Writer.Flush();
        }

        hash.Append(output.ToArray());
    }

    private static void AddPictures(XxHash128 hash, FormatScheme formats)
    {
        foreach (IReadOnlyList<Fill> list in new[] { formats.FillStyles, formats.BackgroundFillStyles })
        {
            foreach (Fill fill in list)
            {
                if (fill is PictureFill { Blip.Image: { } image })
                {
                    Add(hash, image.Id.ToString());
                }
            }
        }
    }

    private static void AddFonts(XxHash128 hash, SlideBase source, EffectiveTheme pageTheme, IFontProvider fonts)
    {
        var requests = new SortedSet<(string Family, bool Bold, bool Italic)>();

        // A theme override of the page changes what the theme fonts of the shapes stand for.
        FontScheme scheme = pageTheme.Fonts;
        foreach (ThemeFont font in new[] { scheme.Major.Latin, scheme.Minor.Latin, scheme.Major.EastAsian, scheme.Minor.EastAsian, scheme.Major.ComplexScript, scheme.Minor.ComplexScript })
        {
            _ = requests.Add((font.Typeface ?? string.Empty, false, false));
        }

        Collect(source.Shapes.Shapes, requests);
        foreach ((string family, bool bold, bool italic) in requests)
        {
            if (family.Length > 0 && fonts.Resolve(new FontRequest(family, bold, italic)).Face is { } face)
            {
                Add(hash, family);
                hash.Append(face.Id.ContentHash);
                Add(hash, FormattableString.Invariant($"{face.Id.FaceIndex} {bold} {italic}"));
            }
        }
    }

    private static void Collect(IEnumerable<Shape> shapes, SortedSet<(string Family, bool Bold, bool Italic)> requests)
    {
        foreach (Shape shape in shapes)
        {
            switch (shape)
            {
                case GroupShape group:
                    Collect(group.Shapes, requests);
                    break;
                case AutoShape { TextBody: { } body }:
                    Collect(body, requests);
                    break;
                case Table table:
                    foreach (TextBody? cell in table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody))
                    {
                        Collect(cell, requests);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private static void Collect(TextBody? body, SortedSet<(string Family, bool Bold, bool Italic)> requests)
    {
        foreach (Run run in body?.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>() ?? [])
        {
            EffectiveRunProperties effective = run.GetEffective();
            foreach (ResolvedTextFont font in new[] { effective.Latin, effective.EastAsian, effective.ComplexScript })
            {
                _ = requests.Add((font.Typeface, effective.Bold, effective.Italic));
            }
        }
    }

    private static void Add(XxHash128 hash, string value)
    {
        // The end mark keeps neighbouring strings apart.
        hash.Append(Encoding.UTF8.GetBytes(value));
        hash.Append([0]);
    }
}
