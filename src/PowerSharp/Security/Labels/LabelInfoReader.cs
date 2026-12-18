// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Security;

/// <summary>What <see cref="LabelInfoReader.Read"/> found in a label metadata part.</summary>
/// <param name="IsLabelList"><see langword="true"/> when the root of the part is <c>clbl:labelList</c>; otherwise nothing was read and the caller keeps the part as it is.</param>
/// <param name="Labels">The number of labels that were added to the collection.</param>
/// <param name="Malformed">The number of <c>clbl:label</c> elements that were left out of the collection and preserved (PS3212).</param>
internal readonly record struct LabelInfoReadResult(bool IsLabelList, int Labels, int Malformed);

/// <summary>
/// The attribute values of a label as the file wrote them: the lexical form of each attribute, so that a writer that finds the value unchanged writes the same text (SR-SEC-012).
/// </summary>
/// <param name="Id">The <c>id</c> as written: braces and letter case included.</param>
/// <param name="SiteId">The <c>siteId</c> as written.</param>
/// <param name="Enabled">The <c>enabled</c> as written (<c>1</c>, <c>0</c>, <c>true</c> or <c>false</c>).</param>
/// <param name="Method">The <c>method</c> as written.</param>
/// <param name="ContentBits">The <c>contentBits</c> as written, or <see langword="null"/> when the label had none.</param>
/// <param name="Removed">The <c>removed</c> as written, or <see langword="null"/> when the label had none.</param>
/// <param name="ExtraBits">The bits of <c>contentBits</c> that are no <see cref="ContentMarkings"/>: the model cannot hold them, so the writer adds them back.</param>
internal sealed record LabelAttributeTexts(string Id, string SiteId, string Enabled, string Method, string? ContentBits, string? Removed, uint ExtraBits);

/// <summary>
/// Reads the sensitivity label metadata part (<c>/docMetadata/LabelInfo.xml</c>, root <c>clbl:labelList</c>, namespace
/// <c>http://schemas.microsoft.com/office/2020/mipLabelMetadata</c>) into <see cref="SecuritySettings.SensitivityLabels"/> (spec 32 section 3.3, FR-SEC-180, FR-SEC-181,
/// FR-SEC-189, SR-SEC-012).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> Each <c>clbl:label</c> becomes a <see cref="SensitivityLabel"/> in file order. <c>id</c> and <c>siteId</c> are GUIDs that are not empty
/// (<see cref="SensitivityLabel.TryParseIdentifier"/>, FR-SEC-189), <c>method</c> is <c>Standard</c> or <c>Privileged</c>, <c>enabled</c> and <c>removed</c> are <c>xsd:boolean</c>
/// (<c>1</c>, <c>0</c>, <c>true</c> or <c>false</c>), and <c>contentBits</c> is an <c>xsd:unsignedInt</c> whose four low bits are the <see cref="ContentMarkings"/>. The part does not state a
/// default, so <c>contentBits</c> and <c>removed</c> may be missing and read as 0 and false; <c>id</c>, <c>siteId</c>, <c>enabled</c> and <c>method</c> are required (see the report of T32.10.02).
/// </para>
/// <para>
/// <b>Round trip.</b> The text of every attribute of a label is remembered (<see cref="TryGetTexts"/>), so that the writer gives back the braces and the letter case of a GUID, the form of
/// a boolean and the bits of <c>contentBits</c> that the model has no member for, as long as the value is unchanged.
/// </para>
/// <para>
/// <b>Preservation.</b> A <c>clbl:label</c> that cannot be mapped, because an identifier is not a GUID or is the empty GUID, <c>method</c> is not a member, a flag or <c>contentBits</c> is not a
/// value of its type, a required attribute is missing, or the label repeats the (id, site) pair of an earlier one, is reported with PS3212 and kept verbatim as a preserved child of the list at its
/// place; it is not in the collection (FR-SEC-189). The attributes of <c>clbl:labelList</c> and of <c>clbl:label</c> that the schema does not have, the children of the list other than
/// <c>clbl:label</c> and every child of a label (the <c>clbl:ext</c> extension elements, FR-SEC-181) are kept as preserved payloads: those of the list on the node the recorder was created for,
/// those of a label on the label.
/// </para>
/// <para>
/// A part holds at most 256 labels (FR-SEC-230): the label beyond that throws <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/>. The bytes of what is preserved
/// count against the preserved-content limit of the part.
/// </para>
/// </remarks>
internal static class LabelInfoReader
{
    /// <summary>The namespace of the label metadata part (FR-SEC-181).</summary>
    internal const string Namespace = "http://schemas.microsoft.com/office/2020/mipLabelMetadata";

