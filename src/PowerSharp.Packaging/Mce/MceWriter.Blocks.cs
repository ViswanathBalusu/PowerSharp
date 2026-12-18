// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Mce;

/// <summary>Writing <c>mc:AlternateContent</c> blocks and new extension content (FR-PKG-281 to FR-PKG-285).</summary>
public sealed partial class MceWriter
{
    /// <summary>
    /// Writes a block whose model content did not change as it was read: the text of the record, unchanged (FR-PKG-281, SR-PPTX-041).
    /// </summary>
    /// <param name="writer">The writer, positioned where the block goes.</param>
    /// <param name="record">The block as the reader delivered it.</param>
    /// <exception cref="ArgumentNullException">An argument or <see cref="AlternateContentRecord.RawXml"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The text is not parsed or changed, so the output is byte-identical to <see cref="AlternateContentRecord.RawXml"/>. The format writer
    /// does not write the content that the reader also delivered on its own from inside the block; the text holds it.
    /// </remarks>
    public static void WriteAlternateContent(XmlWriter writer, AlternateContentRecord record)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(record.RawXml);
        writer.WriteRaw(record.RawXml);
    }

    /// <summary>
    /// Writes a block whose model content changed (FR-PKG-282, FR-PKG-283): the new content in the selected <c>mc:Choice</c>, with the same
    /// <c>Requires</c> and attributes, and the other branches as <paramref name="policy"/> says; or, when the content came from the
    /// <c>mc:Fallback</c>, the new content alone, without the block.
    /// </summary>
    /// <param name="writer">The writer, positioned where the block goes.</param>
    /// <param name="record">The block as the reader delivered it.</param>
    /// <param name="policy">
    /// What happens to the <c>mc:Fallback</c> and the other <c>mc:Choice</c> elements when the content of a <c>mc:Choice</c> was rewritten;
    /// it does not apply when the content came from the <c>mc:Fallback</c>.
    /// </param>
    /// <param name="writeContent">Writes the new content of the selected branch into the writer it is given, positioned in that branch.</param>
    /// <param name="writeFallback">
    /// Writes the <c>mc:Fallback</c> content again; needed for <see cref="AlternateContentWritePolicy.Regenerate"/> and called only when the
    /// block has a <c>mc:Fallback</c>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="record"/> or <paramref name="writeContent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The text of <paramref name="record"/> is not an <c>mc:AlternateContent</c> element, or it has no branch that
    /// <see cref="AlternateContentRecord.SelectedChoice"/> names; <paramref name="policy"/> is not a defined value; or the policy is
    /// <see cref="AlternateContentWritePolicy.Regenerate"/> and <paramref name="writeFallback"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// A branch that is dropped is reported with PS0654, once for each, whatever the policy. A record whose
    /// <see cref="AlternateContentRecord.SelectedChoice"/> is -2 had no branch selected, so no model content came from it: it is written
    /// as <see cref="WriteAlternateContent(XmlWriter, AlternateContentRecord)"/> writes it and the callbacks are not called.
    /// </para>
    /// <para>
    /// Everything of the block that is kept is written as read, in its order: the attributes of the block and of the branch elements
    /// (those of <c>mc:Choice</c> included, so <c>Requires</c> stays), the declarations on them, and the text between the branches. The
    /// writer leaves out a declaration that repeats one in scope in the part. A branch kept by <see cref="AlternateContentWritePolicy.Keep"/>
    /// is written from the text of the record, not from the model.
    /// </para>
    /// </remarks>
    public void WriteEditedAlternateContent(
        XmlWriter writer,
        AlternateContentRecord record,
        AlternateContentWritePolicy policy,
        Action<XmlWriter> writeContent,
        Action<XmlWriter>? writeFallback = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(record.RawXml);
        ArgumentNullException.ThrowIfNull(writeContent);
        if (policy is not (AlternateContentWritePolicy.Regenerate or AlternateContentWritePolicy.Keep or AlternateContentWritePolicy.Drop))
        {
            throw new ArgumentException("The policy is not a defined value.", nameof(policy));
        }

        int selected = record.SelectedChoice;
        if (selected < -2)
        {
            throw new ArgumentException("The selected choice is not an index, -1 or -2.", nameof(record));
        }

        Layout layout = Scan(record);
        if (selected == -2)
        {
            writer.WriteRaw(record.RawXml);
            return;
        }

        if (selected >= layout.Choices || (selected == -1 && layout.Fallbacks == 0))
        {
            throw new ArgumentException("The block has no branch that the selected choice names.", nameof(record));
        }

        if (selected >= 0 && policy == AlternateContentWritePolicy.Regenerate && writeFallback is null)
        {
            throw new ArgumentException("The Regenerate policy needs a callback that writes the fallback.", nameof(writeFallback));
        }

        int block = ++_editedBlocks;
        if (selected == -1)
        {
            // The content came from the fallback: the choices describe content that is no longer there, and the block goes with them.
            for (int choice = 0; choice < layout.Choices; choice++)
            {
                ReportDropped(block, choice);
            }

            writeContent(writer);
            return;
        }

        WriteChoiceEdited(writer, record.RawXml, selected, policy, writeContent, writeFallback, block);
    }

    /// <summary>
    /// Writes new content in an extension namespace inside <c>mc:AlternateContent</c>: a <c>mc:Choice</c> that requires the extension's
    /// prefix and, when the owning chapter specifies one, a <c>mc:Fallback</c> (FR-PKG-285).
    /// </summary>
    /// <param name="writer">The writer, positioned where the block goes.</param>
    /// <param name="requiresPrefix">The prefix of the extension namespace, which <c>Requires</c> names and the choice declares.</param>
    /// <param name="namespaceUri">The extension namespace.</param>
    /// <param name="writeChoiceContent">Writes the extension content into the <c>mc:Choice</c>.</param>
    /// <param name="writeFallbackContent">Writes the content of the <c>mc:Fallback</c>, or <see langword="null"/> for a block without one.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="writeFallbackContent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="requiresPrefix"/> is not a prefix, or <paramref name="namespaceUri"/> is empty.</exception>
    /// <remarks>
    /// The prefix is declared on the <c>mc:Choice</c> unless the root or another ancestor declares it for the same namespace. Call
    /// <see cref="RequireMceNamespace"/> before the root when the part has such blocks, so that <c>mc</c> is declared once on the root.
    /// </remarks>
    public static void WriteNewAlternateContent(
        XmlWriter writer,
        string requiresPrefix,
        string namespaceUri,
        Action<XmlWriter> writeChoiceContent,
        Action<XmlWriter>? writeFallbackContent = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(requiresPrefix);
        ArgumentException.ThrowIfNullOrEmpty(namespaceUri);
        ArgumentNullException.ThrowIfNull(writeChoiceContent);
        if (!IsNcName(requiresPrefix) || requiresPrefix is XmlPrefix or XmlnsPrefix)
        {
            throw new ArgumentException("Requires names a prefix of the extension namespace.", nameof(requiresPrefix));
        }

        writer.WriteStartElement(MceNamespace.ConventionalPrefix, MceNamespace.AlternateContent, MceNamespace.Uri);
        writer.WriteStartElement(MceNamespace.ConventionalPrefix, MceNamespace.Choice, MceNamespace.Uri);
        writer.WriteAttributeString(XmlnsPrefix, requiresPrefix, XmlnsUri, namespaceUri);
        writer.WriteAttributeString(MceNamespace.Requires, requiresPrefix);
        writeChoiceContent(writer);
        writer.WriteFullEndElement();
        if (writeFallbackContent is not null)
        {
            writer.WriteStartElement(MceNamespace.ConventionalPrefix, MceNamespace.Fallback, MceNamespace.Uri);
            writeFallbackContent(writer);
            writer.WriteFullEndElement();
        }

        writer.WriteFullEndElement();
    }

    /// <summary>
    /// Writes new content in an extension namespace that the root's <c>mc:Ignorable</c> lists, without a wrapper (FR-PKG-285).
    /// </summary>
    /// <param name="writer">The writer, positioned where the content goes.</param>
    /// <param name="namespaceUri">The extension namespace of the content, which must have been given to <see cref="UseIgnorable"/>.</param>
    /// <param name="writeContent">Writes the content.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The namespace is not ignorable in the part: no <see cref="UseIgnorable"/> named it.</exception>
    public void WriteIgnorable(XmlWriter writer, string namespaceUri, Action<XmlWriter> writeContent)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(writeContent);
        if (!_sets[(int)MceAttributeKind.Ignorable].Contains(namespaceUri))
        {
            throw new InvalidOperationException("The namespace is not in the mc:Ignorable of the part; give it to UseIgnorable before the root is written.");
        }

        writeContent(writer);
    }

    // Writes the block with the content of the selected mc:Choice replaced; the text of the record is well-formed (Scan read it all).
    private void WriteChoiceEdited(
        XmlWriter writer,
        string rawXml,
        int selected,
        AlternateContentWritePolicy policy,
        Action<XmlWriter> writeContent,
        Action<XmlWriter>? writeFallback,
        int block)
    {
        using XmlReader reader = CreateReader(rawXml);
        _ = reader.MoveToContent();
        writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        writer.WriteAttributes(reader, defattr: false);
        bool empty = reader.IsEmptyElement;
        _ = reader.Read();
        int choice = 0;
        int branch = 0;
        while (!empty && !reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == 0))
        {
            bool isChoice = reader.NodeType == XmlNodeType.Element && IsMceElement(reader, MceNamespace.Choice);
            bool isFallback = reader.NodeType == XmlNodeType.Element && IsMceElement(reader, MceNamespace.Fallback);
            if (!isChoice && !isFallback)
            {
                // White space, comments, the elements that are neither branch: as read.
                writer.WriteNode(reader, defattr: false);
                continue;
            }

            int index = branch++;
            if (isChoice && choice++ == selected)
            {
                WriteBranch(writer, reader, writeContent);
            }
            else if (isFallback && policy == AlternateContentWritePolicy.Regenerate)
            {
                WriteBranch(writer, reader, writeFallback!);
            }
            else if (policy == AlternateContentWritePolicy.Keep)
            {
                writer.WriteNode(reader, defattr: false);
            }
            else
            {
                reader.Skip();
                ReportDropped(block, index);
            }
        }

        writer.WriteFullEndElement();
    }

    // Writes the start tag of the branch the reader is on, with its attributes, then the content the callback writes in place of its own.
    private static void WriteBranch(XmlWriter writer, XmlReader reader, Action<XmlWriter> writeContent)
    {
        writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        writer.WriteAttributes(reader, defattr: false);
        reader.Skip();
        writeContent(writer);
        writer.WriteFullEndElement();
    }

    private static bool IsMceElement(XmlReader reader, string localName)
    {
        return MceNamespace.IsMce(reader.NamespaceURI) && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
    }

    private void ReportDropped(int block, int branch)
    {
        _diagnostics.Report(
            DiagnosticDescriptors.AlternateContentBranchDropped,
            new DiagnosticLocation(PartName: _partName),
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"{block}:{branch}"));
    }

    // Reads the text of a record to its end: checks that it is one mc:AlternateContent element and counts its branches.
    private static Layout Scan(AlternateContentRecord record)
    {
        try
        {
            using XmlReader reader = CreateReader(record.RawXml);
            if (reader.MoveToContent() != XmlNodeType.Element || !IsMceElement(reader, MceNamespace.AlternateContent))
            {
                throw new ArgumentException("The raw XML of the record is not an mc:AlternateContent element.", nameof(record));
            }

            int choices = 0;
            int fallbacks = 0;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1)
                {
                    continue;
                }

                if (IsMceElement(reader, MceNamespace.Choice))
                {
                    choices++;
                }
                else if (IsMceElement(reader, MceNamespace.Fallback))
                {
                    fallbacks++;
                }
            }

            return new Layout(choices, fallbacks);
        }
        catch (XmlException exception)
        {
            throw new ArgumentException("The raw XML of the record is not well-formed: " + exception.Message, nameof(record), exception);
        }
    }

    private static XmlReader CreateReader(string rawXml)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CheckCharacters = false,
            IgnoreWhitespace = false,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            ConformanceLevel = ConformanceLevel.Document,
            CloseInput = true,
        };
        return XmlReader.Create(new StringReader(rawXml), settings);
    }

    // The number of mc:Choice and mc:Fallback children of a block.
    private readonly record struct Layout(int Choices, int Fallbacks);
}
