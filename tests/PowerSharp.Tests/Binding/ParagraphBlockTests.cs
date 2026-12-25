// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Binding;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>The blocks <c>#each</c> and <c>#if</c> in a text (T40.07.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-042")]
[Requirement("FR-ENH-043")]
public sealed class ParagraphBlockTests
{
    private const string Items = """{ "title": "T", "yes": true, "no": false, "items": [ { "n": "a", "sub": [ 1, 2 ] }, { "n": "b", "sub": [] }, { "n": "c", "sub": [ 3 ] } ], "none": [], "nothing": null }""";

    private static string Bound(params string[] paragraphs)
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, paragraphs);
        _ = BindingDecks.Bind(deck, Items);
        return BindingDecks.TextOf(box);
    }

    [TestMethod]
    public void AParagraphLoop_RepeatsItsParagraphsAndRemovesTheMarkers()
    {
        Assert.AreEqual("Start/a of T/b of T/c of T/End", Bound("Start", "{{#each items}}", "{{n}} of {{title}}", "{{/each}}", "End"));
    }

    [TestMethod]
    public void TagsAtTheEdgesOfTheParagraphs_NeedNoParagraphOfTheirOwn()
    {
        Assert.AreEqual("0 a/-/1 b/-/2 c/-", Bound("{{#each items}}{{@index}} {{n}}", "-{{/each}}"));
    }

    [TestMethod]
    public void AnEmptyArrayAndNull_RemoveTheParagraphs()
    {
        Assert.AreEqual("a/z", Bound("a", "{{#each none}}", "x", "{{/each}}", "{{#each nothing}}", "y", "{{/each}}", "z"));
    }

    [TestMethod]
    public void ATextOfWhichNothingIsLeft_KeepsOneEmptyParagraph()
    {
        Assert.AreEqual(string.Empty, Bound("{{#each none}}", "x", "{{/each}}"));
    }

    [TestMethod]
    public void NestedLoops_SeeTheirItemAndTheScopesAround()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{#each items}}", "{{n}}", "{{#each sub}}", "{{../n}}{{v}} {{title}}", "{{/each}}", "{{/each}}");

        _ = BindingDecks.Bind(deck, """{ "title": "T", "items": [ { "n": "a", "sub": [ { "v": 1 }, { "v": 2 } ] }, { "n": "b", "sub": [] }, { "n": "c", "sub": [ { "v": 3 } ] } ] }""");

        Assert.AreEqual("a/a1 T/a2 T/b/c/c3 T", BindingDecks.TextOf(box));
    }

    [TestMethod]
    [DataRow("yes", "a/1/z")]
    [DataRow("no", "a/2/z")]
    [DataRow("missing", "a/2/z")]
    public void AConditionOverParagraphs_KeepsOneOfItsParts(string path, string expected)
    {
        Assert.AreEqual(expected, Bound("a", "{{#if " + path + "}}", "1", "{{else}}", "2", "{{/if}}", "z"));
    }

    [TestMethod]
    public void AConditionWithoutElse_CanRemoveItsParagraphs()
    {
        Assert.AreEqual("a/z", Bound("a", "{{#if no}}", "1", "{{/if}}", "z"));
    }

    [TestMethod]
    public void BlocksInsideOfAParagraph_RepeatAndSelectItsRuns()
    {
        Assert.AreEqual("a, b, c.", Bound("{{#each items}}{{n}}{{#if @last}}.{{else}}, {{/if}}{{/each}}"));
        Assert.AreEqual("It is off", Bound("It is {{#if no}}on{{else}}off{{/if}}"));
    }

    [TestMethod]
    public void ALoopOverRuns_KeepsTheFormattingOfEach()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddRuns(deck, ("{{#each items}}", 10), ("{{n}}", 20), (";", 30), ("{{/each}}", 40));

        _ = BindingDecks.Bind(deck, """{ "items": [ { "n": 1 }, { "n": 2 } ] }""");

        Assert.AreEqual("1:20|;:30|2:20|;:30", BindingDecks.RunsOf(box));
    }

    [TestMethod]
    public void RepeatedParagraphs_KeepLevelBulletAndFormatting()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{#each items}}", "{{n}}", "{{/each}}");
        Paragraph template = box.TextBody!.Paragraphs[1];
        template.Level = 2;
        template.Properties.Bullet = new Bullet.Character("*");
        template.Runs.Single().Properties.Bold = true;

        _ = BindingDecks.Bind(deck, Items);

        Assert.HasCount(3, box.TextBody.Paragraphs);
        foreach (Paragraph paragraph in box.TextBody.Paragraphs)
        {
            Assert.AreEqual(2, paragraph.Level);
            Assert.AreEqual(new Bullet.Character("*"), paragraph.Properties.Bullet);
            Assert.IsTrue(paragraph.Runs.Single().Properties.Bold);
        }
    }

    [TestMethod]
    [DataRow("a {{#each items}} b", "{{n}}", "{{/each}}", "in the middle")]
    [DataRow("{{#each items}}", "{{n}}", "x", "is not closed")]
    [DataRow("{{#each items}}", "{{else}}", "{{/each}}", "'{{else}}'")]
    [DataRow("{{#if yes}}", "{{else}}{{else}}", "{{/if}}", "'{{else}}'")]
    [DataRow("{{#if yes}}", "x", "{{/each}}", "closes a block that is not open")]
    [DataRow("{{#each title}}", "x", "{{/each}}", "is not an array")]
    public void ABlockThatCannotBeUsed_IsAnError(string first, string second, string third, string message)
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, "a", first, second, third);

        Assert.Contains(message, BindingDecks.Fail(deck, Items).Single().Message);
    }

    [TestMethod]
    public void AnUnresolvedLoop_StaysAsItIsWritten()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{title}}", "{{#each missing}}", "{{x}} {{title}}", "{{/each}}", "a {{#each gone}}{{title}}{{/each}} z");

        BindResult result = BindingDecks.Bind(deck, Items);

        Assert.AreEqual("T/{{#each missing}}/{{x}} {{title}}/{{/each}}/a {{#each gone}}{{title}}{{/each}} z", BindingDecks.TextOf(box));
        CollectionAssert.AreEqual((string[])["missing", "gone"], result.UnresolvedPaths.Select(static item => item.Path).ToArray());
    }
}
