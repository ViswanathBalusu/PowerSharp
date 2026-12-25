// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Ai.Tests.Safety;

/// <summary>SAF2: a model changes a deck through validated operations only, and no tool gives it files or code (T39.14.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-201")]
public sealed partial class OperationGateTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("FR-AIS-207")]
    public void Apply_TellsTheHookOnce_AndGivesTheRecords()
    {
        using Presentation deck = FakeModel.Deck();
        Shape shape = deck.Slides[0].AddText("Text");
        string reference = ElementRef.Of(shape).ToString();
        var hook = new Hook();
        (IReadOnlyList<AiChangeRecord> records, _) = Apply(deck, hook, deck.Version, new SetAltTextOperation { Target = reference, AltText = "A" }, new SetAltTextOperation { Target = reference, AltText = "B" });
        Assert.AreEqual("B", shape.AltText);
        Assert.AreEqual(ElementRef.Of(shape), records.Single().Ref);
        Assert.AreEqual("model-1", records.Single().ModelId);
        Assert.HasCount(1, hook.Sets);
    }

    [TestMethod]
    public void Apply_OneOperationIsInvalid_ChangesNothing()
    {
        using Presentation deck = FakeModel.Deck();
        Shape shape = deck.Slides[0].AddText("Text");
        long version = deck.Version;
        var hook = new Hook();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Apply(
            deck, hook, null, new SetAltTextOperation { Target = ElementRef.Of(shape).ToString(), AltText = "A" }, new SetAltTextOperation { Target = "slide:99999/shape:7", AltText = "B" }));
        Assert.IsNull(shape.AltText);
        Assert.AreEqual(version, deck.Version);
        Assert.IsEmpty(hook.Sets);
    }

    [TestMethod]
    public void Apply_DeckThatTheModelDidNotSee_IsRefused()
    {
        using Presentation deck = FakeModel.Deck();
        Shape shape = deck.Slides[0].AddText("Text");
        long seen = deck.Version;
        shape.Name = "Other";
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Apply(deck, new Hook(), seen, new SetAltTextOperation { Target = ElementRef.Of(shape).ToString(), AltText = "A" }));
        Assert.IsNull(shape.AltText);
    }

    [TestMethod]
    public void Features_ChangeADeckOnlyThroughTheGate()
    {
        // Reviewer tries operations on a copy that it throws away.
        string root = RepositoryFiles.Path("src/PowerSharp.Ai");
        string[] found =
        [
            .. ((string[])["Accessibility", "Embeddings", "Features", "Insights", "Notes", "Safety", "Translation"])
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs"))
                .Where(static file => Change().IsMatch(File.ReadAllText(file))).Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal),
        ];
        CollectionAssert.AreEqual((string[])["OperationGate.cs", "Reviewer.cs"], found);
        Assert.Contains("copy.Apply(", File.ReadAllText(Path.Combine(root, "Insights", "Reviewer.cs")));
    }

    [TestMethod]
    public void Tools_OfferNoFilesAndNoCode()
    {
        // A new tool belongs into this list only when it stays inside the sandbox of the session. export_presentation writes through the resolver of the host.
        string[] allowed =
        [
            "describe_presentation", "describe_slide", "describe_template", "find_text", "render_slide", "render_contact_sheet", "lint_presentation", "apply_operations", "build_from_outline",
            "undo", "explain_text_layout", "measure_text", "explain_formatting", "get_schema", "inspect_document", "scan_security", "check_accessibility", "check_brand_kit", "derive_brand_kit",
        ];
        using var session = new PresentationSession();
        string[] names = [.. PowerSharpTools.Create(new ToolsetOptions { Session = session, IncludeReportTools = true }).Select(static tool => tool.Name)];
        CollectionAssert.AreEquivalent(allowed, names);
    }

    private (IReadOnlyList<AiChangeRecord> Records, AgentInterface.Operations.ApplyResult Result) Apply(
        Presentation deck, Hook hook, long? version, params AgentInterface.Operations.DeckOperation[] operations)
    {
        return OperationGate.Apply(
            deck,
            "test",
            "model-1",
            new NotesOptions { Disclosure = hook },
            operations,
            static (changed, results) => OperationGate.Elements(changed, results, AiChangeKind.Generated),
            version,
            TestContext.CancellationToken);
    }

    [GeneratedRegex(@"\w\.Apply\((?!operations, applier)(?<!OperationGate\.Apply\()|\.SetText\(|\.AltText = |\.Notes = |ImportTransaction", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Change();

    private sealed class Hook : IAiDisclosureHook
    {
        public List<AiChangeSet> Sets { get; } = [];

        public void OnChanged(Presentation presentation, AiChangeSet changeSet)
        {
            Sets.Add(changeSet);
        }
    }
}
