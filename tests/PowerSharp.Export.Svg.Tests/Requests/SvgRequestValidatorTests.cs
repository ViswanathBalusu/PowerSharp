// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Svg.Requests;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Requests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgRequestValidatorTests
{
    // The first slide has one shape, the second one has two.
    private static readonly int[] s_second = [2];

    [TestMethod]
    [Requirement("FR-SVG-151")]
    public void Shapes_AreFoundOnce_InTheirOrder()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        Shape first = presentation.Slides[1].Shapes.Shapes[0];
        Shape second = presentation.Slides[1].Shapes.Shapes[1];
        var errors = new List<OpError>();
        IReadOnlyList<Shape> shapes = SvgRequestValidator.FindShapes(presentation, s_second, [RefOf(second), RefOf(first), RefOf(second)], "/svg/shapes", errors);
        Assert.IsEmpty(errors);
        CollectionAssert.AreEqual(new[] { second, first }, shapes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-151")]
    public void RefOfNoShape_IsRefused_WithTheNearestOnes()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        Slide slide = presentation.Slides[1];
        foreach (string text in new[] { "nonsense", ElementRef.Of(slide).ToString(), ElementRef.Of(slide) + "/shape:9999", RefOf(presentation.Slides[0].Shapes.Shapes[0]) })
        {
            var errors = new List<OpError>();
            Assert.IsEmpty(SvgRequestValidator.FindShapes(presentation, s_second, [RefOf(slide.Shapes.Shapes[0]), text], "/svg/shapes", errors).Skip(1));
            OpError error = errors.Single();
            Assert.AreEqual("PSA2901", error.Code, text);
            Assert.AreEqual("/svg/shapes/1", error.JsonPointer);
            Assert.IsTrue(error.Expected.Count is > 0 and <= 5);
            Assert.IsTrue(error.Expected.All(item => item.StartsWith(ElementRef.Of(slide) + "/shape:", StringComparison.Ordinal)), string.Join(", ", error.Expected));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-152")]
    [DataRow("""{"ref":"nonsense"}""", "/svg/shapeAttributes/0/ref")]
    [DataRow("""{"ref":"$","id":"1a"}""", "/svg/shapeAttributes/0/id")]
    [DataRow("""{"ref":"$","id":"a:b"}""", "/svg/shapeAttributes/0/id")]
    [DataRow("""{"ref":"$","classes":["good","two words"]}""", "/svg/shapeAttributes/0/classes/1")]
    [DataRow("""{"ref":"$","data":{"Kind":"x"}}""", "/svg/shapeAttributes/0/data")]
    [DataRow("""{"ref":"$","data":{"ref":"x"}}""", "/svg/shapeAttributes/0/data")]
    [DataRow("""{"ref":"$"},{"ref":"$"}""", "/svg/shapeAttributes/1/ref")]
    [DataRow("""{"ref":"$","id":"same"},{"ref":"$2","id":"same"}""", "/svg/shapeAttributes/1/id")]
    public void WrongAttributes_AreRefusedWithTheirPlace(string items, string place)
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        string json = items.Replace("$2", RefOf(presentation.Slides[1].Shapes.Shapes[1]), StringComparison.Ordinal).Replace("$", RefOf(presentation.Slides[1].Shapes.Shapes[0]), StringComparison.Ordinal);
        var errors = new List<OpError>();
        _ = SvgRequestMapper.Map(JsonElement.Parse("{\"shapeAttributes\":[" + json + "]}"), out SvgExportRequest request, errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        _ = SvgRequestValidator.MakeCallbacks(presentation, s_second, request.ShapeAttributes, errors);
        OpError error = errors.Single();
        Assert.AreEqual("PSA2902", error.Code);
        Assert.AreEqual(place, error.JsonPointer);
    }

    [TestMethod]
    [Requirement("FR-SVG-153")]
    [DataRow("""{"onclick":"x()"}""", "/svg/onclick")]
    [DataRow("""{"allowEventAttributes":true}""", "/svg/allowEventAttributes")]
    [DataRow("""{"callbacks":{}}""", "/svg/callbacks")]
    [DataRow("""{"shapeAttributes":[{"ref":"a","onMouseOver":"x()"}]}""", "/svg/shapeAttributes/0/onMouseOver")]
    [DataRow("""{"shapeAttributes":[{"ref":"a","script":"x()"}]}""", "/svg/shapeAttributes/0/script")]
    public void Code_IsRefusedByItsName(string json, string place)
    {
        var errors = new List<OpError>();
        _ = SvgRequestMapper.Map(JsonElement.Parse(json), out _, errors);
        OpError error = errors.Single();
        Assert.AreEqual("PSA2904", error.Code);
        Assert.AreEqual(place, error.JsonPointer);
        Assert.DoesNotContain("x()", error.ToString());
    }

    [TestMethod]
    [Requirement("FR-SVG-154")]
    public void SeveralFiles_NameTheZipTarget()
    {
        OpError error = SvgRequestValidator.SeveralFiles("svg", hasExternalFiles: false);
        Assert.AreEqual("PSA2903", error.Code);
        Assert.AreEqual("/output/target", error.JsonPointer);
        StringAssert.Contains(error.Hint, ".zip");
        StringAssert.Contains(SvgRequestValidator.SeveralFiles("svg", hasExternalFiles: true).Hint, "dataUri");
    }

    private static string RefOf(Shape shape)
    {
        return ElementRef.Of(shape).ToString();
    }
}
