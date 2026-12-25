// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Writes a distinguished name as the string of <c>ds:X509IssuerName</c> (XML Signature 1.1 clause 4.5.4.1, RFC 4514). Written here because the text of
/// <see cref="X500DistinguishedName"/> differs between platforms and does not escape as RFC 4514 does.
/// </summary>
internal static class DistinguishedNameText
{
    /// <summary>Formats a name.</summary>
    /// <param name="name">The name of a loaded certificate.</param>
    /// <returns>The relative names, the last of the encoding first.</returns>
    internal static string Format(X500DistinguishedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        AsnReader sequence = new AsnReader(name.RawData, AsnEncodingRules.BER).ReadSequence();
        var relative = new List<string>();
        while (sequence.HasData)
        {
            AsnReader set = sequence.ReadSetOf(skipSortOrderValidation: true);
            var attributes = new List<string>();
            while (set.HasData)
            {
                AsnReader attribute = set.ReadSequence();
                string oid = attribute.ReadObjectIdentifier();
                string? keyword = Keyword(oid);
                Asn1Tag tag = attribute.PeekTag();

                // RFC 4514 clause 2.4: a type without a short name, and a value that is not a string, are written as '#' and the hex of the encoding.
                attributes.Add(keyword is not null && IsText(tag)
                    ? keyword + "=" + Escape(attribute.ReadCharacterString((UniversalTagNumber)tag.TagValue))
                    : (keyword ?? oid) + "=#" + Convert.ToHexString(attribute.ReadEncodedValue().Span));
            }

            relative.Add(string.Join('+', attributes));
        }

        relative.Reverse();
        return string.Join(',', relative);
    }

    private static string? Keyword(string oid)
    {
        return oid switch
        {
            "2.5.4.3" => "CN",
            "2.5.4.6" => "C",
            "2.5.4.7" => "L",
            "2.5.4.8" => "ST",
            "2.5.4.9" => "STREET",
            "2.5.4.10" => "O",
            "2.5.4.11" => "OU",
            "0.9.2342.19200300.100.1.1" => "UID",
            "0.9.2342.19200300.100.1.25" => "DC",
            _ => null,
        };
    }

    private static bool IsText(Asn1Tag tag)
    {
        return tag.TagClass == TagClass.Universal && (UniversalTagNumber)tag.TagValue is UniversalTagNumber.UTF8String
            or UniversalTagNumber.PrintableString or UniversalTagNumber.IA5String or UniversalTagNumber.BMPString or UniversalTagNumber.T61String
            or UniversalTagNumber.NumericString or UniversalTagNumber.VisibleString;
    }

    private static string Escape(string value)
    {
        var text = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c < ' ' || c is '\u007F' or '\uFFFE' or '\uFFFF')
            {
                // Characters that XML cannot hold, or that would be changed on the way, as the hex of their UTF-8 bytes.
                foreach (byte octet in Encoding.UTF8.GetBytes(value, i, 1))
                {
                    text.Append('\\').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
                }

                continue;
            }

            if (c is '"' or '+' or ',' or ';' or '<' or '>' or '\\' || (c == '#' && i == 0) || (c == ' ' && (i == 0 || i == value.Length - 1)))
            {
                text.Append('\\');
            }

            text.Append(c);
        }

        return text.ToString();
    }
}
