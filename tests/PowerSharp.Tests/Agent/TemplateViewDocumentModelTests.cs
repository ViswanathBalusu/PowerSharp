// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent;

/// <summary>The layouts of the TemplateView as chapter 07 section 12.1 maps them (T07.28.01, FR-DOM-406).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-406")]
public sealed class TemplateViewDocumentModelTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TheDefaultTemplate_GivesNamesTypesPlaceholdersAndHints()
    {
        using var deck = Presentation.Create();

        TemplateView view = deck.DescribeTemplate();

        Assert.HasCount(deck.Masters[0].Layouts.Count, view.Layouts);
        TemplateLayout title = view.Layouts[0];
        Assert.AreEqual((deck.Masters[0].Layouts[0].Name, SlideLayoutType.Title), (title.Name, title.Type));
        TemplatePlaceholder first = title.Placeholders[0];
        Assert.IsNotNull(first.Bounds);
        Assert.AreEqual("Add a title", first.Prompt, "the default template writes its own prompt");
        Assert.IsNotNull(title.Hint);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ACustomPrompt_IsGiven()
    {
        using var deck = Presentation.Create();
        var shape = (AutoShape)deck.Masters[0].Layouts[0].Shapes.Descendants().First(static item => item.Placeholder is not null);
        shape.Placeholder = shape.Placeholder!.Value with { HasCustomPrompt = true };
        shape.TextBody!.Paragraphs[0].Text = "Name the product";

        TemplateView view = deck.DescribeTemplate();

        Assert.AreEqual("Name the product", view.Layouts[0].Placeholders[0].Prompt);
        Assert.Contains("\"prompt\":\"Name the product\"", TemplateViewWriter.ToJson(view));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("default")]
    [DataRow("variant-potx")]
    [DataRow("theme-components")]
    public void TheLayoutsOfATemplate_MatchTheGolden(string name)
    {
        using Presentation deck = name == "default" ? Presentation.Create() : ObjectDecks.Load(Template("team-authored/" + name));

        using var view = JsonDocument.Parse(TemplateViewWriter.ToJson(deck.DescribeTemplate()));

        Assert.AreEqual(deck.Masters.Sum(static master => master.Layouts.Count), view.RootElement.GetProperty("layouts").GetArrayLength());
        Snapshot.Match(view.RootElement.GetProperty("layouts").GetRawText(), name, ".json");
    }

    // A template of the public corpus; a .potx is not a file of the format "pptx".
    private static byte[] Template(string id)
    {
        CorpusFile? file = Corpus.Query("not malformed").FirstOrDefault(file => file.Id == id);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive(id + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return file.ReadAllBytes();
    }
}
