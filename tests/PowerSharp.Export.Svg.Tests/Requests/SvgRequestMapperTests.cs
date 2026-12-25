// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Svg.Requests;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Requests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SVG-150")]
public sealed class SvgRequestMapperTests
{
    // What a request does not have on purpose: code (callbacks, handlers, URLs), and what the export request itself or the host has.
    private static readonly string[] s_notInRequests =
    [
        "Pages", "Layout", "Svg.Resources", "Svg.ResourceUrl", "Svg.Callbacks", "Svg.AllowEventAttributes", "Svg.Rendering", "Svg.Runtime", "Emf.Rendering", "Emf.Runtime",
    ];

    // One value for every member that differs from the default.
    private const string Everything = """
        {
          "preset":"default","profile":"svg2","text":"outlines","fonts":"link","effects":"drop","images":"external",
          "size":{"unit":"mm","emSizePoints":10,"pixelsPerInch":72},
          "responsive":true,"accessibility":false,"deleteCroppedAreas":false,"splitRectGradients":false,"metafilesAsImages":true,
          "jpegQuality":60,"sufficientResolution":150,"metafileRasterDpi":200,"rasterIslandDpi":150,"idPrefix":"a_","coordinateDecimals":1,
          "fileNamePattern":"page{0}.svg","sharedResources":false,"shapeExport":{"useFrameSize":true,"useFrameRotation":false}
        }
        """;

    private const string EverythingOfEmf = """
        {
          "mode":"gdiOnly","text":"glyphs","referenceDpi":300,"rasterIslandDpi":150,"images":"jpeg","jpegQuality":60,"sufficientResolution":150,"description":"D",
          "fileNamePattern":"page{0}.emf","shapeExport":{"useFrameSize":true,"useFrameRotation":false}
        }
        """;

