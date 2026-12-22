// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The text fields of the Layout and Full levels (T11.17.03, spec 11 section 12.1), written by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-402")]
[Requirement("FR-TXT-404")]
public sealed class TextLayoutViewTests
{
    private const string BodyFormat =
        "\"bodyFormat\":{\"insets\":{\"left\":\"7.2pt\",\"top\":\"0pt\",\"right\":\"10pt\",\"bottom\":\"3.6pt\"},\"anchor\":\"bottom\",\"wrap\":\"square\",\"anchorCenter\":true,"
        + "\"verticalType\":\"vertical270\",\"columns\":2,\"columnSpacing\":\"18pt\"}";

    [TestMethod]
    public void Layout_AddsTheBodyFormatAndTheAutofitState()
    {
        using Presentation presentation = TextViewDeck.New();

        string json = TextViewDeck.Json(presentation, DetailLevel.Layout, 257);

        Assert.Contains(BodyFormat + ",\"autofit\":{\"mode\":\"normal\",\"fontScale\":92.5,\"lineSpacingReduction\":10}", json);
        Assert.DoesNotContain("bodyFormat", TextViewDeck.Json(presentation, DetailLevel.Content, 257));
        Assert.DoesNotContain("overflow", json); // Added by chapter 12.
    }

    [TestMethod]
    public void Layout_NamesTheWarpAndTheRotation()
    {
        using Presentation presentation = TextViewDeck.New();
        TextBodyProperties properties = ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Properties;
        properties.Warp = new TextWarp(TextWarpPreset.ArchUp);
        properties.Rotation = Angle.FromDegrees(45);
        properties.Upright = true;

        Assert.Contains("\"rotation\":45,\"upright\":true,\"warp\":{\"preset\":\"archUp\"}}", TextViewDeck.Json(presentation, DetailLevel.Layout, 256));
    }

    [TestMethod]
    public void Full_AddsEveryRunWithAllOfItsFormattingAndTheListStyle()
    {
        using Presentation presentation = TextViewDeck.New();

        string json = TextViewDeck.Json(presentation, DetailLevel.Full, 257);

        Assert.Contains("\"listStyle\":{\"default\":false,\"levels\":[0,2]}", json);
        string paragraph = TextViewDeck.Json(presentation, DetailLevel.Full, 257, 0);
        Assert.Contains("\"runFormats\":[{\"ref\":\"slide:257/shape:2/text/para:0/run:0\",\"range\":[0,13],\"font\":\"Contoso Sans\",", paragraph);
        Assert.Contains("{\"ref\":\"slide:257/shape:2/text/para:0/run:1\",\"range\":[13,17],", paragraph);
        string red = paragraph[paragraph.IndexOf("para:0/run:2", System.StringComparison.Ordinal)..];
        Assert.Contains("\"bold\":false,\"italic\":false,\"underline\":\"none\",\"color\":{\"hex\":\"#FF0000\"},\"highlight\":{\"hex\":\"#FFFF00\"},\"language\":\"en-US\",", red);
        Assert.Contains("\"strike\":\"single\",\"caps\":\"none\",\"spacing\":1.5,\"kerning\":", red);
        Assert.Contains("\"baseline\":0", red);
    }

    [TestMethod]
    public void Style_LeavesTheFullFieldsOut()
    {
        using Presentation presentation = TextViewDeck.New();

        string json = TextViewDeck.Json(presentation, DetailLevel.Style, 257);

        Assert.DoesNotContain("runFormats", json);
        Assert.DoesNotContain("listStyle", json);
    }

    [TestMethod]
    public void Full_NamesNoListStyleWhereTheBodyDeclaresNone()
    {
        using Presentation presentation = TextViewDeck.New();

        Assert.DoesNotContain("listStyle", TextViewDeck.Json(presentation, DetailLevel.Full, 256));
    }
}