    /// <summary>The conventional prefix of <see cref="Namespace"/> (FR-SEC-181).</summary>
    internal const string Prefix = "clbl";

    /// <summary>The local name of the root element.</summary>
    internal const string LabelListName = "labelList";

    /// <summary>The local name of a label element.</summary>
    internal const string LabelName = "label";

    // The bits of contentBits that the model holds (ContentMarkings.Header to Encryption).
    internal const uint ModelBits = (uint)(ContentMarkings.Header | ContentMarkings.Footer | ContentMarkings.Watermark | ContentMarkings.Encryption);

    private static readonly char[] s_whiteSpace = [' ', '\t', '\r', '\n'];

    // The element hand-off table without rows: the children of the list and of a label are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The texts of the attributes of each label that a reader added, for the write.
    private static readonly ConditionalWeakTable<SensitivityLabel, LabelAttributeTexts> s_texts = new();

    /// <summary>Finds the attribute texts that a reader remembered for a label.</summary>
    /// <param name="label">The label.</param>
    /// <param name="texts">The texts, or <see langword="null"/> for a label that was not read from a part.</param>
    /// <returns><see langword="true"/> when the label was read from a part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    internal static bool TryGetTexts(SensitivityLabel label, [NotNullWhen(true)] out LabelAttributeTexts? texts)
    {
        ArgumentNullException.ThrowIfNull(label);
        return s_texts.TryGetValue(label, out texts);
    }

    /// <summary>Parses an <c>xsd:boolean</c>: <c>1</c>, <c>0</c>, <c>true</c> or <c>false</c>, with the white space of the type collapsed away.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the text is a boolean.</returns>
    internal static bool TryParseBoolean(string? text, out bool value)
    {
        value = false;
        if (text is null)
        {
            return false;
        }

        string trimmed = text.Trim(s_whiteSpace);
        if (string.Equals(trimmed, "1", StringComparison.Ordinal) || string.Equals(trimmed, "true", StringComparison.Ordinal))
        {
            value = true;
            return true;
        }

        return string.Equals(trimmed, "0", StringComparison.Ordinal) || string.Equals(trimmed, "false", StringComparison.Ordinal);
    }

    /// <summary>Parses <c>contentBits</c>, an <c>xsd:unsignedInt</c> in decimal digits, with the surrounding white space collapsed away.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the text is an unsigned 32-bit integer.</returns>
    internal static bool TryParseBits(string? text, out uint value)
    {
        value = 0;
        return text is not null && uint.TryParse(text.Trim(s_whiteSpace), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Parses the <c>method</c> attribute of a label: <c>Standard</c> or <c>Privileged</c>, case-sensitive.</summary>
    /// <param name="text">The text.</param>
    /// <param name="method">The method, <see cref="LabelAssignmentMethod.Standard"/> when the text is neither.</param>
    /// <returns><see langword="true"/> when the text is a method.</returns>
    internal static bool TryParseMethod(string? text, out LabelAssignmentMethod method)
    {
        method = LabelAssignmentMethod.Standard;
        if (string.Equals(text, "Standard", StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(text, "Privileged", StringComparison.Ordinal))
        {
            method = LabelAssignmentMethod.Privileged;
            return true;
        }

        return false;
    }

    /// <summary>Reads the label metadata part into the labels of <paramref name="settings"/> (FR-SEC-180, FR-SEC-181, FR-SEC-189).</summary>
    /// <param name="context">The read context of the load; the part is read with a context whose understood namespaces include <see cref="Namespace"/>, or the extensions are reported as PS2110.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="settings">The security settings whose <see cref="SecuritySettings.SensitivityLabels"/> receive the labels.</param>
    /// <param name="recorder">The recorder of the part, whose current target receives what belongs to the list itself; each label gets a frame of its own.</param>
    /// <returns>What was read. A root that is not <c>clbl:labelList</c> is reported with PS2108 and nothing is read.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part has more labels than a document may hold.</exception>
    public static LabelInfoReadResult Read(PptxReadContext context, PptxPartReader reader, SecuritySettings settings, PreservedXmlRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(recorder);

        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return default;
            }
        }

        if (!string.Equals(reader.NamespaceURI, Namespace, StringComparison.Ordinal) || !string.Equals(reader.LocalName, LabelListName, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return default;
        }

        // The list has no attribute in the schema: whatever is there is kept.
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        var state = new ReadState(context, reader, settings, recorder);
        _ = s_noRows.ReadChildren(context, reader, PartKind.SensitivityLabels, settings, state.OnListChild);
        return new LabelInfoReadResult(true, state.Labels, state.Malformed);
    }

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxPartReader _reader;
        private readonly PptxReadContext _context;
        private readonly SecuritySettings _settings;
        private readonly PreservedXmlRecorder _recorder;

        public ReadState(PptxReadContext context, PptxPartReader reader, SecuritySettings settings, PreservedXmlRecorder recorder)
        {
            _context = context;
            _reader = reader;
            _settings = settings;
            _recorder = recorder;
        }

        public int Labels { get; private set; }

        public int Malformed { get; private set; }

        // A child of clbl:labelList: a label is read, anything else is kept where it stands among the labels.
        public void OnListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, Namespace, StringComparison.Ordinal) && string.Equals(child.LocalName, LabelName, StringComparison.Ordinal))
            {
                ReadLabel(in child);
                return;
            }