    [TestMethod]
    public void EveryOption_HasAMemberInTheRequest_ThatSetsIt()
    {
        SvgDeckOptions deck = Map(Everything, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        var missing = new List<string>();
        Compare(deck, new SvgDeckOptions(), string.Empty, missing);
        Compare(deck.Svg, new SvgExportOptions(), "Svg.", missing);
        Compare(deck.Svg.Size, new SvgSizing(), "Svg.Size.", missing);
        Compare(deck.Svg.ShapeExport, new SvgShapeExportOptions(), "Svg.ShapeExport.", missing);
        Assert.IsEmpty(missing, "An option without a member in SvgExportRequest, or one that the mapper leaves out: " + string.Join(", ", missing));
    }

    [TestMethod]
    [Requirement("FR-SVG-154")]
    public void EveryOptionOfEmf_HasAMemberInTheRequest_ThatSetsIt()
    {
        EmfDeckOptions deck = MapEmf(EverythingOfEmf, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        deck.Validate();
        var missing = new List<string>();
        Compare(deck, new EmfDeckOptions(), string.Empty, missing);
        Compare(deck.Emf, new EmfExportOptions(), "Emf.", missing);
        Assert.IsEmpty(missing, "An option without a member in EmfExportRequest, or one that the mapper leaves out: " + string.Join(", ", missing));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{}")]
    [DataRow("""{"preset":"default","size":{},"shapeExport":{}}""")]
    public void MissingMembers_KeepTheDefaults(string? json)
    {
        var errors = new List<OpError>();
        SvgDeckOptions deck = SvgRequestMapper.Map(json is null ? null : JsonElement.Parse(json), out _, errors);
        Assert.IsEmpty(errors);
        Assert.AreEqual(new SvgDeckOptions(), deck);
        deck.Validate();
        Assert.AreEqual(new EmfDeckOptions(), SvgRequestMapper.MapEmf(json is null ? null : JsonElement.Parse("{}"), out _, errors));
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void Preset_ComesFirst_AndTheOtherMembersChangeIt()
    {
        Assert.AreEqual(SvgExportOptions.Simple, Map("""{"preset":"simple"}""", out _).Svg);
        Assert.AreEqual(SvgExportOptions.Wysiwyg, Map("""{"preset":"wysiwyg"}""", out _).Svg);
        Assert.AreEqual(SvgExportOptions.Wysiwyg with { Text = SvgTextMode.Text }, Map("""{"text":"text","preset":"wysiwyg"}""", out _).Svg);
    }

    [TestMethod]
    [DataRow("in", SvgUnit.Inch)]
    [DataRow("cm", SvgUnit.Centimeter)]
    [DataRow("mm", SvgUnit.Millimeter)]
    [DataRow("pt", SvgUnit.Point)]
    [DataRow("pc", SvgUnit.Pica)]
    [DataRow("em", SvgUnit.Em)]
    [DataRow("ex", SvgUnit.Ex)]
    [DataRow("px", SvgUnit.Pixel)]
    [DataRow("%", SvgUnit.Percent)]
    public void Unit_HasItsNameOfSvg(string name, SvgUnit unit)
    {
        Assert.AreEqual(unit, Map("{\"size\":{\"unit\":\"" + name + "\"}}", out _).Svg.Size.Unit);
    }

    [TestMethod]
    public void NullResolution_KeepsEveryPixel()
    {
        Assert.IsNull(Map("""{"sufficientResolution":null}""", out _).Svg.SufficientResolution);
        Assert.IsNull(MapEmf("""{"sufficientResolution":null}""", out _).Emf.SufficientResolution);
    }

    [TestMethod]
    [DataRow("""{"size":{"emSizePoints":0}}""", "/svg/size/emSizePoints")]
    [DataRow("""{"size":{"pixelsPerInch":1201}}""", "/svg/size/pixelsPerInch")]
    [DataRow("""{"jpegQuality":0}""", "/svg/jpegQuality")]
    [DataRow("""{"sufficientResolution":35}""", "/svg/sufficientResolution")]
    [DataRow("""{"metafileRasterDpi":71}""", "/svg/metafileRasterDpi")]
    [DataRow("""{"rasterIslandDpi":1201}""", "/svg/rasterIslandDpi")]
    [DataRow("""{"coordinateDecimals":7}""", "/svg/coordinateDecimals")]
    [DataRow("""{"fileNamePattern":"0123456789012345678901234567890123456789012345678901234567890{0}.svg"}""", "/svg/fileNamePattern")]
    public void ValueOutsideItsRange_IsRefusedWithItsPlace(string json, string place)
    {
        _ = Map(json, out List<OpError> errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, place);
    }

    [TestMethod]
    [DataRow("""{"referenceDpi":601}""", "/emf/referenceDpi")]
    [DataRow("""{"rasterIslandDpi":71}""", "/emf/rasterIslandDpi")]
    [DataRow("""{"jpegQuality":101}""", "/emf/jpegQuality")]
    [DataRow("""{"sufficientResolution":2401}""", "/emf/sufficientResolution")]
    public void ValueOfEmfOutsideItsRange_IsRefusedWithItsPlace(string json, string place)
    {
        _ = MapEmf(json, out List<OpError> errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, place);
    }

    [TestMethod]
    public void LongTextsAndLists_AreRefusedWithTheirLengthOnly()
    {
        _ = MapEmf("{\"description\":\"" + new string('q', 257) + "\"}", out List<OpError> errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/emf/description");
        Assert.DoesNotContain("qqqq", errors[0].ToString());
        _ = Map("{\"shapes\":[" + string.Join(',', Enumerable.Repeat("\"slide:1/shape:2\"", 1001)) + "]}", out errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/svg/shapes");
    }

    [TestMethod]
    [DataRow("""{"color":1}""", "/svg/color")]
    [DataRow("""{"preset":"best"}""", "/svg/preset")]
    [DataRow("""{"profile":"svg3"}""", "/svg/profile")]
    [DataRow("""{"text":"none"}""", "/svg/text")]
    [DataRow("""{"fonts":"embed"}""", "/svg/fonts")]
    [DataRow("""{"effects":"all"}""", "/svg/effects")]
    [DataRow("""{"images":"files"}""", "/svg/images")]
    [DataRow("""{"size":{"unit":"yd"}}""", "/svg/size/unit")]
    [DataRow("""{"idPrefix":"1a"}""", "/svg/idPrefix")]
    [DataRow("""{"fileNamePattern":"slide.svg"}""", "/svg/fileNamePattern")]
    [DataRow("""{"fileNamePattern":"{0}-{0}.svg"}""", "/svg/fileNamePattern")]
    [DataRow("""{"fileNamePattern":"{0}{1}.svg"}""", "/svg/fileNamePattern")]
    [DataRow("""{"fileNamePattern":"slide-{0}.emf"}""", "/svg/fileNamePattern")]
    [DataRow("""{"fileNamePattern":"../{0}.svg"}""", "/svg/fileNamePattern")]
    [DataRow("""{"fileNamePattern":"/{0}.svg"}""", "/svg/fileNamePattern")]
    [DataRow("""{"shapeAttributes":[{"ref":"slide:1/shape:2"},{"ref":"slide:1/shape:3","style":"x"}]}""", "/svg/shapeAttributes/1/style")]
    public void WrongMember_IsRefusedWithItsPlace(string json, string place)
    {
        _ = Map(json, out List<OpError> errors);
        AssertError(errors, PsaCodes.SchemaViolation, place);
    }

    [TestMethod]
    [DataRow("""{"mode":"wmf"}""", "/emf/mode")]
    [DataRow("""{"text":"text"}""", "/emf/text")]
    [DataRow("""{"images":"gif"}""", "/emf/images")]
    [DataRow("""{"fileNamePattern":"{0}.svg"}""", "/emf/fileNamePattern")]
    [DataRow("""{"profile":"svg2"}""", "/emf/profile")]
    public void WrongMemberOfEmf_IsRefusedWithItsPlace(string json, string place)
    {
        _ = MapEmf(json, out List<OpError> errors);
        AssertError(errors, PsaCodes.SchemaViolation, place);
    }

    private static void AssertError(List<OpError> errors, string code, string place)
    {
        Assert.HasCount(1, errors, string.Join('\n', errors));
        Assert.AreEqual(code, errors[0].Code, errors[0].ToString());
        Assert.AreEqual(place, errors[0].JsonPointer);
    }

    private static SvgDeckOptions Map(string json, out List<OpError> errors)
    {
        errors = [];
        return SvgRequestMapper.Map(JsonElement.Parse(json), out _, errors);
    }

    private static EmfDeckOptions MapEmf(string json, out List<OpError> errors)
    {
        errors = [];
        return SvgRequestMapper.MapEmf(JsonElement.Parse(json), out _, errors);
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
