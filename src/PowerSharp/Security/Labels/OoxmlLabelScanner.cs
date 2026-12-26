// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Security;

/// <summary>
/// Lists the sensitivity labels of an unencrypted OOXML package without loading the presentation (spec 32 section 6.5, FR-SEC-188): it reads the label metadata part and the
/// <c>MSIP_Label_*</c> properties of the custom properties part, the two parts that carry labels, and no other part, so no slide, layout, master or media part is opened.
/// </summary>
/// <remarks>
/// The label metadata part is read by the rules of <see cref="LabelInfoReader"/> (a label with a malformed identifier, method or flag, or one that repeats an earlier pair of ID and tenant,
/// is not a label and is reported with PS3212), and the legacy properties are merged in by <see cref="MsipPropertyMapper"/>, so an inspected label is the one a load would give. The
/// custom properties part is scanned for string, Boolean, integer and date values of the properties whose name starts with <c>MSIP_Label_</c>; every other property is skipped unread.
/// </remarks>
internal static class OoxmlLabelScanner
{
    internal const string ClassificationLabelsRelationshipType = "http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels";
    private const string CustomPropertiesRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties";

    /// <summary>Lists the labels of a package.</summary>
    /// <param name="package">The opened package; its package relationships name the two parts.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="hasLabelPart">Whether the package has a label metadata part (a relationship of the label type), also when it holds no label.</param>
    /// <returns>The labels in file order, or an empty list when the package has none.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The package has more labels or custom properties than the limits allow.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<InspectedLabel> Read(OpcPackage package, OperationScope scope, out bool hasLabelPart)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);

        var settings = new SecuritySettings();
        Relationship? labelRelationship = package.Relationships.GetByType(ClassificationLabelsRelationshipType).FirstOrDefault();
        hasLabelPart = labelRelationship is not null;
        if (labelRelationship?.ResolvedTarget is { } labelName && package.GetPart(labelName) is { } labelPart)
        {
            try
            {
                ReadLabelPart(labelPart, scope, settings);
            }
            catch (XmlException exception)
            {
                // A part that is not well-formed gives no labels at all, as a load keeps it uninterpreted (PS2103).
                settings.SensitivityLabels.Clear();
                ReportUnreadable(scope, labelPart, exception);
            }
        }

