// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>Checks the bytes of a finished file against rules of ISO 19005, apart from the checker of the exporter.</summary>
internal static partial class ProfileFile
{
    private static readonly XNamespace s_pdfaId = "http://www.aiim.org/pdfa/ns/id/";
    private static readonly XNamespace s_pdfuaId = "http://www.aiim.org/pdfua/ns/id/";

    /// <summary>Asserts what a PDF/A-1, PDF/A-2 or PDF/A-3 file must have and must not have. The file has no object streams.</summary>
    public static void AssertPdfA(byte[] file, int part, string conformance)
    {
        string name = "PDF/A-" + part.ToString(CultureInfo.InvariantCulture) + conformance;
        string text = ExportedPdf.Latin1(file);

        // The six letters before the plus sign of a font subset come from a hash of the font, so they can spell the start of any key, such as /AANQRA+Arial.
        string objects = SubsetTagPattern().Replace(StreamPattern().Replace(text, "stream endstream"), "/");
        Assert.StartsWith(part == 1 ? "%PDF-1.4" : "%PDF-1.7", text);

        // ISO 19005 section 6.1.2: four bytes above 127 in a comment on the second line.
        string second = text[(text.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        Assert.IsTrue(second[0] == '%' && second[1..5].All(static c => c > 127), name);
        Assert.Contains("/ID", objects);
        foreach (string forbidden in (string[])["/Encrypt", "/JavaScript", "/JS", "/AA", "/LZWDecode", "/OPI", "/TR ", "/Alternates", "/Interpolate true", "/DeviceCMYK", "/FFilter"])
        {
            Assert.DoesNotContain(forbidden, objects, name);
        }

        XElement xmp = MetadataFiles.Description(file);
        Assert.AreEqual(part.ToString(CultureInfo.InvariantCulture), xmp.Element(s_pdfaId + "part")?.Value ?? xmp.Attribute(s_pdfaId + "part")?.Value);
        Assert.AreEqual(conformance, xmp.Element(s_pdfaId + "conformance")?.Value ?? xmp.Attribute(s_pdfaId + "conformance")?.Value);

        string catalog = ExportedPdf.ObjectBody(file, 1);
        Match intent = IntentPattern().Match(catalog);
        Assert.IsTrue(intent.Success, name + " has no output intent: " + catalog);
        string body = ExportedPdf.ObjectBody(file, Number(intent.Groups[1].Value));
        Assert.Contains("/S/GTS_PDFA1", body);
        int profile = Number(ProfilePattern().Match(body).Groups[1].Value);
        byte[] icc = ExportedPdf.TopLevelStreams(file).Single(stream => stream.Number == profile).Data;
        Assert.IsTrue(icc[8] <= (part == 1 ? 2 : 4), "The ICC profile is of version " + icc[8].ToString(CultureInfo.InvariantCulture));
        CollectionAssert.AreEqual("RGB "u8.ToArray(), icc[16..20]);
        Assert.DoesNotContain("/Metadata/Filter", objects, "A filter on the metadata");

        foreach (Match font in DescriptorPattern().Matches(objects))
        {
            Assert.Contains("/FontFile", font.Value, name + " has a font that is not embedded.");
        }

        if (conformance != "B")
        {
            foreach (Match font in CompositePattern().Matches(objects))
            {
                Assert.Contains("/ToUnicode", font.Value, name);
            }
        }

        if (part == 1)
        {
            foreach (string later in (string[])["/SMask", "/S/Transparency", "/ObjStm", "/Type/XRef", "/OCProperties", "/JPXDecode", "/EmbeddedFile"])
            {
                Assert.DoesNotContain(later, objects, name);
            }

            foreach (Match alpha in AlphaPattern().Matches(objects))
            {
                Assert.AreEqual("1", alpha.Groups[1].Value, name + " has transparency.");
            }

            foreach (Match mode in BlendPattern().Matches(objects))
            {
                Assert.AreEqual("Normal", mode.Groups[1].Value);
            }
        }

        if (conformance == "A")
        {
            AssertTagged(catalog);
        }
    }

    /// <summary>Asserts what the catalog and the metadata of a PDF/UA-1 file must have (ISO 14289-1 sections 5 and 7.1).</summary>
    public static void AssertPdfUa1(byte[] file)
    {
        string catalog = ExportedPdf.ObjectBody(file, 1);
        AssertTagged(catalog);
        Assert.Contains("/DisplayDocTitle true", catalog);
        XElement xmp = MetadataFiles.Description(file);
        Assert.AreEqual("1", xmp.Element(s_pdfuaId + "part")?.Value ?? xmp.Attribute(s_pdfuaId + "part")?.Value);
        Assert.IsNotNull(xmp.Element(MetadataFiles.Dc + "title"));
    }

    private static void AssertTagged(string catalog)
    {
        Assert.Contains("/StructTreeRoot ", catalog);
        Assert.Contains("/Marked true", catalog);
        Assert.Contains("/Lang(", catalog);
    }

    private static int Number(string text)
    {
        return int.Parse(text, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("stream\r?\n.*?endstream", RegexOptions.Singleline)]
    private static partial Regex StreamPattern();

    [GeneratedRegex("/[A-Z]{6}\\+")]
    private static partial Regex SubsetTagPattern();

    [GeneratedRegex("/OutputIntents ?\\[(\\d+) 0 R\\]")]
    private static partial Regex IntentPattern();

    [GeneratedRegex("/DestOutputProfile (\\d+) 0 R")]
    private static partial Regex ProfilePattern();

    [GeneratedRegex("/Type/FontDescriptor.*?endobj", RegexOptions.Singleline)]
    private static partial Regex DescriptorPattern();

    [GeneratedRegex("/Subtype/Type0.*?endobj", RegexOptions.Singleline)]
    private static partial Regex CompositePattern();

    [GeneratedRegex("/(?:CA|ca) ([\\d.]+)")]
    private static partial Regex AlphaPattern();

    [GeneratedRegex("/BM/(\\w+)")]
    private static partial Regex BlendPattern();
}
