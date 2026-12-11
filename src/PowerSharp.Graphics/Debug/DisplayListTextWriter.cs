// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Writes the canonical text form of a display list (PSDL text, version 1; docs/formats/psdl-text.md, spec 03 section 9, FR-DLS-090,
/// FR-DLS-091): the text of snapshot files, golden files and diffs of scene construction.
/// </summary>
/// <remarks>
/// <para>
/// <b>One text per structure.</b> Two display lists that are structurally equal give identical text. Every <see cref="float"/> is rounded
/// to a multiple of 1/4096 and written as the shortest decimal that reads back as the same multiple (<c>-0</c> is <c>0</c>), with integer
/// arithmetic only; resources are defined on the line before their first use under names numbered per kind in the order of definition
/// (<c>path1</c>, <c>paint1</c>, <c>img1</c>, ...), so lists that differ only in the numeric values of their resource IDs, or in the order
/// the builder was called, give the same text. Information about how the list was produced (command bounds, element bounds, the count of
/// dropped commands, resources that no command reaches) is not part of the text. The text never contains a hash code, an address, a file path or a
/// timestamp, and does not depend on the culture, the platform or the runtime version.
/// </para>
/// <para>
/// <b>Output.</b> The text is UTF-8 on the wire without a byte order mark: lines end with <c>\n</c> and the last line ends with a line break.
/// The overloads that take a destination write in chunks at the end of a line, so a large list is not built as one string; the writer does
/// not close or flush the destination. A call does not change the list and keeps no state, so any number of threads may write the same list.
/// </para>
/// <para>
/// <b>Not yet written.</b> The text of a paint, layer clause or command whose type does not exist yet (the synthetic bold and oblique of a glyph run,
/// structure tags and link targets) is written when its type lands; until then a list that
/// uses one of them cannot be written and the call throws <see cref="NotSupportedException"/>.
/// </para>
/// </remarks>
public static class DisplayListTextWriter
{
    /// <summary>Gets the canonical text of a display list.</summary>
    /// <param name="list">The display list.</param>
    /// <returns>The text, ending with a line break.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet (see the remarks).</exception>
    /// <exception cref="InvalidOperationException">The list holds an entry that cannot be written, such as an image table entry that is not an image.</exception>
    public static string ToText(DisplayList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        using PsdlTextSink sink = new();
        new PsdlTextEmitter(list, sink).Write();
        return sink.ToString();
    }

    /// <summary>Writes the canonical text of a display list to a text writer.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="writer">The destination; it is not flushed or closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> or <paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet (see the remarks of the type).</exception>
    /// <exception cref="InvalidOperationException">The list holds an entry that cannot be written.</exception>
    public static void Write(DisplayList list, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(writer);
        using PsdlTextSink sink = new(writer);
        new PsdlTextEmitter(list, sink).Write();
    }

    /// <summary>Writes the canonical text of a display list to a buffer writer of characters.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="writer">The destination.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> or <paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet (see the remarks of the type).</exception>
    /// <exception cref="InvalidOperationException">The list holds an entry that cannot be written.</exception>
    public static void Write(DisplayList list, IBufferWriter<char> writer)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(writer);
        using PsdlTextSink sink = new(writer);
        new PsdlTextEmitter(list, sink).Write();
    }
}
