// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography.Pkcs;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>A signature in a file: its dictionary, and the bytes and the structure that its placeholders point to.</summary>
/// <param name="Dictionary">The text of the dictionary before <c>/Contents</c>.</param>
/// <param name="Covered">The bytes of the byte range.</param>
/// <param name="Contents">The DER structure without the zeros after it.</param>
/// <param name="End">The end of the byte range.</param>
internal sealed record FileSignature(string Dictionary, byte[] Covered, byte[] Contents, long End);

/// <summary>A reader of signatures that shares no code with the writer.</summary>
internal static partial class SigningKit
{
    public static byte[] Sign(PdfSignatureOptions signature, PdfExportOptions? options = null)
    {
        using Presentation deck = TestDeck.Create(2);
        foreach (Slide slide in deck.Slides)
        {
            slide.Shapes.Shapes[^1].AltText = "A bar";
        }

        return TestDeck.Export(deck, (options ?? TestDeck.Plain) with { Signature = signature }).File;
    }

    /// <summary>Finds the signatures of a file, in the order of the file.</summary>
    public static List<FileSignature> Find(byte[] file)
    {
        var result = new List<FileSignature>();
        foreach (Match match in RangePattern().Matches(ExportedPdf.Latin1(file)))
        {
            int first = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            int second = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            int rest = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);

            // The hole is the string of /Contents with its delimiters, and nothing else.
            Assert.AreEqual((byte)'<', file[first]);
            Assert.AreEqual((byte)'>', file[second - 1]);
            Assert.AreEqual(match.Groups[5].Index, first);
            byte[] contents = Convert.FromHexString(ExportedPdf.Latin1(file)[(first + 1)..(second - 1)]);
            _ = AsnDecoder.ReadEncodedValue(contents, AsnEncodingRules.BER, out _, out _, out int length);
            Assert.IsTrue(contents.AsSpan(length).IndexOfAnyExcept((byte)0) < 0);
            result.Add(new FileSignature(match.Groups[1].Value, [.. file[..first], .. file[second..(second + rest)]], contents[..length], second + rest));
        }

        return result;
    }

    /// <summary>Checks the signature of a CAdES structure against the bytes that it covers, as an application would.</summary>
    public static SignedCms Verify(FileSignature signature)
    {
        var cms = new SignedCms(new ContentInfo(signature.Covered), detached: true);
        cms.Decode(signature.Contents);
        cms.CheckSignature(verifySignatureOnly: true);
        return cms;
    }

    [GeneratedRegex(@"<<(/Type/\w+/Filter/Adobe\.PPKLite/SubFilter/[\w.]+)/ByteRange\[0 (\d+) (\d+) (\d+) *\]/Contents(<)", RegexOptions.CultureInvariant)]
    private static partial Regex RangePattern();
}
