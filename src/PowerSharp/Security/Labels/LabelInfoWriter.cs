// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Security;

/// <summary>
/// Writes the sensitivity label metadata part (<c>/docMetadata/LabelInfo.xml</c>) from <see cref="SecuritySettings.SensitivityLabels"/> (spec 32 section 3.3, FR-SEC-183,
/// SR-SEC-012).
/// </summary>
/// <remarks>
/// <para>
/// <b>Part.</b> The root is <c>clbl:labelList</c> and each label is one <c>clbl:label</c> in the order of the collection, with the attributes <c>id</c>, <c>enabled</c>, <c>method</c>,
/// <c>siteId</c>, <c>contentBits</c> and <c>removed</c> in that order (SR-SEC-012). A label that was marked removed is written with <c>removed="1"</c>, which is the audit trail that Office
/// expects; a label that was deleted is not written. <see cref="HasContent"/> tells whether the part is written at all: when no label remains, the save writes no part and no package
/// relationship (FR-SEC-183).
/// </para>
/// <para>
/// <b>Values.</b> A new label is written with a braced lower-case GUID for <c>id</c> and <c>siteId</c>, <c>1</c> or <c>0</c> for the flags, the method name, and the decimal value of the
/// markings (SR-SEC-012). A label that was read keeps the text of every attribute whose value did not change: the braces and the letter case of its GUIDs, <c>true</c> where the file said
/// <c>true</c>, the bits of <c>contentBits</c> that the model has no member for (they stay when the markings change), and the absence of <c>contentBits</c> or <c>removed</c> while they are
/// at their default.
/// </para>
/// <para>
/// <b>Preservation.</b> The attributes and the children that the reader kept (<c>clbl:ext</c> extension elements, unknown attributes and children, labels that were malformed) are written back
/// where they stood: those of a label inside its element behind its known attributes, in front of nothing else, and those of the list among the labels.
/// </para>
/// </remarks>
internal static class LabelInfoWriter
{
    private static readonly PptxAttributeOrder s_labelOrder = new("id", "enabled", "method", "siteId", "contentBits", "removed");

    /// <summary>
    /// Tells whether the part is written: when the document has a label, or when the part has preserved content of its own, such as a malformed label that the reader kept, which a save does not
    /// drop (FR-SEC-189). A document that holds neither has no label metadata part (FR-SEC-183).
    /// </summary>
    /// <param name="settings">The security settings.</param>
    /// <param name="partNode">The node that holds what was preserved on the list itself (the target of the recorder of the read), or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when the part is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    public static bool HasContent(SecuritySettings settings, ModelNode? partNode = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.SensitivityLabels.Count > 0 || (partNode?.HasPreserved ?? false);
    }

    /// <summary>Formats a label identifier the way a new label is written: braced and lower case (SR-SEC-012).</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>For example <c>{0f6d3c52-1f6c-4a73-9b11-2f0a5c3d7e90}</c>.</returns>
    internal static string FormatIdentifier(Guid id)
    {
        return "{" + id.ToString("D", CultureInfo.InvariantCulture) + "}";
    }

    /// <summary>Writes the part: the root element and a label element for each label (FR-SEC-183, SR-SEC-012).</summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="settings">The security settings whose <see cref="SecuritySettings.SensitivityLabels"/> are written.</param>
    /// <param name="partNode">The node that holds what was preserved on the list itself (the target of the recorder of the read), or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="settings"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, SecuritySettings settings, ModelNode? partNode = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(settings);

        SensitivityLabelCollection labels = settings.SensitivityLabels;
        foreach (SensitivityLabel label in labels)
        {
            _ = emitter.Plan(label);
        }

        if (partNode is not null)
        {
            _ = emitter.Plan(partNode);
        }

        var namespaces = new NamespaceOrder(LabelInfoReader.Prefix, LabelInfoReader.Namespace);
        emitter.StartRoot(writer, LabelInfoReader.LabelListName, namespaces);
        if (partNode is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, partNode);
        }

        int index = 0;
        foreach (SensitivityLabel label in labels)
        {
            if (partNode is not null)
            {
                _ = emitter.WriteGap(writer.Writer, partNode, index);
            }

            WriteLabel(writer, emitter, label);
            index++;
        }

        if (partNode is not null)
        {
            _ = emitter.WriteGap(writer.Writer, partNode, index);
        }

        writer.EndElement();
        writer.Complete();
    }

    private static void WriteLabel(PptxXmlWriter writer, PreservedXmlEmitter emitter, SensitivityLabel label)
    {
        _ = LabelInfoReader.TryGetTexts(label, out LabelAttributeTexts? texts);

        writer.StartElement(LabelInfoReader.Prefix, LabelInfoReader.LabelName, s_labelOrder);
        writer.WriteAttribute("id", texts?.Id ?? FormatIdentifier(label.Id));
        writer.WriteAttribute("enabled", FlagText(texts?.Enabled, label.Enabled, omitWhenAbsent: false)!);
        writer.WriteAttribute("method", label.Method == LabelAssignmentMethod.Privileged ? "Privileged" : "Standard");
        writer.WriteAttribute("siteId", texts?.SiteId ?? FormatIdentifier(label.SiteId));

        uint bits = (uint)label.ContentMarkings | (texts?.ExtraBits ?? 0);
        string? bitsText = BitsText(texts, bits);
        if (bitsText is not null)
        {
            writer.WriteAttribute("contentBits", bitsText);
        }

        string? removedText = FlagText(texts?.Removed, label.Removed, omitWhenAbsent: texts is not null && texts.Removed is null);
        if (removedText is not null)
        {
            writer.WriteAttribute("removed", removedText);
        }

        _ = emitter.WriteAttributes(writer.Writer, label);
        _ = emitter.WriteGap(writer.Writer, label, 0);
        writer.EndElement();
    }

    // The text of a boolean: the text of the file while it still gives the value, else 1 or 0; null for an attribute that the file did not have and that is still at its default (false).
    private static string? FlagText(string? loaded, bool value, bool omitWhenAbsent)
    {
        if (loaded is not null && LabelInfoReader.TryParseBoolean(loaded, out bool parsed) && parsed == value)
        {
            return loaded;
        }

        if (omitWhenAbsent && !value)
        {
            return null;
        }

        return value ? "1" : "0";
    }

    // The text of contentBits: the text of the file while it still gives the value, else the decimal value; null for an attribute that the file did not have and that is still 0.
    private static string? BitsText(LabelAttributeTexts? texts, uint bits)
    {
        if (texts is not null)
        {
            if (texts.ContentBits is { } loaded)
            {
                if (LabelInfoReader.TryParseBits(loaded, out uint parsed) && parsed == bits)
                {
                    return loaded;
                }
            }
            else if (bits == 0)
            {
                return null;
            }
        }

        return bits.ToString(CultureInfo.InvariantCulture);
    }
}
