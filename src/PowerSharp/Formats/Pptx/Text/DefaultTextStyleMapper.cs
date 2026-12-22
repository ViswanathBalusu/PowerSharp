// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Maps <c>p:defaultTextStyle</c> of the presentation part to <see cref="Presentation.DefaultTextStyle"/> and back (spec 11 SR-TXT-143, FR-TXT-112, spec 07 SR-DOM-011) with
/// <see cref="ListStyleMapper"/>. The element is written when it was in the file or the style holds something.
/// </summary>
/// <remarks>
/// The presentation part has no hosts for hyperlinks and images: a link in an <c>a:defRPr</c> and an <c>a:buBlip</c> of the file are kept as raw XML with their relationships, and ones that a
/// caller puts into the model are not written.
/// </remarks>
internal static class DefaultTextStyleMapper
{
    /// <summary>Reads the <c>p:defaultTextStyle</c> that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder? recorder = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ListStyleMapper.Read(context, reader, presentation.DefaultTextStyle, recorder);
    }

    /// <summary>Tells whether the element has to be written.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when it was in the file or the style holds something.</returns>
    public static bool IsWritten(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return ListStyleMapper.IsWritten(presentation.DefaultTextStyle);
    }

    /// <summary>Lists the nodes of the style that can hold preserved content.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The nodes.</returns>
    public static IEnumerable<ModelNode> NodesOf(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return ListStyleMapper.NodesOf(presentation.DefaultTextStyle);
    }

    /// <summary>Writes the element, unless the presentation has none (<see cref="IsWritten"/>).</summary>
    /// <param name="writer">The part writer, in the content of <c>p:presentation</c>.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to drop preserved content.</param>
    public static void Write(PptxXmlWriter writer, Presentation presentation, PreservedXmlEmitter? emitter = null)
    {
        if (IsWritten(presentation))
        {
            ListStyleMapper.Write(writer, "p", PptxNames.DefaultTextStyle, presentation.DefaultTextStyle, emitter);
        }
    }
}
