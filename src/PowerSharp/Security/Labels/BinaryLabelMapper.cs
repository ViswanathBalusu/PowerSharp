// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security;

/// <summary>
/// Maps the sensitivity labels of the binary and the ODF formats (spec 32 section 6.5, FR-SEC-186, FR-SEC-187): the labels of a PPT file live in the <c>MSIP_Label_*</c> properties of the
/// user-defined section of its <c>\u0005DocumentSummaryInformation</c> property set, and the labels of an ODF package in the <c>MSIP_Label_*</c> <c>meta:user-defined</c> elements of
/// <c>meta.xml</c>. Both end as custom properties that <see cref="MsipPropertyMapper"/> groups into labels.
/// </summary>
/// <remarks>
/// <para>
/// <b>No label part, no label stream.</b> These formats have no counterpart of the OOXML label metadata part (<c>/docMetadata/LabelInfo.xml</c>), and [MS-OFFCRYPTO] defines no label
/// stream for binary documents (it defines the encryption, rights-management and signature streams only), so the legacy property groups are the only carrier: a group that has a valid
/// site identifier is a label of the document (<c>labelInfoPartExists</c> is <see langword="false"/>, spec 32 section 6.5 step 2), with a missing <c>_Enabled</c> read as not
/// enabled, a missing <c>_Method</c> as <see cref="LabelAssignmentMethod.Standard"/> and a missing <c>_ContentBits</c> as no markings. This settles open question 4 of the chapter: no
/// stream beyond the property set is read or written, and unknown streams of a PPT file are preserved as any other (FR-PPT-004).
/// </para>
/// <para>
/// <b>Reading.</b> <see cref="ReadPpt"/> and <see cref="ReadOdf"/> list the labels of a document from the one stream or part that carries them, without loading a slide (FR-SEC-188):
/// the PPT reader maps the document summary stream with <see cref="PropertySetMapper"/> (the rules of FR-PPT-259: strings, integers, doubles, Booleans and file times become custom
/// properties) and the ODF reader reads <c>meta:user-defined</c> by its <c>meta:value-type</c> (<c>string</c> and <c>time</c> as text, <c>boolean</c>, <c>float</c>, <c>percentage</c>
/// and <c>currency</c> as numbers, and <c>date</c> as an instant, a date without a zone being UTC). Only the properties whose name starts with <c>MSIP_Label_</c> are taken from
/// <c>meta.xml</c>; every other element is skipped unread. A number with no fraction part becomes an integer, so that <c>_ContentBits</c> written as a <c>float</c> still reads.
/// A <c>meta.xml</c> that is not well-formed gives no labels and is reported with PS2103.
/// </para>
/// <para>
/// <b>Load and save.</b> A loader that has mapped the custom properties of the document calls <see cref="Apply"/> to turn the groups into the labels of its
/// <see cref="SecuritySettings"/>; a writer calls <see cref="PrepareSave"/> before it writes the custom properties, which brings the groups up to date with the labels. Unlike the
/// OOXML save, where the groups follow <see cref="LabelOptions.WriteLegacyCustomProperties"/> because the label metadata part carries the labels, these formats have nothing else to
/// carry a label, so the groups are always written (FR-SEC-186, FR-SEC-187). The audit trail of a removed label (<c>removed="1"</c>) cannot be kept, as the properties of a removed label
/// are removed.
/// </para>
/// </remarks>
internal static class BinaryLabelMapper
{
    private static readonly LimitId s_propertySetBytesId = new("MaxPropertySetBytes");
    private static readonly LabelOptions s_alwaysWrite = new() { WriteLegacyCustomProperties = true };

    /// <summary>Lists the labels of a PPT file from its document summary information stream (FR-SEC-186).</summary>
    /// <param name="file">The opened compound file.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The labels in the order of the properties, or an empty list when the file has no such stream or no label.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The stream or the number of properties exceeds a limit.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<InspectedLabel> ReadPpt(CompoundFile file, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(scope);
        if (file.Root.GetStream(PptStreamSet.DocumentSummaryInformationName) is not { } entry)
        {
            return [];
        }

        PptLimits.Require(
            scope.Diagnostics,
            s_propertySetBytesId,
            PropertySetMapper.MaxPropertySetBytes,
            entry.Length,
            new DiagnosticLocation(PartName: entry.Name));
        byte[] bytes = new byte[entry.Length];
        using (Stream stream = entry.OpenRead())
        {
            stream.ReadExactly(bytes);
        }

