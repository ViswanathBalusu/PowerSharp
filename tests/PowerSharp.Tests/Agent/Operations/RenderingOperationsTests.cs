// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Rendering;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>setBlackWhiteMode and setBackgroundGraphicsVisible (T24.21.02, spec 24 section 12.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-522")]
[Requirement("FR-AIX-030")]
[Requirement("FR-AIX-034")]
public sealed partial class RenderingOperationsTests
{
    private static readonly string[] s_modes = ["color", "automatic", "gray", "lightGray", "inverseGray", "grayWhite", "blackGray", "blackWhite", "black", "white", "hidden"];

    private static readonly string[] s_pages = ["slide", "layout"];

    [TestMethod]
    [DataRow("color", BlackWhiteMode.Color)]
    [DataRow("automatic", BlackWhiteMode.Automatic)]
    [DataRow("gray", BlackWhiteMode.Gray)]
    [DataRow("lightGray", BlackWhiteMode.LightGray)]
    [DataRow("inverseGray", BlackWhiteMode.InverseGray)]
    [DataRow("grayWhite", BlackWhiteMode.GrayWhite)]
    [DataRow("blackGray", BlackWhiteMode.BlackGray)]
    [DataRow("blackWhite", BlackWhiteMode.BlackWhite)]
    [DataRow("black", BlackWhiteMode.Black)]
    [DataRow("white", BlackWhiteMode.White)]
    [DataRow("hidden", BlackWhiteMode.Hidden)]
    public void SetBlackWhiteMode_TakesEachModeAndNull(string name, BlackWhiteMode mode)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();
        string targets = "\"" + Ref(a) + "\", \"" + Ref(b) + "\"";

        ApplyResult set = Apply(deck, $$"""{ "op": "setBlackWhiteMode", "targets": [ {{targets}} ], "mode": "{{name}}" }""");

        Assert.AreEqual(ApplyStatus.Applied, set.Status, string.Join("; ", set.Errors));
        Assert.AreEqual((mode, mode, null), (a.BlackWhiteMode, b.BlackWhiteMode, c.BlackWhiteMode));
        CollectionAssert.AreEqual(RefsOf(a, b), Changed(set));

        ApplyResult cleared = Apply(deck, $$"""{ "op": "setBlackWhiteMode", "targets": [ {{targets}} ], "mode": null }""");

