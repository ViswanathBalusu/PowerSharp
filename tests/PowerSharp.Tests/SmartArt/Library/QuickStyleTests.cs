// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>Every quick style against what PowerPoint draws for it (T18.11.05, corpus/smartart/observations/README.md): the theme references and the 3D settings of each label.</summary>
[TestClass]
[Requirement("FR-SMA-099")]
public sealed class QuickStyleTests
{
    private static readonly XNamespace s_dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly JsonElement s_styles = Read();

    public static IEnumerable<object[]> Styles => Enum.GetValues<SmartArtQuickStyle>().Where(static style => style != SmartArtQuickStyle.SunsetScene).Select(static style => new object[] { style });

    [TestMethod]
    [DynamicData(nameof(Styles))]
    public void Labels_HaveTheReferencesAnd3DSettingsThatPowerPointDraws(SmartArtQuickStyle style)
    {
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetQuickStyle(style, out QuickStyleDefinition? definition));
        JsonElement observed = s_styles.GetProperty(definition.UniqueId.Split('/')[^1]);
        Assert.AreEqual(49, observed.EnumerateObject().Count());
        Assert.HasCount(49, definition.Labels);

        // The written form of the definition that the library read has the same elements as a drawing.
        XElement written = DefinitionXml.Write(definition, QuickStyleDefinitionWriter.Write);
        foreach (JsonProperty label in observed.EnumerateObject())
        {
            string where = style + " " + label.Name;
            XElement ours = written.Elements(s_dgm + "styleLbl").Single(element => (string?)element.Attribute("name") == label.Name);
            XElement references = ours.Element(s_dgm + "style") ?? throw new AssertFailedException(where + " has no style");
            Assert.AreEqual(label.Value.GetProperty("line").GetInt32(), Index(references, "lnRef"), where + " line");
            Assert.AreEqual(label.Value.GetProperty("fill").GetInt32(), Index(references, "fillRef"), where + " fill");
            Assert.AreEqual(label.Value.GetProperty("effect").GetInt32(), Index(references, "effectRef"), where + " effect");
            XElement font = references.Element(s_a + "fontRef")!;
            Assert.AreEqual(label.Value.GetProperty("font").GetString(), string.Join(' ', new[] { (string?)font.Attribute("idx"), (string?)font.Elements().SingleOrDefault()?.Attribute("val") }.OfType<string>()), where + " font");

            // The scene of the definition turns the whole diagram, and PowerPoint does not write it into the drawing (corpus/smartart/observations/README.md).
            Assert.AreEqual(Expected(label.Value, "scene3d"), Compact(ours.Element(s_dgm + "scene3d")), where + " scene");
            Assert.AreEqual(Expected(label.Value, "sp3d"), Compact(ours.Element(s_dgm + "sp3d")), where + " shape 3D");
            Assert.AreEqual(Expected(label.Value, "text3d"), Compact(ours.Element(s_dgm + "txPr")?.Elements().SingleOrDefault()), where + " text 3D");
        }
    }

    private static int Index(XElement references, string name)
    {
        return (int)references.Element(s_a + name)!.Attribute("idx")!;
    }

    // An element without content says nothing, and PowerPoint writes one for some labels.
    private static string? Expected(JsonElement label, string property)
    {
        return label.GetProperty(property).GetString() is { } text && text != property ? text : null;
    }

    // The form of tools/SmartArtIdentity/DrawnDeck.cs.
    private static string? Compact(XElement? element)
    {
        return element is null || (!element.HasElements && !element.HasAttributes) ? null : Write(element);

        static string Write(XElement element)
        {
            string attributes = string.Concat(element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => " " + attribute.Name.LocalName + "=" + attribute.Value));
            return element.Name.LocalName + attributes + (element.HasElements ? "(" + string.Join(", ", element.Elements().Select(Write)) + ")" : string.Empty);
        }
    }

    private static JsonElement Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("corpus/smartart/observations/quickstyles.json")));
        return document.RootElement.GetProperty("styles").Clone();
    }
}
