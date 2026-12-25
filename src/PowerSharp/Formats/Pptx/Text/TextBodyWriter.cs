// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Writes the element that holds the list style of a text body (<c>a:lstStyle</c>) from <paramref name="source"/>: the seam through which the mapper of list styles (T11.04.01)
/// serves <see cref="TextBodyWriter"/>, the counterpart of <see cref="ListStyleElementReader"/>. It writes the element always, as <c>&lt;a:lstStyle/&gt;</c> when the list style
/// declares nothing (SR-TXT-120).
/// </summary>
/// <param name="writer">The part writer, with the text body open and its <c>a:bodyPr</c> written.</param>
/// <param name="emitter">The emitter of the part, or <see langword="null"/> when preserved content is dropped.</param>
/// <param name="prefix">The prefix of the DrawingML namespace.</param>
/// <param name="source">The list style of the body.</param>
internal delegate void ListStyleElementWriter(PptxXmlWriter writer, PreservedXmlEmitter? emitter, string prefix, ListStyle source);

/// <summary>
/// Writes a <see cref="TextBody"/> as <c>p:txBody</c> or <c>a:txBody</c> (<c>CT_TextBody</c>) with its paragraphs and inline items (spec 11 section 5.4, SR-TXT-001, SR-TXT-120 to
/// SR-TXT-131), the inverse of <see cref="TextBodyReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Body.</b> The element is written with the name the caller gives, then <c>a:bodyPr</c> (always, <see cref="BodyPropertiesWriter"/>), <c>a:lstStyle</c> (always, as
/// <c>&lt;a:lstStyle/&gt;</c> when the list style declares nothing, SR-TXT-120) and the paragraphs, of which the model always holds one at least (SR-TXT-121). The list style is
/// written by the <see cref="ListStyleElementWriter"/> that the caller passes (T11.04.01); without one, what <see cref="TextBodyReader"/> kept of it as raw XML is written back, and
/// levels that the model declares are not written.
/// </para>
/// <para>
/// <b>Paragraphs.</b> <c>a:pPr</c> and <c>a:endParaRPr</c> are written when they declare anything, hold preserved content or were present in the source
/// (<see cref="TextBodyReadResult.WasPresent"/>, SR-TXT-122); the same rule applies to the <c>a:rPr</c> of a run, line break and field. The items follow in document order
/// (SR-TXT-131): <c>a:r</c> with <c>a:t</c>, <c>a:br</c>, <c>a:fld</c> with <c>id</c> as an upper-case GUID in braces (SR-TXT-127) and <c>type</c> only when its token is not empty
/// (SR-TXT-128), then its <c>a:rPr</c>, <c>a:pPr</c> and <c>a:t</c> (written when the cached text is not empty or the source had it). A field that has no GUID takes one from the
/// presentation it belongs to; a field outside a presentation is written with the empty GUID.
/// </para>
/// <para>
/// <b>Text.</b> <c>a:t</c> holds the text as it is, white space included, with <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> escaped and without <c>xml:space</c> (SR-TXT-124). An empty
/// text is written as <c>&lt;a:t /&gt;</c>.
/// </para>
/// <para>
/// <b>Math and preserved items.</b> A <see cref="MathItem"/> is written as the <c>a14:m</c> element that was read (SR-TXT-130): through the emitter when there is one, otherwise as
/// its text, which declares the prefixes it uses. A math item whose content was built or replaced has no element to write until the OMML writer of chapter 19 exists, and is left out.
/// A <see cref="PreservedInline"/> is written through the emitter, and dropped without one.
/// </para>
/// <para>
/// <b>Preserved content.</b> Unknown attributes are written on the element that carried them and unknown children in the gaps between the mapped children where they stood
/// (SR-TXT-163, SR-TXT-164). They need an emitter that has planned the payloads of the body (<see cref="Plan"/>) and written the root of the part; without one they are dropped.
/// </para>
/// </remarks>
internal static class TextBodyWriter
{
    private const string TextName = "t";

    // The part name that the canonical hash writes under; nothing is reported for it.
    private const string CanonicalPartName = "/canonical.xml";

    private static readonly PptxAttributeOrder s_fieldOrder = new("id", "type");

