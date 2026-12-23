// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Maps <c>p:txStyles</c> of a slide master (<c>CT_SlideMasterTextStyles</c>) to its <see cref="SlideMaster.TextStyles"/> and back (spec 11 SR-TXT-141, FR-TXT-111, spec 07 SR-DOM-022): <c>p:titleStyle</c>,
/// <c>p:bodyStyle</c> and <c>p:otherStyle</c>, each with <see cref="ListStyleMapper"/>.
/// </summary>
/// <remarks>
/// A style that the file does not have reads as an empty list style and is not written unless it holds something; the same goes for <c>p:txStyles</c> itself. A style that the file has is
/// written back also when it is empty, so that an edit elsewhere in the part changes nothing here. Unknown attributes, children and <c>p:extLst</c> are kept on the
/// <see cref="MasterTextStyles"/>; a second element of a style is dropped with PS1103.
/// </remarks>
internal static class MasterTextStylesMapper
{
    private const string TitleStyle = "titleStyle";
    private const string BodyStyle = "bodyStyle";
    private const string OtherStyle = "otherStyle";

    /// <summary>Reads the <c>p:txStyles</c> that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="target">The styles, which declare nothing yet.</param>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/> to drop what no mapper reads.</param>
    /// <param name="hyperlinks">The part that is read, for hyperlinks, or <see langword="null"/> to keep them as raw XML.</param>
    /// <param name="images">The part that is read, for picture bullets, or <see langword="null"/> to keep them as raw XML.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    public static void Read(
        PptxReadContext context,
        PptxPartReader reader,
        MasterTextStyles target,
        PreservedXmlRecorder? recorder = null,
        IHyperlinkReadHost? hyperlinks = null,
        IBlipReadHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        var seen = new HashSet<ListStyle>(ReferenceEqualityComparer.Instance);
        ListStyleMapper.ReadElement(context, reader, target, recorder, ReadStyle);

        bool? ReadStyle(TextReadSupport.ParentElement parent)
        {
            if (!string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal))
            {
                return null;
            }

            ListStyle? style = reader.LocalName switch
            {
                TitleStyle => target.Title,
                BodyStyle => target.Body,
                OtherStyle => target.Other,
                _ => null,
            };
            if (style is null)
            {
                if (recorder is null || !string.Equals(reader.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                {
                    return null;
                }

                _ = ExtensionListHandler.Default.Read(context, reader, recorder, parent.Namespace, parent.LocalName, target);
                return false;
            }

            if (!seen.Add(style))
            {
                TextReadSupport.ReportInvalidElement(context, reader, "duplicate");
                return false;
            }

            ListStyleMapper.Read(context, reader, style, recorder, hyperlinks, images);
            return true;
        }
    }

    /// <summary>Tells whether <c>p:txStyles</c> has to be written: it was in the file, or one of its styles or its preserved content is there now.</summary>
    /// <param name="styles">The styles.</param>
    /// <returns><see langword="true"/> when the element is written.</returns>
    internal static bool IsWritten(MasterTextStyles styles)
    {
        return ListStyleMapper.WasRead(styles) || styles.HasPreserved || !styles.Title.IsEmpty || !styles.Body.IsEmpty || !styles.Other.IsEmpty;
    }

    /// <summary>Writes the <c>p:txStyles</c> of a master, unless it has none (<see cref="IsWritten"/>).</summary>
    /// <param name="writer">The part writer, in the content of <c>p:sldMaster</c>.</param>
    /// <param name="source">The styles.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads (<see cref="PageTextStyleMapper.Plan"/>) and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="hyperlinks">The part that is written, for hyperlinks, or <see langword="null"/> to write none.</param>
    /// <param name="images">The part that is written, for picture bullets, or <see langword="null"/> to write none.</param>
    /// <param name="root">The namespaces when the element is the root of the part, as in the round-trip records of a .ppt file; it is then written without styles too.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    public static void Write(
        PptxXmlWriter writer, MasterTextStyles source, PreservedXmlEmitter? emitter = null, IHyperlinkWriteHost? hyperlinks = null, IBlipWriteHost? images = null,
        NamespaceOrder? root = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(source);
        if (root is not null)
        {
            writer.StartRoot(PptxNames.TxStyles, root);
        }
        else if (IsWritten(source))
        {
            writer.StartElement("p", PptxNames.TxStyles);
        }
        else
        {
            return;
        }

        _ = emitter?.WriteAttributes(writer.Writer, source);
        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, source);
        WriteStyle(TitleStyle, source.Title);
        WriteStyle(BodyStyle, source.Body);
        WriteStyle(OtherStyle, source.Other);
        gaps.Finish();
        TextWriteSupport.WriteExtensions(writer, "p", PptxNames.TxStyles, source, emitter, null, PptxNames.PresentationMl);
        writer.EndElement();

        void WriteStyle(string name, ListStyle style)
        {
            if (ListStyleMapper.IsWritten(style))
            {
                gaps.BeforeChild();
                ListStyleMapper.Write(writer, "p", name, style, emitter, hyperlinks, images);
                gaps.ChildWritten();
            }
        }
    }
}
