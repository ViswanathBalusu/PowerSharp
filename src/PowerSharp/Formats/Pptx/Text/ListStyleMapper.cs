// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Maps a <c>CT_TextListStyle</c> element to a <see cref="ListStyle"/> and back (spec 11 SR-TXT-140, FR-TXT-110, FR-TXT-114): <c>a:lstStyle</c> of a text body, and with other names the
/// styles of a slide master, a notes master and the presentation (<see cref="MasterTextStylesMapper"/>, <see cref="NotesStyleMapper"/>, <see cref="DefaultTextStyleMapper"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Levels.</b> <c>a:defPPr</c> is the default level and <c>a:lvl1pPr</c> to <c>a:lvl9pPr</c> are the levels 0 to 8, each with the paragraph mapping of spec 11 section 5.2. A level is there in
/// the model exactly when its element is in the file, so an empty one is written back. A second element of a level is dropped with PS1103. The levels are written in schema order.
/// </para>
/// <para>
/// <b>Preservation.</b> Unknown attributes and children stay on the list style between the levels where they stood, and <c>a:extLst</c> goes to the extension list of the style; they need a
/// recorder. What the model has no place for (that an element that declares nothing was in the file, and the extensions of the hyperlinks of an <c>a:defRPr</c>) is kept beside the nodes
/// for their life, so that an edit elsewhere in the part changes nothing here.
/// </para>
/// <para>
/// <b>Hosts.</b> The hyperlinks of an <c>a:defRPr</c> and the pictures of bullets need the relationships of the part. Without a hyperlink host a link is kept as raw XML on the run properties and a
/// link of the model is not written; without an image host the same holds for <c>a:buBlip</c>.
/// </para>
/// </remarks>
internal static class ListStyleMapper
{
    private const string DefaultLevel = "defPPr";
    private const string ExtensionList = "extLst";
    private const int LevelCount = 9;

    private static readonly string[] s_levels = ["lvl1pPr", "lvl2pPr", "lvl3pPr", "lvl4pPr", "lvl5pPr", "lvl6pPr", "lvl7pPr", "lvl8pPr", "lvl9pPr"];

    // The nodes whose element was in the file, with the hyperlink extensions of run properties. The key lives as long as the node does.
    private static readonly ConditionalWeakTable<ModelNode, ReadState> s_read = [];

    /// <summary>Gives the reader of <c>a:lstStyle</c> for <see cref="TextBodyReader"/>.</summary>
    /// <param name="hyperlinks">The part that is read, for the hyperlinks of <c>a:defRPr</c>, or <see langword="null"/>.</param>
    /// <param name="images">The part that is read, for the images of picture bullets, or <see langword="null"/>.</param>
    /// <returns>The reader.</returns>
    public static ListStyleElementReader CreateReader(IHyperlinkReadHost? hyperlinks, IBlipReadHost? images)
    {
        return (context, reader, recorder, target) => Read(context, reader, target, recorder, hyperlinks, images);
    }

    /// <summary>Gives the writer of <c>a:lstStyle</c> for <see cref="TextBodyWriter"/>, which writes the element always (SR-TXT-120).</summary>
    /// <param name="hyperlinks">The part that is written, for the hyperlinks of <c>a:defRPr</c>, or <see langword="null"/>.</param>
    /// <param name="images">The part that is written, for the images of picture bullets, or <see langword="null"/>.</param>
    /// <returns>The writer.</returns>
    public static ListStyleElementWriter CreateWriter(IHyperlinkWriteHost? hyperlinks, IBlipWriteHost? images)
    {
        return (writer, emitter, prefix, source) => Write(writer, prefix, "lstStyle", source, emitter, hyperlinks, images, prefix);
    }

