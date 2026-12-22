// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The explanation as JSON and the preview of a level (T11.03.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-116")]
[Requirement("FR-TXT-141")]
[Requirement("FR-TXT-146")]
public sealed class TextExplanationTests
{
    [TestMethod]
    public void AnExplanation_NamesEveryLevelWithItsRefAndValue()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        master.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(28);
        layout.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Bold = true;
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Minor, Rgb(255)) };
        EffectiveRunProperties run = RunOf(shape).GetEffective();

        string shapeRef = HyperlinkQuery.FormatRef(shape)!;
        AssertJson(
            TextExplanationJson.Serialize(run.Explain(RunProperty.Size)),
            "Size",
            "28pt",
            "Master",
            ("Declared", HyperlinkQuery.FormatRef(RunOf(shape)), null),
            ("Declared", HyperlinkQuery.FormatRef(shape.TextBody!.Paragraphs[0]), null),
            ("Layout", HyperlinkQuery.FormatRef(layout), null),
            ("Master", HyperlinkQuery.FormatRef(master), "28pt"),
            ("BuiltInDefault", null, "18pt"));
        AssertJson(
            TextExplanationJson.Serialize(run.Explain(RunProperty.Fill)),
            "Fill",
            "Srgb FF0000",
            "ShapeStyle",
            ("Declared", HyperlinkQuery.FormatRef(RunOf(shape)), null),
            ("Declared", HyperlinkQuery.FormatRef(shape.TextBody!.Paragraphs[0]), null),
            ("Layout", HyperlinkQuery.FormatRef(layout), null),
            ("Master", HyperlinkQuery.FormatRef(master), null),
            ("ShapeStyle", shapeRef, "Srgb FF0000"),
            ("BuiltInDefault", null, "Scheme tx1"));
    }

    [TestMethod]
    public void EveryProperty_CanBeWritten()
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide).TextBody!.Paragraphs[0];
        paragraph.Properties.SetTabStops([new TabStop(Points(9), TabAlignment.Right), new TabStop(Points(10.5), TabAlignment.Left)]);
        paragraph.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 2);
        var explanations = new List<EffectiveExplanation>();
        explanations.AddRange(Enum.GetValues<RunProperty>().Select(paragraph.Runs.Single().GetEffective().Explain));
        explanations.AddRange(Enum.GetValues<ParagraphProperty>().Select(paragraph.GetEffective().Explain));
        explanations.AddRange(Enum.GetValues<TextBodyProperty>().Select(paragraph.Body!.GetEffective().Explain));

        foreach (EffectiveExplanation explanation in explanations)
        {
            using var json = JsonDocument.Parse(TextExplanationJson.Serialize(explanation));
            Assert.AreEqual(explanation.Property, json.RootElement.GetProperty("property").GetString());
        }

        StringAssert.Contains(TextExplanationJson.Serialize(paragraph.GetEffective().Explain(ParagraphProperty.TabStops)), "\"value\":\"9pt Right, 10.5pt Left\"");
        StringAssert.Contains(TextExplanationJson.Serialize(paragraph.GetEffective().Explain(ParagraphProperty.Bullet)), "\"value\":\"ArabicPeriod from 2\"");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.GetEffective().Explain((ParagraphProperty)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.Runs.Single().GetEffective().Explain((RunProperty)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.Body!.GetEffective().Explain((TextBodyProperty)99));
    }

    [TestMethod]
    public void AMasterLevel_CanBePreviewed()
    {
        var deck = new TextDeck();
        ParagraphProperties level = deck.MasterStyles.Body.GetOrCreateLevel(1);
        level.MarginLeft = Points(36);
        level.Bullet = new Bullet.Character("-");
        level.DefaultRunProperties.Size = Points(24);
        deck.DefaultStyle.GetOrCreateLevel(1).DefaultRunProperties.Italic = true;

        EffectiveParagraphProperties preview = deck.MasterStyles.Body.Materialize(1, deck.Master);

        Assert.AreEqual((1, Points(36)), (preview.Level, preview.MarginLeft));
        Assert.AreEqual((BulletKind.Character, true), (preview.Bullet.Kind, preview.Bullet.IsVisible));
        Assert.AreEqual((Points(24), true), (preview.DefaultRun.Size, preview.DefaultRun.Italic));
        Assert.AreEqual(new BulletSize.Points(Points(24)), preview.Bullet.Size);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.MasterStyles.Body.Materialize(9, deck.Master));
    }

    [TestMethod]
    public void AShapeContext_ContinuesItsOwnChain()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        shape.TextBody!.ListStyle.GetOrCreateLevel(0).Indent = Points(1);
        layout.TextBody!.ListStyle.GetOrCreateLevel(0).MarginRight = Points(2);
        master.TextBody!.ListStyle.GetOrCreateLevel(0).MarginLeft = Points(3);

        EffectiveParagraphProperties own = shape.TextBody.ListStyle.Materialize(0, shape);
        EffectiveParagraphProperties fromLayout = layout.TextBody.ListStyle.Materialize(0, shape);
        EffectiveParagraphProperties foreign = new ListStyle().Materialize(0, shape);

        Assert.AreEqual((Points(1), Points(2), Points(3)), (own.Indent, own.MarginRight, own.MarginLeft));
        Assert.AreEqual((Length.Zero, Points(2), Points(3)), (fromLayout.Indent, fromLayout.MarginRight, fromLayout.MarginLeft));
        Assert.AreEqual((Length.Zero, Points(2), Points(3)), (foreign.Indent, foreign.MarginRight, foreign.MarginLeft));
    }

    private static void AssertJson(string json, string property, string value, string source, params (string Level, string? Ref, string? Value)[] chain)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Assert.AreEqual((property, value, source), (root.GetProperty("property").GetString(), root.GetProperty("value").GetString(), root.GetProperty("source").GetString()));
        (string?, string?, string?)[] actual =
            [.. root.GetProperty("chain").EnumerateArray().Select(level => (level.GetProperty("level").GetString(), level.GetProperty("ref").GetString(), level.GetProperty("value").GetString()))];
        CollectionAssert.AreEqual(chain.Select(level => ((string?)level.Level, level.Ref, level.Value)).ToArray(), actual, json);
    }
}