        return ReadPptStream(bytes, scope);
    }

    /// <summary>Lists the labels of the bytes of a document summary information stream (FR-SEC-186).</summary>
    /// <param name="documentSummary">The bytes of the <c>\u0005DocumentSummaryInformation</c> stream; empty for a missing stream.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The labels in the order of the properties.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The number of properties exceeds a limit.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<InspectedLabel> ReadPptStream(ReadOnlyMemory<byte> documentSummary, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var properties = new DocumentProperties();
        properties.Custom.MaxCount = scope.Limits.MaxCustomProperties;
        _ = PropertySetMapper.MapStream(documentSummary, PptStreamSet.DocumentSummaryInformationName, properties, scope.Diagnostics);
        scope.Cancellation.ThrowIfCancellationRequested();
        return Project(properties.Custom, scope);
    }

    /// <summary>Lists the labels of an ODF package from its <c>meta.xml</c> (FR-SEC-187).</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The labels in the order of the properties, or an empty list when the package has no <c>meta.xml</c>, none that can be read, or no label.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<InspectedLabel> ReadOdf(OdfPackage package, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        if (package.Meta is not { } meta)
        {
            return [];
        }

        CustomPropertyCollection custom = NewCollection(scope);
        try
        {
            using XmlReader reader = package.CreateXmlReader(meta);
            ReadOdfMeta(reader, scope, custom);
        }
        catch (XmlException exception)
        {
            // A part that is not well-formed gives no labels at all, as a load keeps it uninterpreted (PS2103).
            custom.Clear();
            scope.Diagnostics.Report(
                DiagnosticDescriptors.PartUnreadable,
                new DiagnosticLocation(PartName: meta.Name, Line: exception.LineNumber, Column: exception.LinePosition));
        }

        return Project(custom, scope);
    }

    /// <summary>Lists the labels of the bytes of a <c>meta.xml</c> part (FR-SEC-187).</summary>
    /// <param name="meta">The XML reader of the part, before the first node; it is read to the end of the properties.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The labels in the order of the properties.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<InspectedLabel> ReadOdfMeta(XmlReader meta, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(scope);
        CustomPropertyCollection custom = NewCollection(scope);
        ReadOdfMeta(meta, scope, custom);
        return Project(custom, scope);
    }

    /// <summary>
    /// Turns the legacy label property groups of a document that was loaded from one of these formats into the labels of its settings (FR-SEC-186, FR-SEC-187): there is no label
    /// metadata part, so every group with a site identifier is a label. The properties stay as they were read.
    /// </summary>
    /// <param name="settings">The security settings of the loaded presentation.</param>
    /// <param name="custom">The custom properties of the presentation, as the property set or <c>meta.xml</c> was mapped.</param>
    /// <param name="reporter">The reporter that receives PS3212 for a group that is not a label, or <see langword="null"/>.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> or <paramref name="custom"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A label would be created beyond the number of labels a document may hold.</exception>
    internal static MsipReadResult Apply(SecuritySettings settings, CustomPropertyCollection custom, DiagnosticsReporter? reporter = null)
    {
        return MsipPropertyMapper.Read(settings, custom, labelInfoPartExists: false, reporter);
    }

    /// <summary>
    /// Brings the legacy label properties of a document that is saved as one of these formats up to date with its labels (FR-SEC-186, FR-SEC-187), whatever
    /// <see cref="LabelOptions.WriteLegacyCustomProperties"/> says, because the properties are the only carrier of a label in these formats.
    /// </summary>
    /// <param name="settings">The security settings whose labels are saved.</param>
    /// <param name="custom">The custom properties of the document that is saved; the writer writes them after this call.</param>
    /// <returns><see langword="true"/> when a property was added, changed or removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> or <paramref name="custom"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A property would be added beyond the number of custom properties a document may hold.</exception>
    internal static bool PrepareSave(SecuritySettings settings, CustomPropertyCollection custom)
    {
        return MsipPropertyMapper.Write(settings, custom, s_alwaysWrite);
    }

    private static CustomPropertyCollection NewCollection(OperationScope scope)
    {
        var properties = new DocumentProperties();
        properties.Custom.MaxCount = scope.Limits.MaxCustomProperties;
        return properties.Custom;
    }

    // The labels that the groups of a set of custom properties make, as Inspect lists them.
    private static List<InspectedLabel> Project(CustomPropertyCollection custom, OperationScope scope)
    {
        var settings = new SecuritySettings();
        _ = Apply(settings, custom, scope.Diagnostics);
        return [.. settings.SensitivityLabels.Select(static label => new InspectedLabel(
            label.Id,
            label.SiteId,
            label.Enabled,
            label.Removed,
            label.Method,
            label.ContentMarkings,
            label.Name,
            label.SetDate,
            label.ActionId))];
    }

    // ---- ODF meta.xml ----------------------------------------------------------------------------------------------------------------

    // office:document-meta / office:meta / meta:user-defined. Only the user-defined properties of the labels are read; the rest of the part is skipped.
    private static void ReadOdfMeta(XmlReader reader, OperationScope scope, CustomPropertyCollection custom)
    {
        if (reader.MoveToContent() != XmlNodeType.Element
            || !IsElement(reader, OdfNamespaces.OfficeUri, "document-meta")
            || reader.IsEmptyElement)
        {
            return;
        }

        int rootDepth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > rootDepth)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
                continue;
            }

            if (IsElement(reader, OdfNamespaces.OfficeUri, "meta"))
            {
                ReadMetaChildren(reader, scope, custom);
            }
            else
            {
                reader.Skip();
            }
        }
    }

    private static void ReadMetaChildren(XmlReader reader, OperationScope scope, CustomPropertyCollection custom)
    {
        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
            return;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
                continue;
            }

            scope.Cancellation.ThrowIfCancellationRequested();
            string? name = reader.GetAttribute("name", OdfNamespaces.MetaUri);
            if (!IsElement(reader, OdfNamespaces.MetaUri, "user-defined")
                || name is null
                || !name.StartsWith(MsipPropertyMapper.Prefix, StringComparison.OrdinalIgnoreCase)
                || name.Length > CustomPropertyCollection.MaxNameLength)
            {
                reader.Skip();
                continue;
            }

            string? type = reader.GetAttribute("value-type", OdfNamespaces.MetaUri);
            string text = ReadText(reader);
            if (!custom.Contains(name))
            {
                _ = custom.AddLoaded(name, ToValue(type, text), pid: null, linkTarget: null);
            }
        }

        // The reader is on the end tag of office:meta; the loop of the caller moves past it.
    }

    private static bool IsElement(XmlReader reader, string namespaceUri, string localName)
    {
        return string.Equals(reader.NamespaceURI, namespaceUri, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
    }

    // The value of a user-defined property by its meta:value-type. A value that is not of its type is kept as text, which the mapper then reads as a value that is not of the type of its
    // field (PS3212) instead of as a field that is absent.
    private static PropertyValue ToValue(string? type, string text)
    {
        switch (type)
        {
            case "boolean":
                return OdfBoolean.TryParse(text, out bool flag) ? PropertyValue.From(flag) : PropertyValue.From(text);
            case "float":
            case "percentage":
            case "currency":
                if (!OdfNumber.TryParseDouble(text, out double number))
                {
                    return PropertyValue.From(text);
                }

                // A whole number is an integer, so that the content bits of a label that was written as a float still read.
                return double.IsFinite(number) && number == Math.Truncate(number) && Math.Abs(number) < 9e15
                    ? PropertyValue.From((long)number)
                    : PropertyValue.From(number);
            case "date":
                if (!OdfDateTime.TryParse(text, out OdfDateTime date))
                {
                    return PropertyValue.From(text);
                }

                return PropertyValue.From(date.ToDateTimeOffset() ?? new DateTimeOffset(DateTime.SpecifyKind(date.Value, DateTimeKind.Unspecified), TimeSpan.Zero));
            default:
                // string, time and a type that is not given or not known are text.
                return PropertyValue.From(text);
        }
    }

    // The text of the element the reader is on; the reader ends after its end tag. Child elements are skipped.
    private static string ReadText(XmlReader reader)
    {
        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
            return string.Empty;
        }

        var text = new StringBuilder();
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    _ = text.Append(reader.Value);
                    _ = reader.Read();
                    break;
                case XmlNodeType.Element:
                    reader.Skip();
                    break;
                default:
                    _ = reader.Read();
                    break;
            }
        }

        _ = reader.Read();
        return text.ToString();
    }
}
