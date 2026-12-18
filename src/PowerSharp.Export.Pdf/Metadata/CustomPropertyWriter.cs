// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Pdf.Metadata;

/// <summary>The type of a custom document property as the PDF export writes it (spec 27 FR-PDF-278; spec 07 <c>PropertyValue</c>).</summary>
internal enum PdfCustomPropertyKind
{
    /// <summary>A string; XMP value type <c>Text</c>.</summary>
    Text = 0,

    /// <summary>A whole number; XMP value type <c>Integer</c>.</summary>
    Integer,

    /// <summary>A number with a fraction; XMP value type <c>Real</c>.</summary>
    Real,

    /// <summary>A Boolean; XMP value type <c>Boolean</c>, written as <c>True</c> or <c>False</c>.</summary>
    Boolean,

    /// <summary>A date and time; XMP value type <c>Date</c>, written in ISO 8601 with the offset and without fractions of a second.</summary>
    Date,
}

/// <summary>
/// A custom document property of text, number, Boolean or date type, with the invariant text that both the information dictionary and XMP
/// carry (spec 27 FR-PDF-278). Create it with the <c>From</c> methods; the text is computed once, culture independent.
/// </summary>
/// <param name="Name">The property name; not empty.</param>
/// <param name="Kind">The type.</param>
/// <param name="Value">The invariant text of the value.</param>
internal sealed record PdfCustomProperty(string Name, PdfCustomPropertyKind Kind, string Value)
{
    /// <summary>Creates a text property.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The text.</param>
    /// <returns>The property.</returns>
    public static PdfCustomProperty FromText(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);
        return new PdfCustomProperty(name, PdfCustomPropertyKind.Text, value);
    }

    /// <summary>Creates a whole-number property.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The number.</param>
    /// <returns>The property.</returns>
    public static PdfCustomProperty FromInteger(string name, long value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new PdfCustomProperty(name, PdfCustomPropertyKind.Integer, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Creates a whole-number property from an unsigned number.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The number.</param>
    /// <returns>The property.</returns>
    public static PdfCustomProperty FromInteger(string name, ulong value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new PdfCustomProperty(name, PdfCustomPropertyKind.Integer, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Creates a real-number property; the value is written in plain decimal notation, never with an exponent.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The number.</param>
    /// <returns>The property.</returns>
    public static PdfCustomProperty FromReal(string name, decimal value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new PdfCustomProperty(name, PdfCustomPropertyKind.Real, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Creates a real-number property from a floating-point number, rounded to the 15 significant digits of the conversion to <see cref="decimal"/>.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The number; finite and within the range of <see cref="decimal"/>.</param>
    /// <returns>The property.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite or is outside the range of <see cref="decimal"/>.</exception>
    public static PdfCustomProperty FromReal(string name, double value)
    {
        if (!double.IsFinite(value) || Math.Abs(value) >= (double)decimal.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "A real property value must be finite and within the range of a decimal number.");
        }

        return FromReal(name, (decimal)value);
    }

    /// <summary>Creates a Boolean property.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The value.</param>
    /// <returns>The property.</returns>
    public static PdfCustomProperty FromBoolean(string name, bool value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new PdfCustomProperty(name, PdfCustomPropertyKind.Boolean, value ? "True" : "False");
    }

    /// <summary>Creates a date property.</summary>
    /// <param name="name">The name; not empty.</param>
    /// <param name="value">The date and its offset.</param>
    /// <returns>The property.</returns>
    public static PdfCustomProperty FromDate(string name, DateTimeOffset value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new PdfCustomProperty(name, PdfCustomPropertyKind.Date, XmpWriter.FormatDate(value));
    }
}

/// <summary>What the custom document properties add to the file.</summary>
/// <param name="InformationEntries">The additional keys of the information dictionary (PDF 1.x only; empty otherwise).</param>
/// <param name="XmpProperties">The properties of the PowerSharp custom-properties schema, in the order of the input.</param>
/// <param name="ExtensionSchemas">The declaration of that schema for the PDF/A extension schema container (PDF/A-1, 2 and 3 only; empty otherwise).</param>
internal sealed record CustomPropertyOutput(
    IReadOnlyList<PdfInfoEntry> InformationEntries,
    IReadOnlyList<XmpProperty> XmpProperties,
    IReadOnlyList<XmpExtensionSchema> ExtensionSchemas);

/// <summary>
/// Maps the custom document properties to the information dictionary and to XMP (spec 27 FR-PDF-278, FR-PDF-299): additional keys of the
/// information dictionary for PDF 1.x, and properties of the PowerSharp custom-properties schema in XMP, which PDF/A-1, 2 and 3 need
/// declared with the extension schema container (<c>pdfaExtension:schemas</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Information dictionary.</b> The key is the property name, the value a text string holding the invariant text of the value (a
/// number in plain decimal notation, a Boolean as <c>True</c> or <c>False</c>, a date as ISO 8601). A property whose name is a standard
/// key (<see cref="InfoDictionaryWriter.IsStandardKey"/>), is longer than 127 UTF-8 bytes, is not valid Unicode text or contains U+0000
/// has no information key; its XMP property is still written. A text property with an empty value has none either (FR-PDF-270 omits empty
/// values). The first of two properties with the same name wins.
/// </para>
/// <para>
/// <b>XMP.</b> The namespace is <see cref="SchemaNamespace"/> and the prefix <see cref="SchemaPrefix"/>. An XMP property name must be an
/// XML name, which a property name need not be, so <see cref="EncodeName"/> spells every character outside <c>A-Z a-z 0-9 - . _</c> as
/// <c>_xHHHH_</c> (the UTF-16 code unit in upper-case hexadecimal), also an underscore that starts such a spelling, a first character that
/// is a digit, a hyphen or a dot, and a first character that would make the name start with <c>xml</c>. The spelling is one to one, so two
/// names never collide. The extension schema declares every property as external with the value type of its kind.
/// </para>
/// </remarks>
internal static class CustomPropertyWriter
{
    /// <summary>The namespace URI of the PowerSharp custom-properties schema.</summary>
    public const string SchemaNamespace = "http://schemas.powersharp.dev/2026/pdf/custom-properties/";

    /// <summary>The preferred prefix of the schema.</summary>
    public const string SchemaPrefix = "powersharp";

    /// <summary>The description of the schema in the extension schema container.</summary>
    public const string SchemaDescription = "PowerSharp custom document properties";

    private const int MaxKeyBytes = 127;
    private const string HexDigits = "0123456789ABCDEF";

    /// <summary>Builds the information keys, the XMP properties and the schema declaration of a list of custom properties.</summary>
    /// <param name="properties">The properties in document order.</param>
    /// <param name="writeInformation"><see langword="true"/> for PDF 1.x, whose information dictionary carries them (PDF 2.0 and PDF/A-4 carry only XMP).</param>
    /// <param name="declareExtensionSchema"><see langword="true"/> for PDF/A-1, 2 and 3.</param>
    /// <returns>The three lists; each is empty when there is nothing for it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> or one of its items is <see langword="null"/>.</exception>
    public static CustomPropertyOutput Build(IReadOnlyList<PdfCustomProperty> properties, bool writeInformation, bool declareExtensionSchema)
    {
        ArgumentNullException.ThrowIfNull(properties);
        List<PdfInfoEntry> information = [];
        List<XmpProperty> xmp = new(properties.Count);
        List<XmpExtensionProperty> declared = new(properties.Count);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (PdfCustomProperty property in properties)
        {
            ArgumentNullException.ThrowIfNull(property);
            ArgumentException.ThrowIfNullOrEmpty(property.Name);
            ArgumentNullException.ThrowIfNull(property.Value);
            if (!names.Add(property.Name))
            {
                continue;
            }

            string encoded = EncodeName(property.Name);
            xmp.Add(new XmpProperty(SchemaNamespace, SchemaPrefix, encoded, property.Value));
            declared.Add(new XmpExtensionProperty(encoded, ValueTypeOf(property.Kind), "external", "Custom document property " + property.Name));
            if (writeInformation && property.Value.Length != 0 && IsWritableKey(property.Name))
            {
                information.Add(new PdfInfoEntry(property.Name, property.Value));
            }
        }

        IReadOnlyList<XmpExtensionSchema> schemas = declareExtensionSchema && declared.Count > 0
            ? [new XmpExtensionSchema(SchemaDescription, SchemaNamespace, SchemaPrefix, declared)]
            : [];
        return new CustomPropertyOutput(information, xmp, schemas);
    }

    /// <summary>
    /// Builds the extension schema declarations for properties that an export extension adds (FR-PDF-299, FR-PDF-286): one schema for each
    /// namespace in the order of its first property, with every property declared as external <c>Text</c>.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <returns>The schemas; empty for no properties.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> or one of its items is <see langword="null"/>.</exception>
    public static IReadOnlyList<XmpExtensionSchema> DeclareTextSchemas(IReadOnlyList<XmpProperty> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        List<string> order = [];
        Dictionary<string, (string Prefix, List<XmpExtensionProperty> Properties)> byNamespace = new(StringComparer.Ordinal);
        foreach (XmpProperty property in properties)
        {
            ArgumentNullException.ThrowIfNull(property);
            if (!byNamespace.TryGetValue(property.NamespaceUri, out (string Prefix, List<XmpExtensionProperty> Properties) schema))
            {
                schema = (property.Prefix, []);
                byNamespace.Add(property.NamespaceUri, schema);
                order.Add(property.NamespaceUri);
            }

            schema.Properties.Add(new XmpExtensionProperty(property.Name, "Text", "external", "Property " + property.Name + " added by an export extension"));
        }

        List<XmpExtensionSchema> schemas = new(order.Count);
        foreach (string uri in order)
        {
            (string prefix, List<XmpExtensionProperty> declared) = byNamespace[uri];
            schemas.Add(new XmpExtensionSchema("Properties added by an export extension (" + prefix + ")", uri, prefix, declared));
        }

        return schemas;
    }

    /// <summary>Spells a property name as an XMP property name (an XML name made of <c>A-Z a-z 0-9 - . _</c>); the spelling is one to one.</summary>
    /// <param name="name">The property name; not empty.</param>
    /// <returns>The XMP name.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty.</exception>
    public static string EncodeName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        StringBuilder builder = new(name.Length + 8);
        for (int index = 0; index < name.Length; index++)
        {
            char c = name[index];
            bool letter = c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
            bool digit = c is >= '0' and <= '9';
            bool plain = letter || digit || c is '-' or '.' or '_';
            if (index == 0)
            {
                // An XML name starts with a letter or an underscore, and the name of an XMP property must not start with "xml" in any case.
                plain = letter || c == '_';
                if (plain && StartsWithXml(name))
                {
                    plain = false;
                }
            }

            if (c == '_' && StartsEscape(name, index))
            {
                plain = false;
            }

            if (plain)
            {
                builder.Append(c);
            }
            else
            {
                AppendEscape(builder, c);
            }
        }

        return builder.ToString();
    }

    private static string ValueTypeOf(PdfCustomPropertyKind kind)
    {
        return kind switch
        {
            PdfCustomPropertyKind.Integer => "Integer",
            PdfCustomPropertyKind.Real => "Real",
            PdfCustomPropertyKind.Boolean => "Boolean",
            PdfCustomPropertyKind.Date => "Date",
            _ => "Text",
        };
    }

    // The key must be a name that PDF can write (valid Unicode, no zero byte, at most 127 bytes in UTF-8) and not a standard key.
    private static bool IsWritableKey(string name)
    {
        if (InfoDictionaryWriter.IsStandardKey(name) || name.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetByteCount(name) <= MaxKeyBytes;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static bool StartsWithXml(string name)
    {
        return name.StartsWith("xml", StringComparison.OrdinalIgnoreCase);
    }

    // True for "_x" + four upper-case hexadecimal digits + "_" at the index, the shape of an escape that EncodeName writes.
    private static bool StartsEscape(string name, int index)
    {
        if (index + 7 > name.Length || name[index + 1] != 'x' || name[index + 6] != '_')
        {
            return false;
        }

        for (int digit = index + 2; digit < index + 6; digit++)
        {
            if (!(name[digit] is (>= '0' and <= '9') or (>= 'A' and <= 'F')))
            {
                return false;
            }
        }

        return true;
    }

    private static void AppendEscape(StringBuilder builder, char c)
    {
        builder.Append("_x");
        builder.Append(HexDigits[(c >> 12) & 0xF]);
        builder.Append(HexDigits[(c >> 8) & 0xF]);
        builder.Append(HexDigits[(c >> 4) & 0xF]);
        builder.Append(HexDigits[c & 0xF]);
        builder.Append('_');
    }
}
