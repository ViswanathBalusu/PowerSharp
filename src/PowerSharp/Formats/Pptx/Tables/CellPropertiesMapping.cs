// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>The attributes of <c>a:tcPr</c> whose presence <see cref="CellPropertiesReadDetails.DeclaredAttributes"/> records.</summary>
[Flags]
internal enum CellPropertyAttributes
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><c>marL</c>.</summary>
    MarginLeft = 1,

    /// <summary><c>marR</c>.</summary>
    MarginRight = 2,

    /// <summary><c>marT</c>.</summary>
    MarginTop = 4,

    /// <summary><c>marB</c>.</summary>
    MarginBottom = 8,

    /// <summary><c>vert</c>.</summary>
    Vertical = 16,

    /// <summary><c>anchor</c>.</summary>
    Anchor = 32,

    /// <summary><c>anchorCtr</c>.</summary>
    AnchorCenter = 64,

    /// <summary><c>horzOverflow</c>.</summary>
    HorizontalOverflow = 128,
}

/// <summary>
/// What the <c>a:tcPr</c> of a cell held that its <see cref="CellFormat"/> cannot: that the element was there, what the line, fill and 3D mappers keep beside their records, the order
/// of the two extension lists, and which payloads of the format belong to <c>a:cell3D</c>. <see cref="CellPropertiesMapping"/> keeps one per format that was read.
/// </summary>
internal sealed class CellPropertiesReadDetails
{
    private readonly LineProperties?[] _readBorders = new LineProperties?[CellPropertiesMapping.BorderCount];
    private readonly LineReadDetails?[] _borderDetails = new LineReadDetails?[CellPropertiesMapping.BorderCount];

    /// <summary>Gets the attributes that the file had with a value, so that one at its default is written back (SR-TBL-023).</summary>
    public CellPropertyAttributes DeclaredAttributes { get; internal set; }

    /// <summary>Gets the fill as it was read, or <see langword="null"/> when the element had none that the model holds.</summary>
    public Fill? ReadFill { get; private set; }

    /// <summary>Gets what the fill mapper kept beside the fill, or <see langword="null"/>.</summary>
    public FillReadDetails? Fill { get; private set; }

    /// <summary>Gets the 3D format as it was read, or <see langword="null"/>.</summary>
    public Cell3D? ReadCell3D { get; internal set; }

    /// <summary>Gets what the 3D mapper kept beside the bevel and the light rig, or <see langword="null"/>.</summary>
    public ThreeDReadDetails? ThreeD { get; internal set; }

    /// <summary>Gets the payloads of the format that stood on or in <c>a:cell3D</c>; their anchors count the children of that element.</summary>
    public ImmutableArray<PreservedPayload> Cell3DContent { get; internal set; } = [];

    /// <summary>Gets the order of the extensions of <c>a:cell3D</c>, or <see langword="null"/> when it had no list.</summary>
    public ExtensionListLayout? Cell3DExtensions { get; internal set; }

    /// <summary>Gets the order of the extensions of <c>a:tcPr</c>, or <see langword="null"/> when it had no list.</summary>
    public ExtensionListLayout? Extensions { get; internal set; }

    /// <summary>Gets a border as it was read.</summary>
    /// <param name="index">The position of the border in schema order.</param>
    /// <returns>The line, or <see langword="null"/> when the element did not have it.</returns>
    public LineProperties? GetReadBorder(int index)
    {
        return _readBorders[index];
    }

    /// <summary>Gets what the line mapper kept beside a border.</summary>
    /// <param name="index">The position of the border in schema order.</param>
    /// <returns>The details, or <see langword="null"/> when the element did not have the border.</returns>
    public LineReadDetails? GetBorderDetails(int index)
    {
        return _borderDetails[index];
    }

    internal void SetFill(FillReadResult result)
    {
        ReadFill = result.Fill;
        Fill = result.Details;
    }

