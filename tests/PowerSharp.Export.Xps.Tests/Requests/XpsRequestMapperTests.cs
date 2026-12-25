// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Xps.Requests;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Requests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-XPS-110")]
public sealed class XpsRequestMapperTests
{
    // What a request does not have on purpose: the export request itself has the first three, the host gives the others.
    private static readonly string[] s_notInRequests = ["Pages", "Layout", "SlideFrame", "Rendering", "Runtime"];

    // One value for every member that differs from the default.
    private const string Everything = """
        {
          "variant":"oxps",
          "fonts":{"embedding":"full","obfuscate":false,"restricted":"error","syntheticBold":"styleSimulation"},
          "images":{"jpegQuality":60,"passThroughJpeg":false,"sufficientResolution":150,"metafilesAsPng":true,"metafileRasterDpi":200,"rasterIslandDpi":150},
          "documentOutline":false,"thumbnail":{"maxLongEdge":128,"format":"jpeg"},"coreProperties":false,"reuseSharedContent":true,"zipCompression":"smallest"
        }
        """;

    [TestMethod]
    public void EveryOption_HasAMemberInTheRequest_ThatSetsIt()
    {
        XpsExportOptions options = Map(Everything, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        options.Validate();
        var missing = new List<string>();
        Compare(options, new XpsExportOptions(), string.Empty, missing);
        Compare(options.Fonts, new XpsFontOptions(), "Fonts.", missing);
        Compare(options.Images, new XpsImageOptions(), "Images.", missing);
        Compare(options.Thumbnail!, new XpsThumbnailOptions(), "Thumbnail.", missing);
        Assert.IsEmpty(missing, "An option without a member in XpsExportRequest, or one that the mapper leaves out: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryMember_HasTheMeaningOfItsOption()
    {
        XpsExportOptions options = Map(Everything, out _);
        Assert.AreEqual(XpsVariant.OpenXps, options.Variant);
        Assert.AreEqual(new XpsFontOptions { Embedding = XpsFontEmbedding.Full, Obfuscate = false, Restricted = RestrictedFontHandling.Error, SyntheticBold = XpsSyntheticBold.StyleSimulation }, options.Fonts);
        Assert.AreEqual(new XpsThumbnailOptions(128, ThumbnailFormat.Jpeg), options.Thumbnail);
        Assert.AreEqual(CompressionLevel.SmallestSize, options.ZipCompression);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{}")]
    [DataRow("""{"fonts":{},"images":{},"thumbnail":{}}""")]
    public void MissingMembers_KeepTheDefaults(string? json)
    {
        var errors = new List<OpError>();
        XpsExportOptions options = XpsRequestMapper.Map(json is null ? null : JsonElement.Parse(json), errors);
        Assert.IsEmpty(errors);
        Assert.IsFalse(options.IsVariantSet, "The extension of the target can still decide.");
        Assert.AreEqual(new XpsExportOptions { Rendering = options.Rendering, Runtime = options.Runtime }, options);
    }

    [TestMethod]
    public void ExplicitNull_IsNotAMissingMember()
    {
        XpsExportOptions options = Map("""{"thumbnail":null,"images":{"sufficientResolution":null}}""", out List<OpError> errors);
        Assert.IsEmpty(errors);
        Assert.IsNull(options.Thumbnail);
        Assert.IsNull(options.Images.SufficientResolution);
    }

    [TestMethod]
    [DataRow("""{"images":{"jpegQuality":0}}""", "/xps/images/jpegQuality")]
    [DataRow("""{"images":{"jpegQuality":101}}""", "/xps/images/jpegQuality")]
    [DataRow("""{"images":{"sufficientResolution":35}}""", "/xps/images/sufficientResolution")]
    [DataRow("""{"images":{"sufficientResolution":2401}}""", "/xps/images/sufficientResolution")]
    [DataRow("""{"images":{"metafileRasterDpi":71}}""", "/xps/images/metafileRasterDpi")]
    [DataRow("""{"images":{"rasterIslandDpi":1201}}""", "/xps/images/rasterIslandDpi")]
    [DataRow("""{"thumbnail":{"maxLongEdge":31}}""", "/xps/thumbnail/maxLongEdge")]
    [DataRow("""{"thumbnail":{"maxLongEdge":1025}}""", "/xps/thumbnail/maxLongEdge")]
    public void ValueOutsideItsRange_IsRefusedWithItsPlace(string json, string place)
    {
        AssertError(json, PsaCodes.ValueOutOfRange, place);
    }

    [TestMethod]
    [DataRow("""{"varient":"oxps"}""", "/xps/varient")]
    [DataRow("""{"variant":"pdf"}""", "/xps/variant")]
    [DataRow("""{"fonts":{"embedding":"none"}}""", "/xps/fonts/embedding")]
    [DataRow("""{"fonts":{"restricted":"ignore"}}""", "/xps/fonts/restricted")]
    [DataRow("""{"fonts":{"syntheticBold":"none"}}""", "/xps/fonts/syntheticBold")]
    [DataRow("""{"thumbnail":{"format":"gif"}}""", "/xps/thumbnail/format")]
    [DataRow("""{"thumbnail":{"size":3}}""", "/xps/thumbnail/size")]
    [DataRow("""{"zipCompression":"best"}""", "/xps/zipCompression")]
    [DataRow("""{"documentOutline":"yes"}""", "/xps/documentOutline")]
    public void WrongMember_IsRefusedWithItsPlace(string json, string place)
    {
        AssertError(json, PsaCodes.SchemaViolation, place);
    }

    private static void AssertError(string json, string code, string place)
    {
        _ = Map(json, out List<OpError> errors);
        Assert.HasCount(1, errors, string.Join('\n', errors));
        Assert.AreEqual(code, errors[0].Code, errors[0].ToString());
        Assert.AreEqual(place, errors[0].JsonPointer);
    }

    private static XpsExportOptions Map(string json, out List<OpError> errors)
    {
        errors = [];
        return XpsRequestMapper.Map(JsonElement.Parse(json), errors);
    }

    private static void Compare(object made, object standard, string prefix, List<string> missing)
    {
        foreach (PropertyInfo property in made.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string name = prefix + property.Name;
            if (!s_notInRequests.Contains(name) && Equals(property.GetValue(made), property.GetValue(standard)))
            {
                missing.Add(name);
            }
        }
    }
}
