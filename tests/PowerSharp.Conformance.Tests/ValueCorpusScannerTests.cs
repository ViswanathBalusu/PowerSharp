// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Conformance.SimpleValues;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of the value scan with a corpus of three files: a Transitional one, a Strict one, and one with values that no codec takes (T04.12.01, TR-CORE-006).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-CORE-006")]
public sealed class ValueCorpusScannerTests
{
    // Placed in the shape tree of a slide; {0} is the namespace of DrawingML, {1} that of PresentationML.
    private static readonly CompositeFormat s_shape = CompositeFormat.Parse("<p:sp xmlns:p='{1}' xmlns:a='{0}'><p:nvSpPr><p:cNvPr id='7' name='s'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm rot='{2}'><a:off x='1' y='2'/><a:ext cx='3' cy='4'/></a:xfrm>"
        + "<a:prstGeom prst='rect'/><a:solidFill><a:schemeClr val='{3}'><a:lumMod val='{4}'/></a:schemeClr></a:solidFill><a:ln w='{5}'/></p:spPr></p:sp>");

    [TestMethod]
    public void TransitionalFile_IsCountedByTypeAndStatus()
    {
        ValueScanResult result = Scan(MinimalPptxVariant.Transitional, "60000", "accent1", "75000", "12700");

        Assert.IsEmpty(result.Invalid);
        Assert.AreEqual(1, result.Counts[("ST_Angle", ValueParseStatus.Ok)] + result.Counts.GetValueOrDefault(("ST_PositiveFixedAngle", ValueParseStatus.Ok)) - Scan(MinimalPptxVariant.Transitional).Counts.GetValueOrDefault(("ST_PositiveFixedAngle", ValueParseStatus.Ok)));
        Assert.AreEqual(1, result.Counts[("color schemeClr", ValueParseStatus.Ok)] - Scan(MinimalPptxVariant.Transitional).Counts.GetValueOrDefault(("color schemeClr", ValueParseStatus.Ok)));
        Assert.IsEmpty(result.Undeclared);
    }

    [TestMethod]
    public void StrictFile_IsReadWithTheStrictSyntax()
    {
        Assert.IsEmpty(Scan(MinimalPptxVariant.Strict, "60000", "accent1", "75%", "12700").Invalid);

        ValueScanResult integers = Scan(MinimalPptxVariant.Strict, "60000", "accent1", "75000", "12700");
        Assert.IsTrue(integers.Counts.Any(static row => row.Key.Type.EndsWith("Percentage", StringComparison.Ordinal) && row.Key.Status == ValueParseStatus.NonCanonical), integers.ToReport());
    }

    [TestMethod]
    public void MalformedFile_NamesEveryInvalidValue()
    {
        ValueScanResult result = Scan(MinimalPptxVariant.Transitional, "north", "accent9", "much", "thin");

        CollectionAssert.AreEquivalent(
            (string[])["xfrm/@rot=north", "schemeClr=accent9", "lumMod/@val=much", "ln/@w=thin"],
            result.Invalid.Select(static invalid => invalid.Place + "=" + invalid.Value).ToArray());
        Assert.IsTrue(result.Invalid.All(static invalid => invalid.Part == "ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void EveryBranchOfABlock_IsScanned()
    {
        string wrong = string.Format(CultureInfo.InvariantCulture, s_shape, MinimalPptx.GetDrawingMlNamespace(MinimalPptxVariant.Transitional), MinimalPptx.GetPresentationMlNamespace(MinimalPptxVariant.Transitional), "x", "accent1", "0", "1");
        ValueScanResult result = Scan("<mc:AlternateContent xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006'><mc:Choice Requires='q' xmlns:q='urn:q'>" + wrong + "</mc:Choice><mc:Fallback>" + wrong + "</mc:Fallback></mc:AlternateContent>", MinimalPptxVariant.Transitional);

        Assert.HasCount(2, result.Invalid);
    }

    private static ValueScanResult Scan(MinimalPptxVariant variant, params string[] values)
    {
        return Scan(values.Length == 0 ? string.Empty : string.Format(CultureInfo.InvariantCulture, s_shape, [MinimalPptx.GetDrawingMlNamespace(variant), MinimalPptx.GetPresentationMlNamespace(variant), .. values]), variant);
    }

    private static ValueScanResult Scan(string shape, MinimalPptxVariant variant)
    {
        var scanner = new ValueCorpusScanner(SchemaAssert.RequireSchemas());
        string slide = MinimalPptx.GetPartXml(variant, MinimalPptx.SlidePartName);
        using var package = new MemoryStream();
        package.Write(MinimalPptx.Build(variant));
        using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(MinimalPptx.SlidePartName[1..])!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(MinimalPptx.SlidePartName[1..]).Open());
            writer.Write(slide.Insert(slide.IndexOf("</p:spTree>", StringComparison.Ordinal), shape));
        }

        return scanner.Scan(package.ToArray());
    }
}
