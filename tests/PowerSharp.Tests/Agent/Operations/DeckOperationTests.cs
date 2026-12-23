// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the operations on the deck itself (T07.19.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class DeckOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SetProperties_SetsCoreExtendedAndCustomProperties()
    {
        ApplyResult result = Same(
            """
            { "op": "setProperties", "core": { "title": "Results", "author": "Ada", "language": "en-GB", "contentStatus": "Draft" }, "extended": { "company": "Example", "hyperlinkBase": "https://example.com/" },
              "custom": { "Text": "a", "Whole": 12, "Big": 5000000000, "Part": 1.5, "Yes": true, "When": { "type": "dateTime", "value": "2026-12-22T09:30:00Z" }, "Long": { "type": "int64", "value": "7" } } }
            """,
            static deck =>
            {
                deck.Properties.Core.Title = "Results";
                deck.Properties.Core.Creator = "Ada";
                deck.Properties.Core.Language = "en-GB";
                deck.Properties.Core.ContentStatus = "Draft";
                deck.Properties.Extended.Company = "Example";
                deck.Properties.Extended.HyperlinkBase = "https://example.com/";
                CustomPropertyCollection custom = deck.Properties.Custom;
                _ = custom.Set("Text", PropertyValue.From("a"));
                _ = custom.Set("Whole", PropertyValue.From(12));
                _ = custom.Set("Big", PropertyValue.From(5_000_000_000L));
                _ = custom.Set("Part", PropertyValue.From(1.5));
                _ = custom.Set("Yes", PropertyValue.From(true));
                _ = custom.Set("When", PropertyValue.From(new DateTimeOffset(2026, 12, 22, 9, 30, 0, TimeSpan.Zero)));
                _ = custom.Set("Long", PropertyValue.From(7L));
            });
        Assert.AreEqual("deck", result.Operations[0].Changed.Single().ToString());
    }

    [TestMethod]
    public void SetProperties_NullRemoves()
    {
        using Presentation deck = Deck();
        _ = Engine.Apply(deck, Read("""{ "op": "setProperties", "core": { "title": "A" }, "custom": { "X": 1, "Y": 2 } }"""));
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "setProperties", "core": { "title": null }, "custom": { "X": null, "Z": null } }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.IsNull(deck.Properties.Core.Title);
        Assert.IsFalse(deck.Properties.Custom.Contains("X"));
        Assert.IsTrue(deck.Properties.Custom.Contains("Y"));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SetProperties_BadNamesAndValues_AreRefused()
    {
        _ = Error("""{ "op": "setProperties", "custom": { "": 1 } }""", "PSA0701", "/custom/");
        _ = Error("{ \"op\": \"setProperties\", \"custom\": { \"" + new string('n', 256) + "\": 1 } }", "PSA0701", "nnn");
        _ = Error("""{ "op": "setProperties", "custom": { "a/b": { "type": "int32", "value": "1.5" } } }""", "PSA0702", "/custom/a~1b");
        _ = Error("""{ "op": "setProperties", "custom": { "D": { "type": "dateTime", "value": "soon" } } }""", "PSA0702", "/custom/D");
        _ = Error("""{ "op": "setProperties", "custom": { "D": { "type": "bool", "value": "yes" } } }""", "PSA0702", "/custom/D");
        _ = Error("""{ "op": "setProperties", "extended": { "words": "12" } }""", "PSA0703", "/extended/words");
        _ = Error("""{ "op": "setProperties", "extended": { "appVersion": "16.0" } }""", "PSA0703", "/extended/appVersion");
        OpError unknown = Error("""{ "op": "setProperties", "core": { "titel": "A" } }""", "PSA3805", "/core/titel");
        CollectionAssert.Contains(unknown.Expected.ToArray(), "title");
    }

    [TestMethod]
    public void SetProperties_IsWrittenAsItIsRead()
    {
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("setProperties", out OperationDescriptor? descriptor));
        DeckOperation operation = Read("""{ "op": "setProperties", "custom": { "A": "x", "B": { "type": "double", "value": 2 }, "C": null } }""")[0];
        string json = JsonSerializer.Serialize(operation, descriptor.JsonTypeInfo);

        StringAssert.Contains(json, """{"A":"x","B":{"type":"double","value":"2"},"C":null}""", StringComparison.Ordinal);
        var again = (SetPropertiesOperation)Read(json.Replace("{\"custom\"", "{\"op\":\"setProperties\",\"custom\"", StringComparison.Ordinal))[0];
        Assert.AreEqual(new CustomPropertyJson { Type = CustomPropertyType.Double, Value = "2" }, again.Custom!["B"]);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SetSlideSize_TakesAPresetOrASize()
    {
        _ = Same("""{ "op": "setSlideSize", "preset": "a4", "orientation": "portrait", "scaling": "ensureFit" }""", static deck =>
            deck.SetSlideSize(SlideSize.FromPreset(SlideSizePreset.A4, SlideOrientation.Portrait), SlideSizeScaling.EnsureFit));
        _ = Same("""{ "op": "setSlideSize", "width": "10in", "height": 6858000, "scaling": "maximize" }""", static deck =>
            deck.SetSlideSize(new SlideSize(Length.FromInches(10), new Length(6_858_000)), SlideSizeScaling.Maximize));
        _ = Same("""{ "op": "setSlideSize", "width": "10in", "height": "8in", "orientation": "portrait" }""", static deck => deck.SetSlideSize(new SlideSize(Length.FromInches(8), Length.FromInches(10))));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("""{ "op": "setSlideSize" }""", "PSA0704", "")]
    [DataRow("""{ "op": "setSlideSize", "width": "10in" }""", "PSA0704", "")]
    [DataRow("""{ "op": "setSlideSize", "preset": "a4", "height": "10in" }""", "PSA0704", "/preset")]
    [DataRow("""{ "op": "setSlideSize", "preset": "custom" }""", "PSA0704", "/preset")]
    [DataRow("""{ "op": "setSlideSize", "width": 914399, "height": "10in" }""", "PSA3806", "/width")]
    [DataRow("""{ "op": "setSlideSize", "width": "10in", "height": 51206401 }""", "PSA3806", "/height")]
    [DataRow("""{ "op": "setFirstSlideNumber", "value": 10000 }""", "PSA3806", "/value")]
    [DataRow("""{ "op": "setFirstSlideNumber", "value": -1 }""", "PSA3806", "/value")]
    public void SizeAndNumber_OutOfTheRules_AreRefused(string json, string code, string path)
    {
        _ = Error(json, code, path);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void NumberAndSettings_AreAsTheTypedCalls()
    {
        _ = Same("""{ "op": "setFirstSlideNumber", "value": 0 }""", static deck => deck.FirstSlideNumber = 0);
        _ = Same(
            """
            { "op": "setPresentationSettings", "rtl": true, "removePersonalInfoOnSave": true, "embedTrueTypeFonts": true, "saveSubsetFonts": true, "autoCompressPictures": false, "showSpecialPlaceholdersOnTitleSlide": false }
            """,
            static deck =>
            {
                deck.Settings.RightToLeft = true;
                deck.Settings.RemovePersonalInfoOnSave = true;
                deck.Settings.EmbedTrueTypeFonts = true;
                deck.Settings.SaveSubsetFonts = true;
                deck.Settings.AutoCompressPictures = false;
                deck.Settings.ShowSpecialPlaceholdersOnTitleSlide = false;
            });
    }

    [TestMethod]
    public void ABatchThatFailsLater_LeavesTheDeckAsItWas()
    {
        using Presentation deck = Deck();
        _ = Kit.RollsBack(deck, [.. Read(
            """
            { "op": "setProperties", "core": { "title": "A" }, "custom": { "X": 1 } }, { "op": "setSlideSize", "preset": "a4", "scaling": "ensureFit" }, { "op": "setFirstSlideNumber", "value": 5 },
            { "op": "setPresentationSettings", "rtl": true }, { "op": "deleteSlide", "slides": [ "slide:9999" ] }
            """)]);
    }
}
