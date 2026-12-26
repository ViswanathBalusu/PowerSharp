// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes the document properties of a presentation as the <c>office:meta</c> element of <c>meta.xml</c> (spec 23 FR-ODP-389, FR-ODP-324, FR-ODP-325,
/// table 5.14): the reverse of the mapping a reader applies.
/// </summary>
/// <remarks>
/// <para>
/// <b>Table 5.14, reversed.</b> Title, subject and description become <c>dc:title</c>, <c>dc:subject</c> and <c>dc:description</c>; the keywords are split on
/// <c>;</c> and <c>,</c>, trimmed, and written as one <c>meta:keyword</c> each (empty parts are dropped); the creator is <c>meta:initial-creator</c> and the
/// user who last modified the presentation <c>dc:creator</c>; the dates are <c>meta:creation-date</c>, <c>dc:date</c> and <c>meta:print-date</c>, in
/// <c>xsd:dateTime</c> with the offset the model value has (<c>Z</c> for UTC) and as many fraction digits as the value needs; the template name is
/// <c>meta:template</c> with <c>xlink:href</c> and <c>xlink:title</c> both holding it, but the address of the file that the presentation was read from (<see cref="OdfTemplateLink"/>), which can
/// be empty, stays while the name is the same; the revision is <c>meta:editing-cycles</c> (only when it is a
/// non-negative integer) and the total editing time <c>meta:editing-duration</c> (<c>PT&lt;n&gt;S</c>, never negative); the language is <c>dc:language</c>;
/// <c>meta:generator</c> is <c>PowerSharp/&lt;version&gt;</c> (<see cref="Generator"/>). Keywords, dates and the like are written in the order of the
/// schema of ODF Part 3 section 3.1, which is also the order of the sentence above, so that equal properties give equal bytes.
/// </para>
/// <para>
/// <b>Statistics.</b> A <c>meta:document-statistic</c> element is written from the statistics of the extended properties that are declared:
/// <c>meta:page-count</c> (slides), <c>meta:paragraph-count</c>, <c>meta:word-count</c>, <c>meta:character-count</c> (characters with spaces) and
/// <c>meta:non-whitespace-character-count</c> (characters). A preserved <c>meta:document-statistic</c> (FR-ODP-324) is re-emitted as it is instead.
/// </para>
/// <para>
/// <b>Custom properties (FR-ODP-325).</b> One <c>meta:user-defined</c> per property in the order of the collection: strings are <c>string</c>, Booleans
/// <c>boolean</c>, dates <c>date</c> (an <c>xsd:dateTime</c>), numbers (the integers, single, double and decimal values, and currency amounts) <c>float</c>
/// with their invariant text, and GUIDs <c>string</c>. A property that remembers the ODF type it was read as (a preserved <c>meta:value-type</c> attribute)
/// keeps it when the value still fits: <c>percentage</c> and <c>currency</c> for a number, <c>time</c> for a string that is an ISO 8601 duration. A double
/// that is not finite is written as the string <c>NaN</c>, <c>Infinity</c> or <c>-Infinity</c>. Blobs, error codes and raw XML values have no ODF form and
/// are left out, each reported as an omission of PS2305 under the key <c>odf.meta.userDefined.&lt;kind&gt;</c>. The link target of a property has no ODF form
/// and is dropped without a report.
/// </para>
/// <para>
/// <b>Preserved content.</b> The ODF elements the reader preserved on the core properties (<c>meta:printed-by</c>, <c>meta:hyperlink-behaviour</c>,
/// <c>meta:auto-reload</c> and elements of other namespaces, FR-ODP-324, FR-ODP-393) are written back after the language, if the target profile allows
/// their namespace. Properties that table 5.14 has no row for (category, content status, content type, identifier, version, and the extended properties
/// other than template, editing time and statistics) are not written: ODF has no element for them (spec gap).
/// </para>
/// </remarks>
internal static class OdfMetaWriter
{
    private const string GeneratorPrefix = "PowerSharp/";
    private const string MetaPart = "meta.xml";
    private const string OmissionKeyPrefix = "odf.meta.";

    private static readonly char[] s_keywordSeparators = [';', ','];
    private static readonly Lazy<string> s_generator = new(BuildGenerator);

    /// <summary>Gets the <c>meta:generator</c> that is written: <c>PowerSharp/&lt;version&gt;</c> with the version of the library without its build metadata.</summary>
    public static string Generator => s_generator.Value;