    internal void SetBorder(int index, LineReadResult result)
    {
        _readBorders[index] = result.Line;
        _borderDetails[index] = result.Details;
    }

    /// <summary>Tells whether a payload of the format belongs to <c>a:cell3D</c> and not to <c>a:tcPr</c> itself.</summary>
    /// <param name="payload">A payload of the format.</param>
    /// <returns><see langword="true"/> for a payload of <see cref="Cell3DContent"/>, at whatever anchor it is now.</returns>
    internal bool IsCell3DContent(PreservedPayload payload)
    {
        foreach (PreservedPayload candidate in Cell3DContent)
        {
            if (candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Maps <c>a:tcPr</c> (<c>CT_TableCellProperties</c>, ECMA-376-1:2016 §21.1.3.17) to and from a <see cref="CellFormat"/> (spec 13 section 5.2, SR-TBL-020 to SR-TBL-023, T13.01.05):
/// the margins, the text direction, the anchor and the overflow from the attributes, and the six borders, <c>a:cell3D</c> and the fill from the children, with the line, fill and 3D
/// mappers of chapter 10.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> is called with the reader on the start tag of <c>a:tcPr</c> and returns with the reader on its end tag, or on its start tag when it is empty. The
/// children are taken by name in any order, once each. An attribute is declared when the file has it, also when it holds the default of the schema; a margin may be negative, as
/// <c>ST_Coordinate32</c> allows; a token of <c>vert</c>, <c>anchor</c> or <c>horzOverflow</c> that the schema does not list is kept with PS1103 (SR-TXT-167); a value that cannot be
/// parsed reads as undeclared, with the diagnostic of the value reader.
/// </para>
/// <para>
/// <b>Group fill.</b> The schema allows <c>a:grpFill</c> in a cell, but a cell has no group to take a fill from and <see cref="CellFormat.Fill"/> refuses it (FR-TBL-045). The element is
/// kept verbatim, PS0410 is reported, as for a fill that a line cannot have, and the fill stays undeclared, so the cell shows the fill of its table style. The element is written back
/// until a fill is set.
/// </para>
/// <para>
/// <b>Preserved content.</b> Unknown attributes, children (among them <c>a:headers</c>) and extensions go to <see cref="ModelNode.Preserved"/> of the format through the recorder. A second
/// occurrence of a border, of <c>a:cell3D</c> or of the fill choice, which the schema does not allow, is kept there too, and goes back only while the value that was read in its place is
/// unchanged. What <c>a:cell3D</c> holds that <see cref="Cell3D"/> cannot, its extension list above all, is kept on the same node; <see cref="CellPropertiesReadDetails.Cell3DContent"/>
/// tells it apart. Because the payloads are on the node, a copy of the cell into another part has the relationships in them rewritten like those of every other payload.
/// </para>
/// <para>
/// <b>Details.</b> That the file had the element, and what the mappers keep beside their immutable records, live as long as the format (a weak table keyed by it), so the writer needs
/// only the format. A format made in memory or copied has none.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the declared attributes and children in the order of the schema, and nothing for a format that declares nothing, unless the file had the
/// element: an empty <c>a:tcPr</c> that was read is written again (SR-TBL-023). An attribute that holds the
/// default of the schema is written only when the file had it. The relationships of a picture fill are made by the <see cref="IBlipWriteHost"/> of the part that is written, so an
/// identifier of the part that was read is never copied. An <c>mc:AlternateContent</c> block
/// whose selected branch was read into the model is not written beside the content that came from it; PS2112 is reported for the branches that are lost.
/// </para>
/// </remarks>
internal static class CellPropertiesMapping
{
    /// <summary>The local name of the element.</summary>
    internal const string ElementName = "tcPr";

    /// <summary>The number of borders of a cell.</summary>
    internal const int BorderCount = 6;

    private const string A = PptxNames.DrawingMl;
    private const string Cell3DName = "cell3D";
    private const string BevelName = "bevel";
    private const string GroupFillName = "grpFill";
    private const string SolidFillName = "solidFill";
    private const string MaterialName = "prstMaterial";

    private static readonly PptxAttributeOrder s_cellOrder = new("marL", "marR", "marT", "marB", "vert", "anchor", "anchorCtr", "horzOverflow");
    private static readonly PptxAttributeOrder s_cell3DOrder = new(MaterialName);

    // The borders in the order of the schema.
    private static readonly string[] s_borderNames = ["lnL", "lnR", "lnT", "lnB", "lnTlToBr", "lnBlToTr"];

    private static readonly Func<string, string, bool> s_isKnownAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "marL" or "marR" or "marT" or "marB" or "vert" or "anchor" or "anchorCtr" or "horzOverflow";

    private static readonly Func<string, string, bool> s_isKnownCell3DAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && name is MaterialName;

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The details of the formats that were read. An entry lives as long as its format.
    private static readonly ConditionalWeakTable<CellFormat, CellPropertiesReadDetails> s_details = [];

    /// <summary>Gives a copy of a format what the read of the original kept beside it, so that the copy is written like the original.</summary>
    /// <param name="source">The original.</param>
    /// <param name="copy">The copy.</param>
    public static void CopyDetails(CellFormat source, CellFormat copy)
    {
        if (s_details.TryGetValue(source, out CellPropertiesReadDetails? details))
        {
            s_details.AddOrUpdate(copy, details);
        }
    }

    /// <summary>Gets what the file had that the format cannot hold.</summary>
    /// <param name="format">The format.</param>
    /// <param name="details">The details, or <see langword="null"/> when the cell had no <c>a:tcPr</c> or was not read from a file.</param>
    /// <returns><see langword="true"/> when the file had an <c>a:tcPr</c> for the cell.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is <see langword="null"/>.</exception>
    public static bool TryGetDetails(CellFormat format, [NotNullWhen(true)] out CellPropertiesReadDetails? details)
    {
        ArgumentNullException.ThrowIfNull(format);
        return s_details.TryGetValue(format, out details);
    }

    // ---- reading --------------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads the <c>a:tcPr</c> element that the reader is on into the format of a cell (SR-TBL-020 to SR-TBL-022).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="target">The format that receives the declared values.</param>
    /// <param name="blipHost">The part that holds the element, for the images of a picture fill.</param>
    /// <param name="recorder">The recorder of the part, which keeps on <paramref name="target"/> what no mapper reads, or <see langword="null"/> to drop it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/>, <paramref name="target"/> or <paramref name="blipHost"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, CellFormat target, IBlipReadHost blipHost, PreservedXmlRecorder? recorder = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(blipHost);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a:tcPr.", nameof(reader));
        }

        var part = new KeptImageReadHost(blipHost);
        var details = new CellPropertiesReadDetails();
        s_details.AddOrUpdate(target, details);
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        details.DeclaredAttributes = ReadAttributes(context, reader, target);

        var tracker = new TextReadSupport.ChildTracker();
        using PreservedXmlRecorder.FrameScope frame = recorder is null ? default : recorder.Enter(target, tracker.Map);
        _ = recorder?.RecordUnknownAttributes(s_isKnownAttribute);
        if (isEmpty)
        {
            return;
        }

        var parent = new TextReadSupport.ParentElement(A, ElementName);
        bool fillSeen = false;
        int index = 0;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            bool mapped = false;
            bool handled = false;
            if (FillReader.IsFillChoice(reader))
            {
                if (!fillSeen)
                {
                    fillSeen = true;
                    handled = TryReadFill(context, reader, target, part, details, out mapped);
                }
            }
            else if (TextReadSupport.IsDrawingMl(reader))
            {
                int border = Array.IndexOf(s_borderNames, reader.LocalName);
                if (border >= 0 && details.GetReadBorder(border) is null)
                {
                    LineReadResult line = LineReader.Read(context, reader, part);
                    details.SetBorder(border, line);
                    SetBorder(target, border, line.Line);
                    handled = mapped = true;
                }
                else if (details.ReadCell3D is null && TextReadSupport.IsDrawingMl(reader, Cell3DName))
                {
                    ReadCell3D(context, reader, target, part, recorder, details);
                    handled = mapped = true;
                }
                else if (recorder is not null && details.Extensions is null && TextReadSupport.IsDrawingMl(reader, PptxNames.ExtLst))
                {
                    details.Extensions = ExtensionListHandler.Default.Read(context, reader, recorder, A, ElementName, target);
                    handled = true;
                }
            }

            if (!handled)
            {
                TextReadSupport.Preserve(recorder, reader, parent, index);
            }

            if (mapped)
            {
                tracker.Add(index);
            }

            TextReadSupport.FinishChild(reader, childDepth);
            index++;
        }

        part.RecordFor(target);
    }

    private static CellPropertyAttributes ReadAttributes(PptxReadContext context, PptxPartReader reader, CellFormat target)
    {
        var values = new PptxValueReader(context, reader);
        target.LoadMargins(ReadMargin(values, "marL"), ReadMargin(values, "marT"), ReadMargin(values, "marR"), ReadMargin(values, "marB"));
        if (TextReadSupport.ReadToken(context, reader, "vert") is { } vert)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "vert", TextTokens.VerticalText, vert);
            target.SetVerticalToken(vert);
        }