    /// <summary>Reads the list style element that the reader is on, whatever its name.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="target">The list style, which declares nothing yet.</param>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/> to drop what no mapper reads.</param>
    /// <param name="hyperlinks">The part that is read, for the hyperlinks of <c>a:defRPr</c>, or <see langword="null"/> to keep them as raw XML.</param>
    /// <param name="images">The part that is read, for the images of picture bullets, or <see langword="null"/> to keep <c>a:buBlip</c> as raw XML.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static void Read(
        PptxReadContext context,
        PptxPartReader reader,
        ListStyle target,
        PreservedXmlRecorder? recorder = null,
        IHyperlinkReadHost? hyperlinks = null,
        IBlipReadHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        RunPropertiesElementReader readRun = (runContext, runReader, runRecorder, properties) =>
            MarkRead(properties, RunPropertiesReader.ReadOrKeepLinks(runContext, runReader, properties, hyperlinks, runRecorder, images));
        int seen = 0;
        ReadElement(context, reader, target, recorder, ReadLevel);

        bool? ReadLevel(TextReadSupport.ParentElement parent)
        {
            if (!TextReadSupport.IsDrawingMl(reader))
            {
                return null;
            }

            if (recorder is not null && string.Equals(reader.LocalName, ExtensionList, StringComparison.Ordinal))
            {
                _ = ExtensionListHandler.Default.Read(context, reader, recorder, parent.Namespace, parent.LocalName, target);
                return false;
            }

            int level = string.Equals(reader.LocalName, DefaultLevel, StringComparison.Ordinal) ? LevelCount : Array.IndexOf(s_levels, reader.LocalName);
            if (level < 0)
            {
                return null;
            }

            if ((seen & (1 << level)) != 0)
            {
                TextReadSupport.ReportInvalidElement(context, reader, "duplicate");
                return false;
            }

            seen |= 1 << level;
            ParagraphProperties properties = level == LevelCount ? target.GetOrCreateDefaultLevel() : target.GetOrCreateLevel(level);
            ParagraphPropertiesReader.Read(context, reader, properties, recorder, readRun, images);
            return true;
        }
    }

    /// <summary>Writes a list style as an element of a given name, empty when it declares nothing.</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="elementPrefix">The prefix of the element.</param>
    /// <param name="elementName">The local name of the element.</param>
    /// <param name="source">The list style.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads of the style (<see cref="TextBodyWriter.PlanListStyle"/>) and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="hyperlinks">The part that is written, for the hyperlinks of <c>a:defRPr</c>, or <see langword="null"/> to write none.</param>
    /// <param name="images">The part that is written, for the images of picture bullets, or <see langword="null"/> to write none.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="elementPrefix"/>, <paramref name="elementName"/>, <paramref name="source"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The emitter has not written its root, or a payload was not planned.</exception>
    public static void Write(
        PptxXmlWriter writer,
        string elementPrefix,
        string elementName,
        ListStyle source,
        PreservedXmlEmitter? emitter = null,
        IHyperlinkWriteHost? hyperlinks = null,
        IBlipWriteHost? images = null,
        string prefix = DrawingColorWriter.DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(elementPrefix);
        ArgumentNullException.ThrowIfNull(elementName);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(prefix);
        writer.StartElement(elementPrefix, elementName);
        _ = emitter?.WriteAttributes(writer.Writer, source);
        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, source);
        if (source.DefaultLevel is { } defaultLevel)
        {
            WriteLevel(DefaultLevel, defaultLevel);
        }

        for (int level = 0; level < LevelCount; level++)
        {
            if (source.GetLevel(level) is { } properties)
            {
                WriteLevel(s_levels[level], properties);
            }
        }

        gaps.Finish();
        TextWriteSupport.WriteExtensions(writer, prefix, elementName, source, emitter, null);
        writer.EndElement();

        void WriteLevel(string name, ParagraphProperties properties)
        {
            gaps.BeforeChild();
            ParagraphPropertiesWriter.Write(writer, writer.Scope, writer.PartName, name, properties, emitter, WriteRun, prefix: prefix, images: images);
            gaps.ChildWritten();
        }

        bool WriteRun(PptxXmlWriter runWriter, PreservedXmlEmitter? runEmitter, string runPrefix, string runName, RunProperties properties)
        {
            _ = s_read.TryGetValue(properties, out ReadState? read);
            return RunPropertiesWriter.WriteOrSkipLinks(
                runWriter,
                runName,
                properties,
                hyperlinks,
                runEmitter,
                read?.HyperlinkExtensions ?? default,
                omitWhenEmpty: read is null,
                prefix: runPrefix,
                images: images);
        }
    }

    /// <summary>Tells whether the element of a list style that may be left out has to be written: it was in the file, or it holds something now (SR-TXT-141).</summary>
    /// <param name="style">The list style.</param>
    /// <returns><see langword="true"/> when the element is written.</returns>
    internal static bool IsWritten(ListStyle style)
    {
        return WasRead(style) || !style.IsEmpty;
    }

    /// <summary>Remembers that the element of a node was in the file.</summary>
    /// <param name="node">The node.</param>
    /// <param name="hyperlinkExtensions">The extensions of the hyperlinks of run properties that the model does not hold.</param>
    internal static void MarkRead(ModelNode node, RunPropertiesReadResult hyperlinkExtensions = default)
    {
        s_read.AddOrUpdate(node, new ReadState(hyperlinkExtensions));
    }

    /// <summary>Forgets that the element of a node was in the file, for content that is read to be used elsewhere.</summary>
    /// <param name="node">The node.</param>
    internal static void ForgetRead(ModelNode node)
    {
        _ = s_read.Remove(node);
    }

    /// <summary>Tells whether the element of a node was in the file.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when <see cref="MarkRead"/> was called for it.</returns>
    internal static bool WasRead(ModelNode node)
    {
        return s_read.TryGetValue(node, out _);
    }

    /// <summary>Gets the extensions of the hyperlinks of run properties of a list style that the model does not hold.</summary>
    /// <param name="properties">The run properties.</param>
    /// <returns>The extensions, or <see langword="default"/>.</returns>
    internal static RunPropertiesReadResult GetHyperlinkExtensions(RunProperties properties)
    {
        return s_read.TryGetValue(properties, out ReadState? read) ? read.HyperlinkExtensions : default;
    }

    /// <summary>Copies what is remembered about a node to its clone.</summary>
    /// <param name="source">The node.</param>
    /// <param name="clone">The clone.</param>
    internal static void CopyReadState(ModelNode source, ModelNode clone)
    {
        if (s_read.TryGetValue(source, out ReadState? read))
        {
            s_read.AddOrUpdate(clone, read);
        }
    }

    /// <summary>Lists the nodes of a list style that can hold preserved content: the style, its levels and their default run properties.</summary>
    /// <param name="style">The list style.</param>
    /// <returns>The nodes.</returns>
    internal static IEnumerable<ModelNode> NodesOf(ListStyle style)
    {
        yield return style;
        for (int level = -1; level < LevelCount; level++)
        {
            if ((level < 0 ? style.DefaultLevel : style.GetLevel(level)) is { } properties)
            {
                yield return properties;
                if (properties.DefaultRunPropertiesOrNull is { } run)
                {
                    yield return run;
                }
            }
        }
    }

    /// <summary>
    /// Reads the element that the reader is on, all of whose attributes are unknown, child by child: a child that <paramref name="readChild"/> maps counts for the anchors, one that it does not
    /// know is preserved between the mapped children where it stood.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="target">The node that keeps what is not mapped.</param>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/>.</param>
    /// <param name="readChild">Reads the child that the reader is on: <see langword="true"/> when it was mapped, <see langword="false"/> when it was dealt with otherwise, <see langword="null"/> to preserve it.</param>
    internal static void ReadElement(
        PptxReadContext context, PptxPartReader reader, ModelNode target, PreservedXmlRecorder? recorder, Func<TextReadSupport.ParentElement, bool?> readChild)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a text style element.", nameof(reader));
        }

        MarkRead(target);
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);

        var tracker = new TextReadSupport.ChildTracker();
        using PreservedXmlRecorder.FrameScope frame = recorder is null ? default : recorder.Enter(target, tracker.Map);
        _ = recorder?.RecordUnknownAttributes(static (_, _) => false);
        int index = 0;
        while (!isEmpty && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            switch (readChild(parent))
            {
                case true:
                    tracker.Add(index);
                    break;
                case null:
                    TextReadSupport.Preserve(recorder, reader, parent, index);
                    break;
                default:
                    break;
            }

            TextReadSupport.FinishChild(reader, childDepth);
            index++;
        }
    }

    private sealed record ReadState(RunPropertiesReadResult HyperlinkExtensions);
}