    /// <summary>Writes <c>office:meta</c> as a child of the root element of <c>meta.xml</c>.</summary>
    /// <param name="xml">The writer of the part (the callback of <see cref="OdfXmlPartWriter.Write"/>).</param>
    /// <param name="properties">The properties to write; <see cref="PropertyUpdatePolicy.Prepare"/> makes the copy a save writes.</param>
    /// <param name="profile">The target profile: it decides which preserved elements are written and receives the omissions.</param>
    /// <param name="scope">The operation scope: limits and diagnostics.</param>
    /// <param name="generator">The <c>meta:generator</c>, or <see langword="null"/> for <see cref="Generator"/>.</param>
    /// <param name="source">The template that the file of the presentation names, or <see langword="null"/>. Its address counts while the properties have its name.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="generator"/> and <paramref name="source"/> is <see langword="null"/>.</exception>
    public static void Write(XmlWriter xml, DocumentProperties properties, OdfTargetProfile profile, OperationScope scope, string? generator = null, OdfTemplateLink? source = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        CoreProperties core = properties.Core;
        ExtendedProperties extended = properties.Extended;

        MasterPageWriter.Start(xml, OdfNamespace.Office, "meta");
        Text(xml, OdfNamespace.Meta, "generator", XmlSafe(generator ?? Generator));
        Text(xml, OdfNamespace.Dc, "title", core.Title);
        Text(xml, OdfNamespace.Dc, "description", core.Description);
        Text(xml, OdfNamespace.Dc, "subject", core.Subject);
        WriteKeywords(xml, core.Keywords);
        Text(xml, OdfNamespace.Meta, "initial-creator", core.Creator);
        Text(xml, OdfNamespace.Dc, "creator", core.LastModifiedBy);
        Date(xml, OdfNamespace.Meta, "creation-date", core.Created);
        Date(xml, OdfNamespace.Dc, "date", core.Modified);
        Date(xml, OdfNamespace.Meta, "print-date", core.LastPrinted);
        WriteTemplate(xml, extended.Template, source, profile.IsFlat);
        Text(xml, OdfNamespace.Dc, "language", core.Language);
        WriteRevision(xml, core.Revision, profile);
        if (extended.TotalEditingTime is { } editing)
        {
            Text(xml, OdfNamespace.Meta, "editing-duration", OdfDuration.Format(editing < TimeSpan.Zero ? TimeSpan.Zero : editing));
        }

        bool statisticPreserved = WritePreserved(xml, core, profile, scope);
        if (!statisticPreserved)
        {
            WriteStatistics(xml, extended);
        }

        foreach (CustomProperty property in properties.Custom)
        {
            WriteUserDefined(xml, property, profile);
        }

        xml.WriteEndElement();
    }