        var properties = new DocumentProperties();
        properties.Custom.MaxCount = scope.Limits.MaxCustomProperties;
        if (package.Relationships.GetByType(CustomPropertiesRelationshipType).FirstOrDefault()?.ResolvedTarget is { } customName
            && package.GetPart(customName) is { } customPart)
        {
            try
            {
                ReadCustomProperties(customPart, scope, properties.Custom);
            }
            catch (XmlException exception)
            {
                properties.Custom.Clear();
                ReportUnreadable(scope, customPart, exception);
            }
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        _ = MsipPropertyMapper.Read(settings, properties.Custom, labelInfoPartExists: hasLabelPart, scope.Diagnostics);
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

    private static void ReportUnreadable(OperationScope scope, OpcPart part, XmlException exception)
    {
        scope.Diagnostics.Report(
            DiagnosticDescriptors.PartUnreadable,
            new DiagnosticLocation(PartName: part.Name.ToString(), Line: exception.LineNumber, Column: exception.LinePosition));
    }

    // The part is read as a stream of nodes: nothing but the label elements and their attributes is looked at.
    private static void ReadLabelPart(OpcPart part, OperationScope scope, SecuritySettings settings)
    {
        string partName = part.Name.ToString();
        using Stream stream = part.OpenRead();
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, partName);
        if (reader.MoveToContent() != XmlNodeType.Element
            || !string.Equals(reader.NamespaceURI, LabelInfoReader.Namespace, StringComparison.Ordinal)
            || !string.Equals(reader.LocalName, LabelInfoReader.LabelListName, StringComparison.Ordinal)
            || reader.IsEmptyElement)
        {
            return;
        }

        int rootDepth = reader.Depth;
        int index = 0;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > rootDepth)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
                continue;
            }

            scope.Cancellation.ThrowIfCancellationRequested();
            if (string.Equals(reader.NamespaceURI, LabelInfoReader.Namespace, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, LabelInfoReader.LabelName, StringComparison.Ordinal)
                && !TryAddLabel(reader, settings))
            {
                scope.Diagnostics.Report(
                    DiagnosticDescriptors.MalformedSensitivityLabelPreservedAndIgnored,
                    new DiagnosticLocation(PartName: partName),
                    deduplicationKey: "PS3212:" + index.ToString(CultureInfo.InvariantCulture));
            }

            index++;
            reader.Skip();
        }
    }

    // The rules of LabelInfoReader: id, siteId, enabled and method are required, contentBits and removed are optional, and a pair of ID and tenant is a label once.
    private static bool TryAddLabel(XmlReader reader, SecuritySettings settings)
    {
        string? bitsText = reader.GetAttribute("contentBits");
        string? removedText = reader.GetAttribute("removed");
        uint bits = 0;
        bool removed = false;
        if ((bitsText is not null && !LabelInfoReader.TryParseBits(bitsText, out bits))
            || (removedText is not null && !LabelInfoReader.TryParseBoolean(removedText, out removed))
            || !LabelInfoReader.TryParseMethod(reader.GetAttribute("method"), out LabelAssignmentMethod method)
            || !LabelInfoReader.TryParseBoolean(reader.GetAttribute("enabled"), out bool enabled)
            || !SensitivityLabel.TryParseIdentifier(reader.GetAttribute("id"), out Guid id)
            || !SensitivityLabel.TryParseIdentifier(reader.GetAttribute("siteId"), out Guid siteId))
        {
            return false;
        }

        return settings.SensitivityLabels.AddLoaded(id, siteId, enabled, removed, method, (ContentMarkings)(bits & LabelInfoReader.ModelBits)) is not null;
    }

    // Only the properties of the labels are read; the rest of the part, which can be large, is skipped.
    private static void ReadCustomProperties(OpcPart part, OperationScope scope, CustomPropertyCollection custom)
    {
        using Stream stream = part.OpenRead();
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, part.Name.ToString());
        if (reader.MoveToContent() != XmlNodeType.Element
            || !string.Equals(reader.NamespaceURI, DocPropertiesXml.CustomNamespace, StringComparison.Ordinal)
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

            scope.Cancellation.ThrowIfCancellationRequested();
            string? rawName = reader.GetAttribute("name");
            if (!string.Equals(reader.NamespaceURI, DocPropertiesXml.CustomNamespace, StringComparison.Ordinal)
                || !string.Equals(reader.LocalName, "property", StringComparison.Ordinal)
                || rawName is null
                || !rawName.StartsWith(MsipPropertyMapper.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                reader.Skip();
                continue;
            }

            string name = OoxmlValues.DecodeXstring(rawName).Value;
            PropertyValue? value = ReadProperty(reader);
            if (value is { } read && name.Length is > 0 and <= CustomPropertyCollection.MaxNameLength && !custom.Contains(name))
            {
                _ = custom.AddLoaded(name, read, pid: null, linkTarget: null);
            }

            // ReadProperty leaves the reader on the end tag of the property, or on the property when it is empty.
            _ = reader.Read();
        }
    }

    private static PropertyValue? ReadProperty(XmlReader reader)
    {
        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            return null;
        }

        PropertyValue? value = null;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element || value is not null)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else
                {
                    _ = reader.Read();
                }

                continue;
            }

            bool isVariant = string.Equals(reader.NamespaceURI, DocPropertiesXml.VariantTypesNamespace, StringComparison.Ordinal);
            string kind = reader.LocalName;
            if (!isVariant)
            {
                reader.Skip();
                continue;
            }

            value = ToValue(kind, ReadText(reader));
        }

        return value;
    }

    private static PropertyValue? ToValue(string kind, string text)
    {
        switch (kind)
        {
            case "lpwstr":
            case "lpstr":
            case "bstr":
                return PropertyValue.From(OoxmlValues.DecodeXstring(text).Value);
            case "bool":
                return LabelInfoReader.TryParseBoolean(text, out bool flag) ? PropertyValue.From(flag) : null;
            case "i4":
            case "int":
                return int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int signed) ? PropertyValue.From(signed) : null;
            case "ui4":
            case "uint":
                return LabelInfoReader.TryParseBits(text, out uint unsigned) ? PropertyValue.From(unsigned) : null;
            case "filetime":
            case "date":
                return DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset date) ? PropertyValue.From(date) : null;
            default:
                return null;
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
