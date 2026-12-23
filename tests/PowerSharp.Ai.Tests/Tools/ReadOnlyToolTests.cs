// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-010")]
public sealed class ReadOnlyToolTests
{
    [TestMethod]
    [DataRow("outline")]
    [DataRow("content")]
    [DataRow("layout")]
    [DataRow("style")]
    [DataRow("full")]
    public async Task DescribePresentation_EveryDetail_HasTheSlidesAndIsCompact(string detail)
    {
        using TestSession test = await TestSession.CreateAsync();
        string text = (string)(await test.InvokeAsync("describe_presentation", "{\"detail\":\"" + detail + "\"}"))!;
        Assert.DoesNotContain('\n', text);
        JsonElement view = await test.CallAsync("describe_presentation", "{\"detail\":\"" + detail + "\"}");
        JsonElement slides = view.GetProperty("deck").GetProperty("slides");
        Assert.AreEqual(3, slides.GetArrayLength());
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(await test.SlideAsync(i), slides[i].GetProperty("ref").GetString());
        }

        StringAssert.Contains(text, "Goals");
    }

    [TestMethod]
    public async Task DescribeSlide_One_HasOnlyThatSlide()
    {
        using TestSession test = await TestSession.CreateAsync();
        string slide = await test.SlideAsync(1);
        JsonElement view = await test.CallAsync("describe_slide", "{\"slide\":\"" + slide + "\"}");
        Assert.AreEqual(slide, view.GetProperty("deck").GetProperty("slides").EnumerateArray().Single().GetProperty("ref").GetString());
        string text = view.ToString();
        StringAssert.Contains(text, "Grow in the North");
        StringAssert.Contains(text, "Speak slowly.");
        Assert.DoesNotContain("Costs", text);
        JsonElement byNumber = await test.CallAsync("describe_slide", "{\"slide\":\"slide#2\",\"includeNotes\":false}");
        Assert.DoesNotContain("Speak slowly.", byNumber.ToString());
        StringAssert.Contains(byNumber.ToString(), "Grow in the North");
    }

    [TestMethod]
    public async Task DescribeSlide_RefOfAShape_IsTheWrongKind()
    {
        using TestSession test = await TestSession.CreateAsync();
        _ = await test.ErrorAsync("describe_slide", "{\"slide\":\"" + (await test.ShapesAsync(0))[0] + "\"}", "PSA3804");
    }

    [TestMethod]
    public async Task DescribeTemplate_BuiltInDeck_HasLayoutsWithCapacity()
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement view = await test.CallAsync("describe_template");
        int layouts = await test.Session.ReadAsync(test.Deck, static deck => deck.Layouts.Count);
        Assert.AreEqual(layouts, view.GetProperty("layouts").GetArrayLength());
        JsonElement size = view.GetProperty("slideSize");
        Assert.AreEqual(12_192_000, size.GetProperty("widthEmu").GetInt64());
        Assert.AreEqual(6_858_000, size.GetProperty("heightEmu").GetInt64());
        JsonElement theme = view.GetProperty("themes")[0];
        StringAssert.Matches(theme.GetProperty("colors").GetProperty("accent1").GetString()!, new("^#?[0-9A-Fa-f]{6}$"));
        JsonElement placeholder = view.GetProperty("layouts").EnumerateArray().SelectMany(static layout => layout.GetProperty("placeholders").EnumerateArray())
            .First(static item => item.GetProperty("type").GetString() == "title");
        Assert.IsGreaterThan(0, placeholder.GetProperty("capacityCharacters").GetInt32());
        Assert.IsGreaterThan(0, placeholder.GetProperty("bounds").GetProperty("cx").GetInt64());
    }

    [TestMethod]
    [Requirement("FR-AIS-105")]
    public async Task FindText_Word_GivesRefsThatResolve()
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement result = await test.CallAsync("find_text", "{\"query\":\"2027\"}");
        JsonElement[] matches = [.. result.GetProperty("matches").EnumerateArray()];
        Assert.HasCount(2, matches);
        Assert.IsFalse(result.GetProperty("hasMore").GetBoolean());
        Assert.AreEqual("2027", matches[0].GetProperty("text").GetString());
        StringAssert.Contains(matches[1].GetProperty("snippet").GetString(), "Spend less in");
        JsonElement again = await test.CallAsync("find_text", "{\"query\":\"2027\",\"within\":[\"" + matches[1].GetProperty("ref").GetString() + "\"]}");
        Assert.AreEqual(1, again.GetProperty("matches").GetArrayLength());
        JsonElement first = await test.CallAsync("find_text", "{\"query\":\"2027\",\"maxMatches\":1}");
        Assert.AreEqual(1, first.GetProperty("matches").GetArrayLength());
        Assert.IsTrue(first.GetProperty("hasMore").GetBoolean());
    }

    [TestMethod]
    [Requirement("FR-AIS-105")]
    public async Task FindText_Options_AreHeeded()
    {
        using TestSession test = await TestSession.CreateAsync();
        Assert.AreEqual(1, await Count("{\"query\":\"GOALS\"}"));
        Assert.AreEqual(0, await Count("{\"query\":\"GOALS\",\"matchCase\":true}"));
        Assert.AreEqual(0, await Count("{\"query\":\"Goal\",\"wholeWords\":true}"));
        Assert.AreEqual(1, await Count("{\"query\":\"slowly\"}"));
        Assert.AreEqual(0, await Count("{\"query\":\"slowly\",\"scopes\":[\"slides\"]}"));
        Assert.AreEqual(2, await Count("{\"query\":\"20[0-9]{2}\",\"regex\":true}"));

        async Task<int> Count(string arguments)
        {
            return (await test.CallAsync("find_text", arguments)).GetProperty("matches").GetArrayLength();
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-105")]
    public async Task FindText_BadOrSlowRegex_IsAnError()
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement error = await test.ErrorAsync("find_text", "{\"query\":\"(open\",\"regex\":true}", "PSA3805");
        Assert.AreEqual("/query", error.GetProperty("jsonPointer").GetString());
        string shape = (await test.ShapesAsync(1))[0];
        JsonElement applied = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + shape + "\",\"text\":\"" + new string('a', 60) + "!\"}]}");
        Assert.AreEqual("applied", applied.GetProperty("status").GetString());
        JsonElement slow = await test.CallAsync("find_text", "{\"query\":\"^(a+)+\\\\1b$\",\"regex\":true}");
        Assert.IsTrue(slow.TryGetProperty("error", out JsonElement stopped), "The catastrophic expression must be stopped.");
        StringAssert.StartsWith(stopped.GetProperty("code").GetString(), "PSA05");
    }

    [TestMethod]
    public async Task GetSchema_NamesAndDocuments_AreThePublishedOnes()
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement list = await test.CallAsync("get_schema");
        string root = Path.Combine(CorpusApi.Default.RepositoryRoot, "schemas", "agent");
        string[] published = [.. Directory.EnumerateFiles(root, "*.schema.json", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')[..^".schema.json".Length]).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(published, list.GetProperty("names").EnumerateArray().Select(static name => name.GetString()).Order(StringComparer.Ordinal).ToArray());
        foreach (string name in (string[])["operations/setText", "setText"])
        {
            JsonElement one = await test.CallAsync("get_schema", "{\"name\":\"" + name + "\"}");
            Assert.AreEqual("operations/setText", one.GetProperty("name").GetString());
            string text = await File.ReadAllTextAsync(Path.Combine(root, "operations", "setText.schema.json"));
            Assert.IsTrue(JsonElement.DeepEquals(JsonElement.Parse(text), one.GetProperty("schema")));
        }

        JsonElement error = await test.ErrorAsync("get_schema", "{\"name\":\"operations/setTxt\"}", "PSA3803");
        Assert.IsTrue(error.GetProperty("expected").EnumerateArray().Any(static item => item.GetString() == "operations/setText"), error.ToString());
        JsonElement all = await test.CallAsync("get_schema", "{\"name\":\"deck-operation\"}");
        Assert.IsTrue(all.GetProperty("truncated").GetBoolean());
        Assert.AreEqual(published.Count(static name => name.StartsWith("operations/", StringComparison.Ordinal)), all.GetProperty("names").GetArrayLength());
    }

    [TestMethod]
    public async Task TextReads_TitleOfASlide_Answer()
    {
        using TestSession test = await TestSession.CreateAsync();
        string shape = (await test.ShapesAsync(1))[0];
        JsonElement measured = await test.CallAsync("measure_text", "{\"target\":\"" + shape + "\"}");
        Assert.IsTrue(measured.GetProperty("fits").GetBoolean());
        _ = await test.CallAsync("explain_text_layout", "{\"target\":\"" + shape + "\"}");
        JsonElement formatting = await test.CallAsync("explain_formatting", "{\"target\":\"" + shape + "/text/para:0/run:0\"}");
        Assert.IsGreaterThan(0, formatting.GetProperty("properties").GetArrayLength());
        _ = await test.ErrorAsync("measure_text", "{\"target\":\"" + await test.SlideAsync(0) + "\"}", "PSA3804");
    }

    [TestMethod]
    public async Task Results_HiddenCharactersInTheDeck_StayEscaped()
    {
        using TestSession test = await TestSession.CreateAsync();
        string shape = (await test.ShapesAsync(1))[0];
        _ = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + shape + "\",\"text\":\"pay\\u202Egnp.exe\"}]}");
        foreach (string tool in (string[])["describe_presentation", "find_text"])
        {
            string text = (string)(await test.InvokeAsync(tool, tool == "find_text" ? "{\"query\":\"pay\"}" : "{}"))!;
            Assert.DoesNotContain('\u202E', text);
            StringAssert.Contains(text.ToUpperInvariant(), "\\U202E");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Agent)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public async Task CorpusDecks_Reads_EqualTheLibraryAndMatchTheSchemas()
    {
        CorpusFile[] files =
        [
            .. CorpusApi.Query("format:pptx and not malformed and not hostile")
                .Where(static file => file.IsCached && file.Size < 200_000 && file.Id.StartsWith("team-authored/", StringComparison.Ordinal)).Take(3),
        ];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache holds no team-authored deck. Fill it with: " + CorpusApi.FetchCommand);
        }

        foreach (CorpusFile file in files)
        {
            byte[] bytes = file.ReadAllBytes();
            using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { MaxResultTokens = 1_000_000 });
            using var stream = new MemoryStream(bytes);
            DeckHandle deck = await test.Session.OpenAsync(stream);
            using var direct = Presentation.Load(new MemoryStream(bytes));
            string text = (string)(await test.InvokeAsync("describe_presentation", "{\"deck\":\"" + deck + "\"}"))!;
            Assert.AreEqual(direct.Describe(new DescribeOptions(DetailLevel.Content)).ToJson(), text, file.Id);
            _ = await test.CallAsync("describe_presentation", "{\"deck\":\"" + deck + "\",\"detail\":\"outline\"}");
            _ = await test.CallAsync("describe_template", "{\"deck\":\"" + deck + "\"}");
        }
    }
}