    /// <summary>Drops the characters that XML 1.0 forbids (a control character or a lone surrogate), which a writer would refuse.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without those characters; the same instance when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static string XmlSafe(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int bad = -1;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (!XmlConvert.IsXmlChar(c))
            {
                bad = i;
                break;
            }
        }

        if (bad < 0)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(c).Append(text[i + 1]);
                i++;
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>Formats an instant as an <c>xsd:dateTime</c>: the local fields with the offset of the value (<c>Z</c> for a zero offset), and the fraction digits it needs (at most seven).</summary>
    /// <param name="value">The instant.</param>
    /// <returns>The invariant text.</returns>
    internal static string FormatDateTime(DateTimeOffset value)
    {
        var text = new StringBuilder(36);
        _ = text.Append(value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
        long fraction = value.Ticks % TimeSpan.TicksPerSecond;
        if (fraction != 0)
        {
            string digits = fraction.ToString("D7", CultureInfo.InvariantCulture).TrimEnd('0');
            _ = text.Append('.').Append(digits);
        }

        TimeSpan offset = value.Offset;
        if (offset == TimeSpan.Zero)
        {
            _ = text.Append('Z');
        }
        else
        {
            long minutes = Math.Abs(offset.Ticks / TimeSpan.TicksPerMinute);
            _ = text.Append(offset < TimeSpan.Zero ? '-' : '+')
                .Append((minutes / 60).ToString("D2", CultureInfo.InvariantCulture))
                .Append(':')
                .Append((minutes % 60).ToString("D2", CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    private static string BuildGenerator()
    {
        string? version = typeof(OdfMetaWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(version))
        {
            int metadata = version.IndexOf('+', StringComparison.Ordinal);
            string withoutMetadata = metadata >= 0 ? version[..metadata] : version;
            if (withoutMetadata.Length > 0)
            {
                return GeneratorPrefix + withoutMetadata;
            }
        }

        Version? assembly = typeof(OdfMetaWriter).Assembly.GetName().Version;
        return GeneratorPrefix + (assembly is null ? "0.0.0" : assembly.ToString(3));
    }

    private static void Text(XmlWriter xml, OdfNamespace ns, string localName, string? value)
    {
        if (value is null)
        {
            return;
        }

        MasterPageWriter.Start(xml, ns, localName);
        string safe = XmlSafe(value);
        if (safe.Length > 0)
        {
            xml.WriteString(safe);
        }

        xml.WriteEndElement();
    }

    private static void Date(XmlWriter xml, OdfNamespace ns, string localName, DateTimeOffset? value)
    {
        if (value is { } date)
        {
            Text(xml, ns, localName, FormatDateTime(date));
        }
    }

    private static void WriteKeywords(XmlWriter xml, string? keywords)
    {
        if (keywords is null)
        {
            return;
        }

        foreach (string part in keywords.Split(s_keywordSeparators))
        {
            string keyword = part.Trim();
            if (keyword.Length > 0)
            {
                Text(xml, OdfNamespace.Meta, "keyword", keyword);
            }
        }
    }

    private static void WriteTemplate(XmlWriter xml, string? template, OdfTemplateLink? source, bool isFlat)
    {
        if (template is null)
        {
            return;
        }

        string safe = XmlSafe(template);
        string address = source?.Name != template ? safe
            : source.Target is { } target ? XmlSafe(OdfDocumentContent.GetReference(target, isFlat))
            : source.Address;
        MasterPageWriter.Start(xml, OdfNamespace.Meta, "template");
        MasterPageWriter.Attribute(xml, OdfNamespace.Xlink, "type", "simple");
        MasterPageWriter.Attribute(xml, OdfNamespace.Xlink, "actuate", "onRequest");
        MasterPageWriter.Attribute(xml, OdfNamespace.Xlink, "href", address);
        MasterPageWriter.Attribute(xml, OdfNamespace.Xlink, "title", safe);
        xml.WriteEndElement();
    }

    private static void WriteRevision(XmlWriter xml, string? revision, OdfTargetProfile profile)
    {
        if (revision is null)
        {
            return;
        }

        if (long.TryParse(revision, NumberStyles.None, CultureInfo.InvariantCulture, out long cycles))
        {
            Text(xml, OdfNamespace.Meta, "editing-cycles", cycles.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            profile.Omit(OdfTargetProfile.OmissionCode, OmissionKeyPrefix + "revision");
        }
    }

    private static void WriteStatistics(XmlWriter xml, ExtendedProperties extended)
    {
        if (extended.Slides is null && extended.Paragraphs is null && extended.Words is null && extended.Characters is null && extended.CharactersWithSpaces is null)
        {
            return;
        }

        MasterPageWriter.Start(xml, OdfNamespace.Meta, "document-statistic");
        Count(xml, "page-count", extended.Slides);
        Count(xml, "paragraph-count", extended.Paragraphs);
        Count(xml, "word-count", extended.Words);
        Count(xml, "character-count", extended.CharactersWithSpaces);
        Count(xml, "non-whitespace-character-count", extended.Characters);
        xml.WriteEndElement();
    }

    private static void Count(XmlWriter xml, string localName, int? value)
    {
        if (value is { } count && count >= 0)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Meta, localName, count.ToString(CultureInfo.InvariantCulture));
        }
    }

    // Re-emits the preserved ODF elements of the core properties; returns whether one of them was the document statistic.
    private static bool WritePreserved(XmlWriter xml, CoreProperties core, OdfTargetProfile profile, OperationScope scope)
    {
        bool statistic = false;
        if (core.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return false;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload.Format != PreservedFormat.Odf || payload.Kind != PreservedKind.Element || payload.Text is null)
            {
                continue;
            }

            if (string.Equals(payload.NamespaceUri, OdfNamespaces.MetaUri, StringComparison.Ordinal)
                && string.Equals(payload.LocalName, "document-statistic", StringComparison.Ordinal))
            {
                statistic = true;
            }

            if (profile.Allows(payload.NamespaceUri, payload.LocalName, isElement: true))
            {
                WritePreservedElement(xml, payload, scope);
            }
        }

        return statistic;
    }

    private static void WritePreservedElement(XmlWriter xml, PreservedPayload payload, OperationScope scope)
    {
        var wrapper = new StringBuilder("<w");
        foreach (PreservedNamespace declared in payload.Namespaces)
        {
            _ = wrapper.Append(" xmlns:").Append(declared.Prefix).Append("=\"").Append(SecurityElement.Escape(declared.NamespaceUri)).Append('"');
        }

        _ = wrapper.Append('>').Append(payload.Text).Append("</w>");
        byte[] bytes = new UTF8Encoding(false).GetBytes(wrapper.ToString());
        using var stream = new MemoryStream(bytes, writable: false);
        using XmlReader reader = OdfXmlReaderFactory.Create(stream, scope, MetaPart);
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            return;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            xml.WriteNode(reader, defattr: true);
        }
    }

    private static void WriteUserDefined(XmlWriter xml, CustomProperty property, OdfTargetProfile profile)
    {
        PropertyValue value = property.Value;
        string? preservedType = PreservedValueType(property);
        string type;
        string text;
        switch (value.Kind)
        {
            case PropertyValueKind.String:
                _ = value.TryGet(out string? s);
                text = XmlSafe(s ?? string.Empty);
                type = preservedType == "time" && OdfDuration.TryParse(text, out _) ? "time" : "string";
                break;
            case PropertyValueKind.Boolean:
                _ = value.TryGet(out bool flag);
                text = OdfBoolean.Format(flag);
                type = "boolean";
                break;
            case PropertyValueKind.DateTime:
                _ = value.TryGet(out DateTimeOffset date);
                text = FormatDateTime(date);
                type = "date";
                break;
            case PropertyValueKind.Guid:
                _ = value.TryGet(out Guid guid);
                text = guid.ToString("D", CultureInfo.InvariantCulture);
                type = "string";
                break;
            case PropertyValueKind.Double:
                _ = value.TryGet(out double number);
                if (double.IsFinite(number))
                {
                    text = OdfNumber.Format(number);
                    type = NumericType(preservedType);
                }
                else
                {
                    text = double.IsNaN(number) ? "NaN" : number > 0 ? "Infinity" : "-Infinity";
                    type = "string";
                }

                break;
            case PropertyValueKind.Single:
                _ = value.TryGet(out float single);
                if (float.IsFinite(single))
                {
                    text = single.ToString("R", CultureInfo.InvariantCulture);
                    type = NumericType(preservedType);
                }
                else
                {
                    text = float.IsNaN(single) ? "NaN" : single > 0 ? "Infinity" : "-Infinity";
                    type = "string";
                }

                break;
            case PropertyValueKind.Int32 or PropertyValueKind.Int64 or PropertyValueKind.UInt32 or PropertyValueKind.UInt64 or PropertyValueKind.Decimal:
                text = IntegerOrDecimalText(value);
                type = NumericType(preservedType);
                break;
            case PropertyValueKind.Currency:
                _ = value.TryGetCurrency(out decimal amount);
                text = amount.ToString(CultureInfo.InvariantCulture);
                type = NumericType(preservedType);
                break;
            default:
                profile.Omit(OdfTargetProfile.OmissionCode, OmissionKeyPrefix + "userDefined." + KindName(value.Kind));
                return;
        }

        MasterPageWriter.Start(xml, OdfNamespace.Meta, "user-defined");
        MasterPageWriter.Attribute(xml, OdfNamespace.Meta, "name", XmlSafe(property.Name));
        MasterPageWriter.Attribute(xml, OdfNamespace.Meta, "value-type", type);
        if (text.Length > 0)
        {
            xml.WriteString(text);
        }

        xml.WriteEndElement();
    }

    // The type a reader remembered for the property: the preserved meta:value-type attribute.
    private static string? PreservedValueType(CustomProperty property)
    {
        if (property.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return null;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload.Format == PreservedFormat.Odf
                && payload.Kind == PreservedKind.Attribute
                && string.Equals(payload.NamespaceUri, OdfNamespaces.MetaUri, StringComparison.Ordinal)
                && string.Equals(payload.LocalName, "value-type", StringComparison.Ordinal))
            {
                return payload.Text;
            }
        }

        return null;
    }

    private static string NumericType(string? preserved)
    {
        return preserved is "percentage" or "currency" ? preserved : "float";
    }

    private static string IntegerOrDecimalText(PropertyValue value)
    {
        if (value.TryGet(out int i32))
        {
            return i32.ToString(CultureInfo.InvariantCulture);
        }

        if (value.TryGet(out long i64))
        {
            return i64.ToString(CultureInfo.InvariantCulture);
        }

        if (value.TryGet(out uint u32))
        {
            return u32.ToString(CultureInfo.InvariantCulture);
        }

        if (value.TryGet(out ulong u64))
        {
            return u64.ToString(CultureInfo.InvariantCulture);
        }

        _ = value.TryGet(out decimal number);
        return number.ToString(CultureInfo.InvariantCulture);
    }

    private static string KindName(PropertyValueKind kind)
    {
        return kind switch
        {
            PropertyValueKind.Blob => "blob",
            PropertyValueKind.Error => "error",
            PropertyValueKind.Raw => "raw",
            _ => "other",
        };
    }
}
