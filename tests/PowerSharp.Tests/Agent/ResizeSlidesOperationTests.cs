// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.AgentInterface;

/// <summary><c>resizeSlides</c> (T40.17.03): each mode against the typed call, with dry run, undo and rollback, and the sizes that are refused.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-120")]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
public sealed class ResizeSlidesOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("scale", SlideResizeMode.Scale)]
    [DataRow("fit", SlideResizeMode.Fit)]
    [DataRow("stretch", SlideResizeMode.Stretch)]
    public void EachMode_IsTheTypedCall_AndReturnsTheDeckAndItsPages(string token, SlideResizeMode mode)
    {
        // Same also checks that a dry run says the same and changes nothing, and that undo and redo give the files back.
        ApplyResult result = Same("{ \"op\": \"resizeSlides\", \"size\": \"screen4x3\", \"mode\": \"" + token + "\" }", deck => deck.ResizeSlides(SlideSize.FromPreset(SlideSizePreset.Screen4x3), mode));

        using Presentation deck = Deck();
        string[] pages =
        [
            "deck",
            .. deck.Masters.SelectMany(static master => master.Layouts.Select(static layout => ElementRef.Of(layout).ToString()).Prepend(ElementRef.Of(master).ToString())),
            .. deck.Slides.Select(static slide => ElementRef.Of(slide).ToString()),
        ];
        CollectionAssert.AreEqual(pages, result.Operations[0].Changed.Select(static item => item.ToString()).ToArray());
        Assert.IsEmpty(result.Operations[0].Diagnostics);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ASize_IsGivenByItsSides()
    {
        _ = Same(
            """{ "op": "resizeSlides", "size": { "width": "10in", "height": 6858000 }, "mode": "fit" }""",
            static deck => deck.ResizeSlides(new SlideSize(Length.FromInches(10), new Length(6_858_000)), SlideResizeMode.Fit));
    }

    [TestMethod]
    public void TheSizeThatTheDeckHas_ChangesNoPage()
    {
        using Presentation deck = Deck();
        SlideSize size = deck.SlideSize;
        var operation = new ResizeSlidesOperation { Size = SlideSizeJson.FromSides(LengthJson.FromLength(size.Width), LengthJson.FromLength(size.Height)), Mode = SlideResizeMode.Scale };

        ApplyResult result = Engine.Apply(deck, [operation]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreEqual("deck", result.Operations[0].Changed.Single().ToString());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("""{ "width": 914399, "height": "10in" }""", "PSA3806", "/size/width")]
    [DataRow("""{ "width": "10in", "height": 51206401 }""", "PSA3806", "/size/height")]
    [DataRow("""{ "width": "50%", "height": "10in" }""", "PSA0408", "/size/width")]
    public void ASizeOutOfRange_IsRefused(string size, string code, string path)
    {
        // Error checks that the deck stays as it was.
        _ = Error("{ \"op\": \"resizeSlides\", \"size\": " + size + ", \"mode\": \"scale\" }", code, path);
    }

    [TestMethod]
    [DataRow("\"custom\"")]
    [DataRow("\"huge\"")]
    [DataRow("{ \"width\": \"10in\" }")]
    [DataRow("{ \"width\": \"10in\", \"height\": \"10in\", \"depth\": \"10in\" }")]
    [DataRow("12")]
    public void ASizeThatIsNone_IsRefusedByTheSchema(string size)
    {
        using Presentation deck = Deck();
        long version = deck.Version;

        ApplyResult result = Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"resizeSlides\", \"size\": " + size + ", \"mode\": \"scale\" } ] }");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA3805", result.Errors[0].Code, ErrorText(result));
        StringAssert.StartsWith(result.Errors[0].JsonPointer, "/ops/0/size", StringComparison.Ordinal);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryPresetWithASize_IsTaken()
    {
        foreach (SlideSizePreset preset in Enum.GetValues<SlideSizePreset>().Where(static preset => preset != SlideSizePreset.Custom))
        {
            using Presentation deck = Deck();

            ApplyResult result = Engine.Apply(deck, [new ResizeSlidesOperation { Size = SlideSizeJson.FromPreset(preset), Mode = SlideResizeMode.Fit }]);

            Assert.AreEqual(ApplyStatus.Applied, result.Status, preset + " " + ErrorText(result));
            Assert.AreEqual(SlideSize.FromPreset(preset), deck.SlideSize);
        }
    }

    [TestMethod]
    public void TheCustomPreset_IsRefusedInATypedOperation()
    {
        using Presentation deck = Deck();

        ApplyResult result = Engine.Apply(deck, [new ResizeSlidesOperation { Size = SlideSizeJson.FromPreset(SlideSizePreset.Custom), Mode = SlideResizeMode.Fit }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA3805", result.Errors[0].Code, ErrorText(result));
    }

    [TestMethod]
    public void Reflow_IsRefusedWithoutTheServicesThatMeasureText()
    {
        OpError error = Error("""{ "op": "resizeSlides", "size": "widescreen", "mode": "reflow" }""", "PSA3806", "/mode");

        Assert.AreEqual("scale, fit, stretch", string.Join(", ", error.Expected));
        Assert.Contains("RenderingLayoutServices.Default", error.Hint!);
    }

    [TestMethod]
    public void ABatchThatFailsLater_IsRolledBack()
    {
        using Presentation deck = Deck();

        ApplyResult result = Kit.RollsBack(deck, [.. Read("""{ "op": "resizeSlides", "size": "a4", "mode": "stretch" }, { "op": "setFirstSlideNumber", "value": 10000 }""")]).Result;

        Assert.AreEqual("/ops/1/value", result.Errors.Single().JsonPointer);
    }

    [TestMethod]
    public void TheOperation_IsDestructiveAndIdempotent_AndKeepsItsJson()
    {
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("resizeSlides", out OperationDescriptor? descriptor));
        Assert.AreEqual(OperationFlags.Destructive | OperationFlags.Idempotent, descriptor.Flags);
        foreach (string json in new[] { """{"size":"b4Iso","mode":"fit"}""", """{"size":{"width":9144000,"height":6858000},"mode":"stretch"}""" })
        {
            DeckOperation operation = Read("{ \"op\": \"resizeSlides\", " + json[1..])[0];
            Assert.AreEqual(json, JsonSerializer.Serialize(operation, descriptor.JsonTypeInfo));
        }
    }

    [TestMethod]
    public void ApplyingItTwice_IsApplyingItOnce()
    {
        const string Json = """{ "op": "resizeSlides", "size": "screen4x3", "mode": "scale" }""";
        using Presentation once = Deck();
        using Presentation twice = Deck();
        Assert.AreEqual(ApplyStatus.Applied, Engine.Apply(once, Read(Json)).Status);
        Assert.AreEqual(ApplyStatus.Applied, Engine.Apply(twice, Read(Json + ", " + Json)).Status);

        CollectionAssert.AreEqual(Import.ImportDecks.Save(once), Import.ImportDecks.Save(twice));
    }
}