        Assert.AreEqual(ApplyStatus.Applied, cleared.Status, string.Join("; ", cleared.Errors));
        Assert.AreEqual((null, null), (a.BlackWhiteMode, b.BlackWhiteMode));
    }

    [TestMethod]
    public void AModeThatIsAlreadySet_ChangesNothing()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        a.BlackWhiteMode = BlackWhiteMode.Gray;

        ApplyResult result = Kit.Apply(deck.Presentation, new SetBlackWhiteModeOperation { Targets = RefsOf(a, b), Mode = BlackWhiteMode.Gray }).Applied().Result;

        CollectionAssert.AreEqual(RefsOf(b), Changed(result));
    }

    [TestMethod]
    [DataRow("\"clr\"")]
    [DataRow("\"unknown\"")]
    [DataRow("\"Gray\"")]
    [DataRow("2")]
    public void AModeThatDoesNotExist_IsRefusedByTheSchema(string mode)
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        ApplyResult result = Apply(deck, $$"""{ "op": "setBlackWhiteMode", "targets": [ "{{Ref(a)}}" ], "mode": {{mode}} }""");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsTrue(result.Errors.All(static error => error.Code == "PSA3805"), string.Join("; ", result.Errors));
        Assert.IsNull(a.BlackWhiteMode);
    }

    [TestMethod]
    public void WrongModesAndTargets_AreRefused()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        string slide = ElementRef.Of(deck.Slide).ToString();

        OpError mode = SingleError(deck, new SetBlackWhiteModeOperation { Targets = RefsOf(a), Mode = BlackWhiteMode.Unknown });
        Assert.AreEqual("PSA3805", mode.Code);
        CollectionAssert.IsSubsetOf(s_modes, mode.Expected.ToArray());
        Assert.AreEqual("PSA3806", SingleError(deck, new SetBlackWhiteModeOperation { Targets = [], Mode = BlackWhiteMode.Gray }).Code);
        Assert.AreEqual("PSA3804", SingleError(deck, new SetBlackWhiteModeOperation { Targets = [Ref(a), slide], Mode = BlackWhiteMode.Gray }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new SetBlackWhiteModeOperation { Targets = [slide + "/shape:99"], Mode = BlackWhiteMode.Gray }).Code);
        Assert.IsNull(a.BlackWhiteMode);
    }

    [TestMethod]
    public void SetBlackWhiteMode_DryRunUndoAndRollback()
    {
        CheckEngine(
            static deck => new SetBlackWhiteModeOperation { Targets = [Ref(deck.Slide.Shapes.Shapes[0])], Mode = BlackWhiteMode.White },
            static deck => deck.Slide.Shapes.Shapes[0].BlackWhiteMode);
    }

    [TestMethod]
    public void SetBackgroundGraphicsVisible_SetsSlidesAndLayouts()
    {
        (ShapeDeck deck, _, _, _) = Three();
        SlideLayout layout = deck.Layout;

        foreach ((SlideBase page, Func<bool> shown) in new (SlideBase, Func<bool>)[] { (deck.Slide, () => deck.Slide.ShowMasterShapes), (layout, () => layout.ShowMasterShapes) })
        {
            string reference = ElementRef.Of(page).ToString();
            ApplyResult hidden = Apply(deck, $$"""{ "op": "setBackgroundGraphicsVisible", "target": "{{reference}}", "visible": false }""");
            Assert.AreEqual(ApplyStatus.Applied, hidden.Status, string.Join("; ", hidden.Errors));
            Assert.IsFalse(shown());
            CollectionAssert.AreEqual(new[] { reference }, Changed(hidden));

            Assert.IsEmpty(Changed(Kit.Apply(deck.Presentation, new SetBackgroundGraphicsVisibleOperation { Target = reference, Visible = false }).Applied().Result));

            _ = Kit.Apply(deck.Presentation, new SetBackgroundGraphicsVisibleOperation { Target = reference, Visible = true }).Applied();
            Assert.IsTrue(shown());
        }
    }

    [TestMethod]
    public void OtherPagesAndShapes_AreRefused()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        foreach (string target in new[] { Ref(a), ElementRef.Of(deck.Master).ToString(), "deck" })
        {
            OpError error = SingleError(deck, new SetBackgroundGraphicsVisibleOperation { Target = target, Visible = false });
            Assert.AreEqual("PSA3804", error.Code, target);
            CollectionAssert.AreEqual(s_pages, error.Expected.ToArray());
        }

        Assert.AreEqual("PSA3803", SingleError(deck, new SetBackgroundGraphicsVisibleOperation { Target = "slide:9999", Visible = false }).Code);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetBackgroundGraphicsVisible_DryRunUndoAndRollback(bool isSlide)
    {
        CheckEngine(
            deck => new SetBackgroundGraphicsVisibleOperation { Target = ElementRef.Of(isSlide ? deck.Slide : deck.Layout).ToString(), Visible = false },
            static deck => (deck.Slide.ShowMasterShapes, deck.Layout.ShowMasterShapes));
    }

    [TestMethod]
    public void Json_KeepsANullMode()
    {
        var operation = new SetBlackWhiteModeOperation { Targets = ["slide:256/shape:2"], Mode = null };

        string json = JsonSerializer.Serialize(operation, RenderingOperationJsonContext.Default.SetBlackWhiteModeOperation);

        Assert.Contains("\"mode\":null", json);
        Assert.IsNull(JsonSerializer.Deserialize(json, RenderingOperationJsonContext.Default.SetBlackWhiteModeOperation)!.Mode);
    }

    /// <summary>docs/agents/operations/rendering.md has a section for each operation, and its examples apply.</summary>
    [TestMethod]
    [Requirement("FR-AIX-092")]
    public void TheGuide_HasBothOperationsAndItsExamplesApply()
    {
        string text = File.ReadAllText(RepositoryFiles.Path("docs/agents/operations/rendering.md")).ReplaceLineEndings("\n");
        string[] operations = [.. OperationRegistry.Core.Operations.Where(static operation => operation.Group == "Rendering").Select(static operation => operation.Name)];

        CollectionAssert.AreEquivalent(operations, Heading().Matches(text).Select(static match => match.Groups[1].Value).ToArray());
        string[] examples = [.. Example().Matches(text).Select(static match => match.Groups[1].Value)];
        Assert.HasCount(4, examples);
        foreach (string example in examples)
        {
            (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
            string json = example.Replace("@slide", ElementRef.Of(deck.Slide).ToString(), StringComparison.Ordinal)
                .Replace("@layout", ElementRef.Of(deck.Layout).ToString(), StringComparison.Ordinal)
                .Replace("@a", Ref(a), StringComparison.Ordinal)
                .Replace("@b", Ref(b), StringComparison.Ordinal);

            ApplyResult result = Apply(deck, json);

            Assert.AreEqual(ApplyStatus.Applied, result.Status, example + " " + string.Join("; ", result.Errors));
        }
    }

    /// <summary>The page has a row for each lint rule of the chapter, and the test files that it names exist (T24.29.03).</summary>
    [TestMethod]
    [Requirement("FR-AIX-091")]
    public void TheGuide_HasEveryLintRule_AndItsTestFilesExist()
    {
        string text = File.ReadAllText(RepositoryFiles.Path("docs/agents/operations/rendering.md")).ReplaceLineEndings("\n");

        for (int number = 2401; number <= 2407; number++)
        {
            Assert.Contains("| `PSL" + number.ToString(CultureInfo.InvariantCulture) + "` |", text);
        }

        string[] files = [.. TestFile().Matches(text).Select(static match => match.Value)];
        Assert.HasCount(6, files.Distinct().ToArray());
        Assert.IsEmpty(files.Where(static file => !File.Exists(RepositoryFiles.Path(file))).ToArray());
    }

    // A dry run equal to the real run, one step of undo, and a batch that fails at its end and leaves nothing.
    private static void CheckEngine(Func<ShapeDeck, DeckOperation> operation, Func<ShapeDeck, object?> read)
    {
        (ShapeDeck dry, _, _, _) = Three();
        (ShapeDeck real, _, _, _) = Three();
        object? before = read(real);
        _ = Kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, operation(real));
        Assert.AreEqual(before, read(dry));
        Assert.AreNotEqual(before, read(real));
        Assert.IsNotNull(real.Presentation.History!.Undo());
        Assert.AreEqual(before, read(real));

        (ShapeDeck rejected, _, _, _) = Three();
        _ = Kit.RollsBack(rejected.Presentation, operation(rejected), new SetRotationOperation { Target = "slide:999/shape:1", Degrees = 1 });
        Assert.AreEqual(before, read(rejected));
    }

    private static ApplyResult Apply(ShapeDeck deck, string operation)
    {
        return new OperationEngine(OperationRegistry.Core).ApplyJson(deck.Presentation, "{ \"ops\": [ " + operation + " ] }");
    }

    private static string[] Changed(ApplyResult result)
    {
        return [.. result.Operations[0].Changed.Select(static reference => Convert.ToString(reference, CultureInfo.InvariantCulture)!)];
    }

    [GeneratedRegex("^## (set\\S+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("tests/[A-Za-z./]+\\.cs")]
    private static partial Regex TestFile();

    [GeneratedRegex("^```json\n(\\{ \"op\".+?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