            _recorder.OnUnhandledChild(in child, reader);
        }

        private void ReadLabel(in PptxUnhandledChild child)
        {
            string? idText = _reader.GetAttribute("id");
            string? siteText = _reader.GetAttribute("siteId");
            string? enabledText = _reader.GetAttribute("enabled");
            string? methodText = _reader.GetAttribute("method");
            string? bitsText = _reader.GetAttribute("contentBits");
            string? removedText = _reader.GetAttribute("removed");

            bool bitsOk = true;
            uint bits = 0;
            if (bitsText is not null)
            {
                bitsOk = TryParseBits(bitsText, out bits);
            }

            bool removedOk = true;
            bool removed = false;
            if (removedText is not null)
            {
                removedOk = TryParseBoolean(removedText, out removed);
            }

            bool method = TryParseMethod(methodText, out LabelAssignmentMethod assignment);
            bool enabledOk = TryParseBoolean(enabledText, out bool enabled);
            bool idOk = SensitivityLabel.TryParseIdentifier(idText, out Guid id);
            bool siteOk = SensitivityLabel.TryParseIdentifier(siteText, out Guid siteId);
            bool usable = idOk && siteOk && method && enabledOk && bitsOk && removedOk && !_settings.SensitivityLabels.TryGet(id, siteId, out _);
            if (!usable)
            {
                // The label is not one: PS3212, and the element stays in the file where it stood (FR-SEC-189).
                // One report for each label, not one for the part: the key is the position of the element, so that each carries its own line and column.
                _reader.Report(
                    DiagnosticDescriptors.MalformedSensitivityLabelPreservedAndIgnored,
                    deduplicationKey: "PS3212:" + child.ChildIndex.ToString(CultureInfo.InvariantCulture));
                _recorder.OnUnhandledChild(in child, _reader);
                Malformed++;
                return;
            }

            var markings = (ContentMarkings)(bits & ModelBits);
            SensitivityLabel label = _settings.SensitivityLabels.AddLoaded(id, siteId, enabled, removed, assignment, markings)!;
            s_texts.AddOrUpdate(label, new LabelAttributeTexts(idText!, siteText!, enabledText!, methodText!, bitsText, removedText, bits & ~ModelBits));
            Labels++;

            // The label owns what is preserved inside its element: every child of it is an extension or unknown, and they all stand in one gap.
            using (PreservedXmlRecorder.FrameScope frame = _recorder.Enter(label, static _ => 0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "id" or "enabled" or "method" or "siteId" or "contentBits" or "removed");
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.SensitivityLabels, label, _recorder.UnhandledChild);
            }

            if (label.HasPreserved)
            {
                _settings.Presentation?.RegisterPreservedHolder(label);
            }
        }
    }
}