    /// <summary>Plans every payload of the body for the emitter: those of its nodes and those that its math and preserved items hold.</summary>
    /// <param name="emitter">The emitter of the part, whose root is not written yet.</param>
    /// <param name="source">The body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="emitter"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public static void Plan(PreservedXmlEmitter emitter, TextBody source)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(source);
        _ = emitter.Plan(source);
        _ = emitter.Plan(source.Properties);
        PlanListStyle(emitter, source.ListStyle);
        foreach (Paragraph paragraph in source.Paragraphs)
        {
            _ = emitter.Plan(paragraph);
            PlanParagraphProperties(emitter, paragraph.Properties);
            _ = emitter.Plan(paragraph.EndProperties);
            foreach (InlineItem item in paragraph.Items)
            {
                _ = emitter.Plan(item);
                switch (item)
                {
                    case Run run:
                        _ = emitter.Plan(run.Properties);
                        break;
                    case LineBreak lineBreak:
                        _ = emitter.Plan(lineBreak.Properties);
                        break;
                    case TextField field:
                        _ = emitter.Plan(field.Properties);
                        if (field.ParagraphProperties is { } properties)
                        {
                            PlanParagraphProperties(emitter, properties);
                        }

                        break;
                    case MathItem math:
                        if (math.Xml is not { } xml)
                        {
                            MathWriter.Plan(emitter, math.Content);
                        }
                        else if (!emitter.IsCanonical)
                        {
                            _ = emitter.Plan(xml);
                        }

                        break;
                    case PreservedInline preserved:
                        _ = emitter.Plan(preserved.Payload);
                        break;
                    default:
                        break;
                }
            }
        }
    }

    /// <summary>Registers the namespaces that the hyperlinks of the run properties of the body use on the root of the part (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="source">The body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, TextBody source)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(source);
        RegisterListStyle(namespaces, source.ListStyle);
        foreach (Paragraph paragraph in source.Paragraphs)
        {
            RegisterPictureBullet(namespaces, paragraph.Properties);
            RegisterDefaultRunProperties(namespaces, paragraph.Properties);
            RunPropertiesWriter.RegisterNamespaces(namespaces, paragraph.EndProperties);
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run:
                        RunPropertiesWriter.RegisterNamespaces(namespaces, run.Properties);
                        break;
                    case LineBreak lineBreak:
                        RunPropertiesWriter.RegisterNamespaces(namespaces, lineBreak.Properties);
                        break;
                    case TextField field:
                        RunPropertiesWriter.RegisterNamespaces(namespaces, field.Properties);
                        if (field.ParagraphProperties is { } properties)
                        {
                            RegisterPictureBullet(namespaces, properties);
                            RegisterDefaultRunProperties(namespaces, properties);
                        }

                        break;
                    case MathItem { Xml: null } math:
                        MathWriter.RegisterNamespaces(namespaces, math.Content);
                        break;
                    default:
                        break;
                }
            }
        }
    }

    /// <summary>Writes the body as a child of the element that the writer has open.</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="scope">The operation, which receives the diagnostics of the paragraph properties.</param>
    /// <param name="partName">The name of the part, for the diagnostics.</param>
    /// <param name="elementPrefix">The prefix of the body element: <c>p</c> for <c>p:txBody</c>, the DrawingML prefix for <c>a:txBody</c>.</param>
    /// <param name="source">The body.</param>
    /// <param name="hyperlinkHost">The part that is written, where the relationships of the hyperlinks are added.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads of the body (<see cref="Plan"/>) and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="details">What <see cref="TextBodyReader.Read"/> gave besides the body, or <see langword="null"/> for a body that was not read.</param>
    /// <param name="listStyle">The writer of <c>a:lstStyle</c>, or <see langword="null"/> to write back what the reader kept of it.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="elementName">The local name of the body element.</param>
    /// <param name="imageHost">The part that is written, where the relationships of the images of picture bullets are added, or <see langword="null"/> to write no picture bullet.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="emitter"/>, <paramref name="details"/>, <paramref name="listStyle"/> and <paramref name="imageHost"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The emitter has not written its root, or a payload was not planned.</exception>
    public static void Write(
        PptxXmlWriter writer,
        OperationScope scope,
        string partName,
        string elementPrefix,
        TextBody source,
        IHyperlinkWriteHost hyperlinkHost,
        PreservedXmlEmitter? emitter = null,
        TextBodyReadResult? details = null,
        ListStyleElementWriter? listStyle = null,
        string prefix = DrawingColorWriter.DefaultPrefix,
        string elementName = "txBody",
        IBlipWriteHost? imageHost = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(elementPrefix);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(hyperlinkHost);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(elementName);

        var context = new WriteContext(writer, scope, partName, hyperlinkHost, emitter, details ?? TextBodyReadResult.None, prefix, imageHost);
        writer.StartElement(elementPrefix, elementName);
        _ = emitter?.WriteAttributes(writer.Writer, source);
        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, source);
        gaps.Ahead();
        BodyPropertiesWriter.Write(writer, source.Properties, emitter, prefix: prefix);
        if (listStyle is not null)
        {
            listStyle(writer, emitter, prefix, source.ListStyle);
        }
        else
        {
            WritePreservedListStyle(writer, emitter, prefix, source.ListStyle);
        }

        foreach (Paragraph paragraph in source.Paragraphs)
        {
            gaps.BeforeChild();
            WriteParagraph(context, paragraph);
            gaps.ChildWritten();
        }

        gaps.Finish();
        writer.EndElement();
    }

    /// <summary>Tells whether paragraph properties declare anything, or hold preserved content that the emitter writes.</summary>
    /// <param name="source">The properties.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> when preserved content is dropped.</param>
    /// <returns><see langword="true"/> when <see cref="ParagraphPropertiesWriter.Write"/> has something to write.</returns>
    internal static bool HasContent(ParagraphProperties source, PreservedXmlEmitter? emitter)
    {
        return source.Level is not null
            || source.MarginLeft is not null
            || source.MarginRight is not null
            || source.Indent is not null
            || source.Alignment is not null
            || source.DefaultTabSize is not null
            || source.RightToLeft is not null
            || source.EastAsianLineBreak is not null
            || source.LatinLineBreak is not null
            || source.HangingPunctuation is not null
            || source.FontAlignment is not null
            || source.LineSpacing is not null
            || source.SpaceBefore is not null
            || source.SpaceAfter is not null
            || source.BulletColor is not null
            || source.BulletSize is not null
            || source.BulletFont is not null
            || source.Bullet is not null
            || source.TabStops is not null
            || (source.DefaultRunPropertiesOrNull is { } run && (ListStyleMapper.WasRead(run) || RunPropertiesWriter.HasContent(run, emitter)))
            || (emitter is not null && source.HasPreserved);
    }

    private static void PlanParagraphProperties(PreservedXmlEmitter emitter, ParagraphProperties properties)
    {
        _ = emitter.Plan(properties);
        if (properties.DefaultRunPropertiesOrNull is { } run)
        {
            _ = emitter.Plan(run);
        }
    }

    /// <summary>Plans the payloads of a list style and its levels, before the root of the part is written.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="listStyle">The list style.</param>
    internal static void PlanListStyle(PreservedXmlEmitter emitter, ListStyle listStyle)
    {
        _ = emitter.Plan(listStyle);
        if (listStyle.DefaultLevel is { } defaultLevel)
        {
            PlanParagraphProperties(emitter, defaultLevel);
        }

        for (int level = 0; level < 9; level++)
        {
            if (listStyle.GetLevel(level) is { } properties)
            {
                PlanParagraphProperties(emitter, properties);
            }
        }
    }

    /// <summary>Registers the namespaces that the links and picture bullets of a list style use on the root of the part (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="listStyle">The list style.</param>
    internal static void RegisterListStyle(NamespaceOrder namespaces, ListStyle listStyle)
    {
        if (listStyle.DefaultLevel is { } defaultLevel)
        {
            RegisterPictureBullet(namespaces, defaultLevel);
            RegisterDefaultRunProperties(namespaces, defaultLevel);
        }

        for (int level = 0; level < 9; level++)
        {
            if (listStyle.GetLevel(level) is { } properties)
            {
                RegisterPictureBullet(namespaces, properties);
                RegisterDefaultRunProperties(namespaces, properties);
            }
        }
    }

    private static void RegisterDefaultRunProperties(NamespaceOrder namespaces, ParagraphProperties properties)
    {
        if (properties.DefaultRunPropertiesOrNull is { } run)
        {
            RunPropertiesWriter.RegisterNamespaces(namespaces, run);
        }
    }

    // A picture bullet that the PPTX reader did not read is written as a:buBlip with an r:embed, which needs the relationships prefix on the root.
    private static void RegisterPictureBullet(NamespaceOrder namespaces, ParagraphProperties properties)
    {
        if (properties.Bullet is Bullet.Picture)
        {
            _ = namespaces.UseKnown("r");
        }
    }

    // a:lstStyle without a mapper: its attributes and what the reader kept of its children, which all sit in front of its first child.
    private static void WritePreservedListStyle(PptxXmlWriter writer, PreservedXmlEmitter? emitter, string prefix, ListStyle source)
    {
        writer.StartElement(prefix, "lstStyle");
        _ = emitter?.WriteAttributes(writer.Writer, source);
        new TextWriteSupport.ChildGaps(writer, emitter, source).Finish();
        writer.EndElement();
    }

    private static void WriteParagraph(WriteContext context, Paragraph paragraph)
    {
        PptxXmlWriter writer = context.Writer;
        PreservedXmlEmitter? emitter = context.Emitter;
        writer.StartElement(context.Prefix, "p");
        _ = emitter?.WriteAttributes(writer.Writer, paragraph);

        // The mc:AlternateContent blocks whose selected branch the items came from are written once (SR-TXT-165).
        var alternates = TextPreservation.ParagraphAlternateWrite.Prepare(paragraph, emitter, context.Scope, context.PartName);
        var gaps = new TextWriteSupport.ChildGaps(
            writer, emitter, paragraph, alternates is null ? null : payload => alternates.WritePayload(writer, payload, item => WriteItem(context, item)));
        gaps.Ahead(alternates is null ? null : alternates.Handles);
        if (context.Details.WasPresent(paragraph.Properties) || HasContent(paragraph.Properties, emitter))
        {
            ParagraphPropertiesWriter.Write(writer, context.Scope, context.PartName, "pPr", paragraph.Properties, emitter, context.DefaultRunProperties, prefix: context.Prefix, images: context.ImageHost);
        }

        foreach (InlineItem item in paragraph.Items)
        {
            gaps.BeforeChild();
            if (alternates?.IsSkipped(item) != true)
            {
                WriteItem(context, item);
            }

            // Every item counts, also one that is not written, so that the preserved content behind it keeps its place.
            gaps.ChildWritten();
        }

        gaps.Finish();
        WriteRunProperties(context, "endParaRPr", paragraph.EndProperties, gaps: null);
        writer.EndElement();
    }

    /// <summary>
    /// Computes the canonical hash of inline items (SHA-256 over their serialization with the prefix <c>a</c>, every optional element written, preserved content left out except the
    /// element of a math or preserved item, and the relationships of hyperlinks named by their targets), which tells whether the items that a markup-compatibility block produced
    /// changed since they were read (<see cref="TextPreservation"/>, SR-TXT-165).
    /// </summary>
    /// <param name="items">The items, in order.</param>
    /// <returns>The hash.</returns>
    internal static ImmutableArray<byte> CanonicalHash(IReadOnlyList<InlineItem> items)
    {
        var present = new HashSet<ModelNode>(ReferenceEqualityComparer.Instance);
        foreach (InlineItem item in items)
        {
            switch (item)
            {
                case Run run:
                    _ = present.Add(run.Properties);
                    break;
                case LineBreak lineBreak:
                    _ = present.Add(lineBreak.Properties);
                    break;
                case TextField field:
                    _ = present.Add(field);
                    _ = present.Add(field.Properties);
                    break;
                default:
                    break;
            }
        }

        var details = new TextBodyReadResult(present, new Dictionary<RunProperties, RunPropertiesReadResult>(ReferenceEqualityComparer.Instance));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, CanonicalPartName))
        {
            var namespaces = new NamespaceOrder(DrawingColorWriter.DefaultPrefix, PptxNames.DrawingMl);
            _ = namespaces.UseKnown("r");
            _ = namespaces.UseKnown("ahyp");
            writer.StartRoot("p", namespaces);
            var context = new WriteContext(writer, scope, CanonicalPartName, CanonicalHyperlinkHost.Instance, null, details, DrawingColorWriter.DefaultPrefix, CanonicalImageHost.Instance);
            foreach (InlineItem item in items)
            {
                switch (item)
                {
                    case PreservedInline preserved:
                        writer.Writer.WriteRaw(preserved.Payload.Text ?? string.Empty);
                        break;
                    default:
                        WriteItem(context, item);
                        break;
                }

                writer.Writer.WriteRaw("\n");
            }

            writer.EndElement();
            writer.Complete();
        }

        return [.. SHA256.HashData(stream.ToArray())];
    }

    private static void WriteItem(WriteContext context, InlineItem item)
    {
        switch (item)
        {
            case Run run:
                WriteRun(context, run);
                break;
            case LineBreak lineBreak:
                WriteLineBreak(context, lineBreak);
                break;
            case TextField field:
                WriteField(context, field);
                break;
            case MathItem math:
                WriteMath(context, math);
                break;
            case PreservedInline preserved when context.Emitter is { IsLinearMath: true } && MathShapeWrapperReader.IsMathElement(preserved.Payload):
                // Math that could not be read has no linear text, and the fallback must not hold the element.
                break;
            case PreservedInline preserved:
                _ = context.Emitter?.WritePayload(context.Writer.Writer, preserved.Payload);
                break;
            default:
                break;
        }
    }

    private static void WriteRun(WriteContext context, Run run)
    {
        PptxXmlWriter writer = context.Writer;
        writer.StartElement(context.Prefix, "r");
        _ = context.Emitter?.WriteAttributes(writer.Writer, run);
        var gaps = new TextWriteSupport.ChildGaps(writer, context.Emitter, run);
        WriteRunProperties(context, "rPr", run.Properties, gaps);
        gaps.BeforeChild();
        WriteText(context, run.Text);
        gaps.ChildWritten();
        gaps.Finish();
        writer.EndElement();
    }

    private static void WriteLineBreak(WriteContext context, LineBreak lineBreak)
    {
        PptxXmlWriter writer = context.Writer;
        writer.StartElement(context.Prefix, "br");
        _ = context.Emitter?.WriteAttributes(writer.Writer, lineBreak);
        var gaps = new TextWriteSupport.ChildGaps(writer, context.Emitter, lineBreak);
        WriteRunProperties(context, "rPr", lineBreak.Properties, gaps);
        gaps.Finish();
        writer.EndElement();
    }

    private static void WriteField(WriteContext context, TextField field)
    {
        PptxXmlWriter writer = context.Writer;
        writer.StartElement(context.Prefix, "fld", s_fieldOrder);
        writer.WriteGuid("id", field.Id);
        if (field.Type.Token.Length > 0)
        {
            writer.WriteAttribute("type", field.Type.Token);
        }

        _ = context.Emitter?.WriteAttributes(writer.Writer, field);
        var gaps = new TextWriteSupport.ChildGaps(writer, context.Emitter, field);
        WriteRunProperties(context, "rPr", field.Properties, gaps);
        if (field.ParagraphProperties is { } properties)
        {
            gaps.BeforeChild();
            ParagraphPropertiesWriter.Write(writer, context.Scope, context.PartName, "pPr", properties, context.Emitter, context.DefaultRunProperties, prefix: context.Prefix, images: context.ImageHost);
            gaps.ChildWritten();
        }

        string text = context.Emitter?.FieldText?.Invoke(field) ?? field.CachedText;
        if (text.Length > 0 || context.Details.WasPresent(field))
        {
            gaps.BeforeChild();
            WriteText(context, text);
            gaps.ChildWritten();
        }

        gaps.Finish();
        writer.EndElement();
    }

    // The a14:m element as read, while nothing in it changed: through the emitter, which declares on the root what its text needs, or as its text, which declares the prefixes of its names itself.
    // An equation that was built or edited is written from the model (SR-MTH-008).
    private static void WriteMath(WriteContext context, MathItem math)
    {
        if (context.Emitter is { IsLinearMath: true })
        {
            WriteLinearMath(context, math);
            return;
        }

        if (math.Xml is not { } xml)
        {
            MathWriter.WriteItem(context.CreateMathContext(), math.Content);
            return;
        }

        if (context.Emitter is { } emitter)
        {
            if (emitter.IsCanonical)
            {
                Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
                _ = SHA256.HashData(xml.AsciiText.IsEmpty ? Encoding.UTF8.GetBytes(xml.Text!) : xml.AsciiText.Span, hash);
                context.Writer.Writer.WriteElementString("m", Convert.ToHexString(hash));
                return;
            }

            _ = emitter.WritePayload(context.Writer.Writer, xml);
        }
        else if (xml.Text is { } text)
        {
            context.Writer.Writer.WriteRaw(text);
        }
    }

    // The equation as a run of UnicodeMath with the formatting of its first run, for the fallback of a shape with math (SR-MTH-007).
    private static void WriteLinearMath(WriteContext context, MathItem math)
    {
        string text = UnicodeMathWriter.Write(math.Content).ReplaceLineEndings(" ");
        if (text.Length == 0)
        {
            return;
        }

        PptxXmlWriter writer = context.Writer;
        writer.StartElement(context.Prefix, "r");
        if (MathShapeWrapperWriter.FindFormatting(math.Content) is { } formatting)
        {
            _ = RunPropertiesWriter.Write(writer, "rPr", formatting, context.HyperlinkHost, prefix: context.Prefix, images: context.ImageHost);
        }

        WriteText(context, text);
        writer.EndElement();
    }

    // a:rPr or a:endParaRPr: written when the properties declare anything, hold preserved content or were present in the source (SR-TXT-122).
    private static void WriteRunProperties(WriteContext context, string elementName, RunProperties properties, TextWriteSupport.ChildGaps? gaps)
    {
        if (!context.Details.WasPresent(properties) && !RunPropertiesWriter.HasContent(properties, context.Emitter))
        {
            return;
        }

        gaps?.BeforeChild();
        _ = RunPropertiesWriter.Write(
            context.Writer,
            elementName,
            properties,
            context.HyperlinkHost,
            context.Emitter,
            context.Details.HyperlinkExtensionsOf(properties),
            prefix: context.Prefix,
            images: context.ImageHost);
        gaps?.ChildWritten();
    }

    // a:t with the text as it is (SR-TXT-124): the framework writer escapes &, < and >, and nothing asks for xml:space.
    private static void WriteText(WriteContext context, string text)
    {
        PptxXmlWriter writer = context.Writer;
        writer.StartElement(context.Prefix, TextName);
        if (text.Length > 0)
        {
            writer.WriteText(text);
        }

        writer.EndElement();
    }

    // The hyperlink host of the canonical hash: a relationship is named by its target, which is what the hash has to tell apart; nothing is added to a part.
    internal sealed class CanonicalHyperlinkHost : IHyperlinkWriteHost
    {
        /// <summary>Starts the names of objects of the model, which mean nothing in another presentation.</summary>
        public const string ObjectPrefix = "o:";

        private static readonly ConditionalWeakTable<object, StrongBox<uint>> s_ids = new();
        private static int s_next;

        public static CanonicalHyperlinkHost Instance { get; } = new();

        public string AddExternalRelationship(string target)
        {
            return string.Concat("x:", target);
        }

        public string? AddSlideRelationship(Slide slide)
        {
            return NameOf(slide);
        }

        public uint? GetCustomShowId(CustomShow show)
        {
            return IdOf(show);
        }

        public string AddAudioRelationship(HyperlinkSound sound)
        {
            return NameOf(sound);
        }

        // A name for an object of the model, the same for as long as the object lives.
        private static string NameOf(object target)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{ObjectPrefix}{IdOf(target)}");
        }

        private static uint IdOf(object target)
        {
            return s_ids.GetValue(target, static _ => new StrongBox<uint>((uint)Interlocked.Increment(ref s_next))).Value;
        }
    }

    // The image host of the canonical hash: an image is named by its content, which is what the hash has to tell apart; nothing is added to a part.
    private sealed class CanonicalImageHost : IBlipWriteHost
    {
        public static CanonicalImageHost Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return string.Concat("i:", image.Id.ToString());
        }

        public string AddLinkRelationship(Uri link)
        {
            return string.Concat("l:", link.OriginalString);
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return id;
        }
    }

    // What the writers of one body share.
    private sealed class WriteContext
    {
        public WriteContext(
            PptxXmlWriter writer,
            OperationScope scope,
            string partName,
            IHyperlinkWriteHost hyperlinkHost,
            PreservedXmlEmitter? emitter,
            TextBodyReadResult details,
            string prefix,
            IBlipWriteHost? imageHost)
        {
            Writer = writer;
            Scope = scope;
            PartName = partName;
            HyperlinkHost = hyperlinkHost;
            Emitter = emitter;
            Details = details;
            Prefix = prefix;
            ImageHost = imageHost;
            DefaultRunProperties = RunPropertiesWriter.CreateElementWriter(hyperlinkHost, images: imageHost);
        }

        public PptxXmlWriter Writer { get; }

        public OperationScope Scope { get; }

        public string PartName { get; }

        public IHyperlinkWriteHost HyperlinkHost { get; }

        public PreservedXmlEmitter? Emitter { get; }

        public TextBodyReadResult Details { get; }

        public string Prefix { get; }

        public IBlipWriteHost? ImageHost { get; }

        public RunPropertiesElementWriter DefaultRunProperties { get; }

        public MathWriteContext CreateMathContext()
        {
            return new MathWriteContext(Writer, HyperlinkHost, Emitter, Prefix, ImageHost, Details.HyperlinkExtensionsOf);
        }
    }
}