        if (TextReadSupport.ReadToken(context, reader, "anchor") is { } anchor)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "anchor", TextTokens.Anchor, anchor);
            target.SetAnchorToken(anchor);
        }

        if (values.TryReadBoolean("anchorCtr", out bool anchorCenter))
        {
            target.AnchorCenter = anchorCenter;
        }

        if (TextReadSupport.ReadToken(context, reader, "horzOverflow") is { } overflow)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "horzOverflow", TextTokens.HorizontalOverflow, overflow);
            target.SetHorizontalOverflowToken(overflow);
        }

        return (target.MarginLeft is null ? 0 : CellPropertyAttributes.MarginLeft)
            | (target.MarginRight is null ? 0 : CellPropertyAttributes.MarginRight)
            | (target.MarginTop is null ? 0 : CellPropertyAttributes.MarginTop)
            | (target.MarginBottom is null ? 0 : CellPropertyAttributes.MarginBottom)
            | (target.Vertical is null ? 0 : CellPropertyAttributes.Vertical)
            | (target.Anchor is null ? 0 : CellPropertyAttributes.Anchor)
            | (target.AnchorCenter is null ? 0 : CellPropertyAttributes.AnchorCenter)
            | (target.HorizontalOverflow is null ? 0 : CellPropertyAttributes.HorizontalOverflow);
    }

    private static Length? ReadMargin(PptxValueReader values, string attribute)
    {
        return values.TryReadCoordinate(attribute, CoordinateType.Coordinate32, out Length value) ? value : null;
    }

    // Reads the fill choice that the reader is on. False, before anything was read, for one that the model cannot hold: the caller keeps the element.
    private static bool TryReadFill(PptxReadContext context, PptxPartReader reader, CellFormat target, IBlipReadHost blipHost, CellPropertiesReadDetails details, out bool mapped)
    {
        mapped = false;
        if (TextReadSupport.IsDrawingMl(reader, GroupFillName) || (TextReadSupport.IsDrawingMl(reader, SolidFillName) && reader.IsEmptyElement))
        {
            // A group fill has no group to come from (FR-TBL-045), and a solid fill without a color is not a SolidFill.
            context.Scope.Diagnostics.Report(s_invalidValue, reader.CurrentLocation(), default, "tcPr:fill");
            return false;
        }

        FillReadResult result = FillReader.Read(context, reader, blipHost);
        details.SetFill(result);
        target.Fill = result.Fill;
        mapped = result.Fill is not null;
        return true;
    }

    // CT_Cell3D: prstMaterial; a:bevel, a:lightRig, a:extLst (SR-TBL-022).
    private static void ReadCell3D(PptxReadContext context, PptxPartReader reader, CellFormat target, IBlipReadHost blipHost, PreservedXmlRecorder? recorder, CellPropertiesReadDetails details)
    {
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        PresetMaterial? material = null;
        string? rawMaterial = null;
        if (reader.GetAttribute(MaterialName) is { Length: > 0 } token)
        {
            material = PresetMaterialTokens.GetPresetMaterial(token.AsSpan());
            if (material == PresetMaterial.Unknown)
            {
                rawMaterial = token;
                FillReader.ReportUnknownToken(context, reader, MaterialName);
            }
        }

        Bevel3D? bevel = null;
        LightRig3D? lightRig = null;
        var threeD = new ThreeDReadDetails.Builder { Host = blipHost };
        int start = target.PreservedOrNull?.Count ?? 0;
        var tracker = new TextReadSupport.ChildTracker();
        using (recorder is null ? default : recorder.Enter(target, tracker.Map))
        {
            _ = recorder?.RecordUnknownAttributes(s_isKnownCell3DAttribute);
            var values = new PptxValueReader(context, reader);
            var parent = new TextReadSupport.ParentElement(A, Cell3DName);
            int index = 0;
            while (!isEmpty && FillReader.NextChild(reader, depth))
            {
                int childDepth = reader.Depth;
                if (bevel is null && TextReadSupport.IsDrawingMl(reader, BevelName))
                {
                    bevel = ThreeDReader.ReadBevel(context, reader, values, threeD);
                    tracker.Add(index);
                }
                else if (lightRig is null && TextReadSupport.IsDrawingMl(reader, ThreeDReader.LightRigName))
                {
                    lightRig = ThreeDReader.ReadLightRig(context, reader, values, threeD);
                    tracker.Add(index);
                }
                else if (recorder is not null && details.Cell3DExtensions is null && TextReadSupport.IsDrawingMl(reader, PptxNames.ExtLst))
                {
                    details.Cell3DExtensions = ExtensionListHandler.Default.Read(context, reader, recorder, A, Cell3DName, target);
                }
                else
                {
                    TextReadSupport.Preserve(recorder, reader, parent, index);
                }

                TextReadSupport.FinishChild(reader, childDepth);
                index++;
            }
        }

        details.Cell3DContent = TakeFrom(target.PreservedOrNull, start);
        details.ThreeD = threeD.Build();
        details.ReadCell3D = new Cell3D(bevel, lightRig, material, rawMaterial);
        target.Cell3D = details.ReadCell3D;
    }

    private static ImmutableArray<PreservedPayload> TakeFrom(PreservedContent? content, int start)
    {
        if (content is null || content.Count <= start)
        {
            return [];
        }

        ImmutableArray<PreservedPayload>.Builder builder = ImmutableArray.CreateBuilder<PreservedPayload>(content.Count - start);
        for (int i = start; i < content.Count; i++)
        {
            builder.Add(content[i]);
        }

        return builder.MoveToImmutable();
    }

    // ---- writing --------------------------------------------------------------------------------------------------------------------------

    /// <summary>Registers on the root of the part the namespaces that <see cref="Write"/> uses for a format (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="format">The format, or <see langword="null"/> for a cell without one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, CellFormat? format)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        if (format is null)
        {
            return;
        }

        _ = s_details.TryGetValue(format, out CellPropertiesReadDetails? details);
        _ = namespaces.UseKnown(DrawingColorWriter.DefaultPrefix);
        for (int i = 0; i < BorderCount; i++)
        {
            LineWriter.RegisterNamespaces(namespaces, GetBorder(format, i), details?.GetBorderDetails(i));
        }

        FillWriter.RegisterNamespaces(namespaces, format.Fill, details?.Fill);
    }

    /// <summary>Writes the format of a cell as <c>a:tcPr</c> (SR-TBL-020 to SR-TBL-023).</summary>
    /// <param name="writer">The part writer, inside <c>a:tc</c> behind its <c>a:txBody</c>.</param>
    /// <param name="format">The format, or <see langword="null"/> for a cell without one (<see cref="TableCell.FormatOrNull"/>).</param>
    /// <param name="blipHost">The part that is written, where the image relationships of a picture fill are made.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads of <paramref name="format"/> and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <returns><see langword="true"/> when the element was written; <see langword="false"/> when the format declares nothing and the file had no <c>a:tcPr</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="blipHost"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static bool Write(
        PptxXmlWriter writer,
        CellFormat? format,
        IBlipWriteHost blipHost,
        PreservedXmlEmitter? emitter = null,
        string prefix = DrawingColorWriter.DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(blipHost);
        ArgumentNullException.ThrowIfNull(prefix);
        if (format is null)
        {
            return false;
        }

        _ = s_details.TryGetValue(format, out CellPropertiesReadDetails? details);
        if (details is null && format.IsEmpty)
        {
            return false;
        }

        writer.StartElement(prefix, ElementName, s_cellOrder);
        WriteAttributes(writer, format, details?.DeclaredAttributes ?? CellPropertyAttributes.None);
        _ = emitter?.WriteAttributes(writer.Writer, format, payload => details is null || !details.IsCell3DContent(payload));

        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, format, payload => IsLeftOut(writer, format, details, payload));
        for (int i = 0; i < BorderCount; i++)
        {
            if (GetBorder(format, i) is { } border)
            {
                gaps.BeforeChild();
                _ = LineWriter.Write(writer, border, details?.GetBorderDetails(i), prefix, s_borderNames[i], blipHost);
                gaps.ChildWritten();
            }
        }

        if (format.Cell3D is { } cell3D)
        {
            gaps.BeforeChild();
            WriteCell3D(writer, format, cell3D, details, blipHost, emitter, prefix);
            gaps.ChildWritten();
        }

        if (format.Fill is { } fill)
        {
            gaps.BeforeChild();
            _ = FillWriter.Write(writer, fill, blipHost, details?.Fill, prefix);
            gaps.ChildWritten();
        }

        gaps.Finish();
        WriteExtensions(writer, format, details, emitter, prefix, inCell3D: false);
        writer.EndElement();
        return true;
    }

    private static void WriteAttributes(PptxXmlWriter writer, CellFormat format, CellPropertyAttributes read)
    {
        WriteMargin(writer, "marL", format.MarginLeft, read.HasFlag(CellPropertyAttributes.MarginLeft) ? null : CellFormat.DefaultHorizontalMargin);
        WriteMargin(writer, "marR", format.MarginRight, read.HasFlag(CellPropertyAttributes.MarginRight) ? null : CellFormat.DefaultHorizontalMargin);
        WriteMargin(writer, "marT", format.MarginTop, read.HasFlag(CellPropertyAttributes.MarginTop) ? null : CellFormat.DefaultVerticalMargin);
        WriteMargin(writer, "marB", format.MarginBottom, read.HasFlag(CellPropertyAttributes.MarginBottom) ? null : CellFormat.DefaultVerticalMargin);
        if (format.Vertical != CellFormat.DefaultVertical || read.HasFlag(CellPropertyAttributes.Vertical))
        {
            TextWriteSupport.WriteToken(writer, "vert", TextTokens.VerticalText, format.Vertical, format.VerticalRawToken);
        }

        if (format.Anchor != CellFormat.DefaultAnchor || read.HasFlag(CellPropertyAttributes.Anchor))
        {
            TextWriteSupport.WriteToken(writer, "anchor", TextTokens.Anchor, format.Anchor, format.AnchorRawToken);
        }

        if (format.AnchorCenter is { } anchorCenter)
        {
            writer.WriteBoolean("anchorCtr", anchorCenter, read.HasFlag(CellPropertyAttributes.AnchorCenter) ? null : CellFormat.DefaultAnchorCenter);
        }

        if (format.HorizontalOverflow != CellFormat.DefaultHorizontalOverflow || read.HasFlag(CellPropertyAttributes.HorizontalOverflow))
        {
            TextWriteSupport.WriteToken(writer, "horzOverflow", TextTokens.HorizontalOverflow, format.HorizontalOverflow, format.HorizontalOverflowRawToken);
        }
    }

    private static void WriteMargin(PptxXmlWriter writer, string attribute, Length? margin, Length? omitWhen)
    {
        if (margin is { } value)
        {
            writer.WriteCoordinate(attribute, value, CoordinateType.Coordinate32, omitWhen);
        }
    }

    private static void WriteCell3D(PptxXmlWriter writer, CellFormat format, Cell3D cell3D, CellPropertiesReadDetails? details, IBlipWriteHost blipHost, PreservedXmlEmitter? emitter, string prefix)
    {
        ThreeDReadDetails threeD = (details?.ThreeD ?? ThreeDReadDetails.Empty).Bind(blipHost);
        writer.StartElement(prefix, Cell3DName, s_cell3DOrder);
        if (cell3D.Material is { } material
            && ((uint)material < (uint)PresetMaterialTokens.Count ? PresetMaterialTokens.GetToken(material) : cell3D.RawMaterialToken) is { } token)
        {
            writer.WriteAttribute(MaterialName, token);
        }

        _ = emitter?.WriteAttributes(writer.Writer, format, payload => details is not null && details.IsCell3DContent(payload));
        var gaps = new TextWriteSupport.ChildGaps(
            writer,
            emitter,
            format,
            payload => details is null || !details.IsCell3DContent(payload) || IsReadAlternateContent(writer, payload) || IsStaleCell3DRepeat(cell3D, details, payload));
        if (cell3D.Bevel is { } bevel)
        {
            gaps.BeforeChild();
            ThreeDWriter.WriteBevel(writer, BevelName, bevel, threeD, prefix);
            gaps.ChildWritten();
        }
        else if (details?.ReadCell3D is not { Bevel: null })
        {
            // The schema requires a:bevel; only a file that left it out gets it back without.
            writer.StartElement(prefix, BevelName);
            writer.EndElement();
        }

        if (cell3D.LightRig is { } lightRig)
        {
            gaps.BeforeChild();
            ThreeDWriter.WriteLightRig(writer, lightRig, threeD, prefix);
            gaps.ChildWritten();
        }

        gaps.Finish();
        WriteExtensions(writer, format, details, emitter, prefix, inCell3D: true);
        writer.EndElement();
    }

    private static void WriteExtensions(PptxXmlWriter writer, CellFormat format, CellPropertiesReadDetails? details, PreservedXmlEmitter? emitter, string prefix, bool inCell3D)
    {
        if (emitter is null || format.PreservedOrNull is not { } content)
        {
            return;
        }

        var extensions = new List<PreservedPayload>();
        foreach (PreservedPayload payload in content)
        {
            if (payload.Kind == PreservedKind.Extension && (details is not null && details.IsCell3DContent(payload)) == inCell3D)
            {
                extensions.Add(payload);
            }
        }

        _ = ExtensionListHandler.Default.Write(
            writer,
            prefix,
            A,
            inCell3D ? Cell3DName : ElementName,
            format,
            extensions,
            inCell3D ? details?.Cell3DExtensions : details?.Extensions,
            emitter.WritePreserved);
    }

    // Whether a payload in a gap between the children of a:tcPr is not written there: it belongs to a:cell3D, its content is in the model, or it repeats a child whose value has changed since.
    private static bool IsLeftOut(PptxXmlWriter writer, CellFormat format, CellPropertiesReadDetails? details, PreservedPayload payload)
    {
        if (details is not null && details.IsCell3DContent(payload))
        {
            return true;
        }

        if (IsReadAlternateContent(writer, payload))
        {
            return true;
        }

        if (!IsDrawingMlElement(payload))
        {
            return false;
        }

        int border = Array.IndexOf(s_borderNames, payload.LocalName);
        if (border >= 0)
        {
            return !Equals(GetBorder(format, border), details?.GetReadBorder(border));
        }

        return payload.LocalName switch
        {
            Cell3DName => !Equals(format.Cell3D, details?.ReadCell3D),
            "noFill" or SolidFillName or "gradFill" or "blipFill" or "pattFill" or GroupFillName => !Equals(format.Fill, details?.ReadFill),
            _ => false,
        };
    }

    private static bool IsStaleCell3DRepeat(Cell3D cell3D, CellPropertiesReadDetails details, PreservedPayload payload)
    {
        return IsDrawingMlElement(payload) && payload.LocalName switch
        {
            BevelName => !Equals(cell3D.Bevel, details.ReadCell3D?.Bevel),
            ThreeDReader.LightRigName => !Equals(cell3D.LightRig, details.ReadCell3D?.LightRig),
            _ => false,
        };
    }

    private static bool IsDrawingMlElement(PreservedPayload payload)
    {
        return payload is { Kind: PreservedKind.Element, NamespaceUri: { } namespaceUri }
            && string.Equals(Packaging.Namespaces.OoxmlNamespaces.ToTransitional(namespaceUri), A, StringComparison.Ordinal);
    }

    // A block whose selected branch had elements: they were read as children, into the model or into payloads of their own, and are written from there.
    private static bool IsReadAlternateContent(PptxXmlWriter writer, PreservedPayload payload)
    {
        return IsReadAlternateContent(writer, payload, ElementName);
    }

    /// <summary>
    /// Tells whether a payload is an <c>mc:AlternateContent</c> block whose selected branch was read, which the writer leaves out, and reports PS2112 for the branches that are lost with it.
    /// </summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="element">The local name of the DrawingML element that holds the block, for the diagnostic, which is reported once for the element in a part.</param>
    /// <returns><see langword="true"/> when the content of the block is written from the model and from payloads of its own.</returns>
    internal static bool IsReadAlternateContent(PptxXmlWriter writer, PreservedPayload payload, string element)
    {
        if (payload is not { Kind: PreservedKind.AlternateContent, Text: { } text, Mce.SelectedChoice: { } selected } || TextPreservation.CountBranchElements(text, selected) == 0)
        {
            return false;
        }

        writer.Scope.Diagnostics.Report(DiagnosticDescriptors.AlternateContentFallbackDropped, new DiagnosticLocation(PartName: writer.PartName), deduplicationKey: "PS2112:a:" + element);
        return true;
    }

    // ---- the borders by position ------------------------------------------------------------------------------------------------------------

    private static LineProperties? GetBorder(CellFormat format, int index)
    {
        return index switch
        {
            0 => format.BorderLeft,
            1 => format.BorderRight,
            2 => format.BorderTop,
            3 => format.BorderBottom,
            4 => format.BorderDiagonalDown,
            _ => format.BorderDiagonalUp,
        };
    }

    // As the file declares it: the public setters also write the other side of a shared edge, which reading must not do.
    private static void SetBorder(CellFormat format, int index, LineProperties line)
    {
        switch (index)
        {
            case 0:
                format.SetDeclaredBorder(CellEdge.Left, line);
                break;
            case 1:
                format.SetDeclaredBorder(CellEdge.Right, line);
                break;
            case 2:
                format.SetDeclaredBorder(CellEdge.Top, line);
                break;
            case 3:
                format.SetDeclaredBorder(CellEdge.Bottom, line);
                break;
            case 4:
                format.BorderDiagonalDown = line;
                break;
            default:
                format.BorderDiagonalUp = line;
                break;
        }
    }
}
