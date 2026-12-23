// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-102")]
public sealed class ResultBudgetTests
{
    private static readonly ITokenEstimator s_characters = new CharacterEstimator();

    [TestMethod]
    public void Fit_SmallResult_StaysAsItIs()
    {
        const string Json = "{\"items\":[1,2,3]}";
        Assert.AreSame(Json, new ResultBudget(100, s_characters).Fit(Json, TrimmableList.Plain("items")));
    }

    [TestMethod]
    public void Fit_LongList_LosesItsEndAndNamesIt()
    {
        string json = "{\"items\":[" + string.Join(',', Enumerable.Range(0, 100).Select(static i => "{\"ref\":\"slide:" + i + "\"}")) + "]}";
        string result = new ResultBudget(800, s_characters).Fit(json, TrimmableList.Of("items", "ref"));
        Assert.IsLessThanOrEqualTo(800, result.Length);
        var root = JsonElement.Parse(result);
        int kept = root.GetProperty("items").GetArrayLength();
        Assert.IsGreaterThan(20, kept, "The budget is used.");
        Assert.AreEqual("slide:0", root.GetProperty("items")[0].GetProperty("ref").GetString());
        Assert.IsTrue(root.GetProperty("truncated").GetBoolean());
        JsonElement omitted = root.GetProperty("omitted");
        Assert.AreEqual(100 - kept, omitted.GetProperty("count").GetInt32());
        Assert.AreEqual("slide:" + kept, omitted.GetProperty("refs")[0].GetString(), "The first ref is where the list was cut.");
    }

    [TestMethod]
    public void Fit_SeveralLists_GiveWayInOrder()
    {
        string json = "{\"a\":[" + string.Join(',', Enumerable.Repeat("\"xxxxxxxxxx\"", 30)) + "],\"b\":{\"c\":[" + string.Join(',', Enumerable.Repeat("\"yyyyyyyyyy\"", 30)) + "]}}";
        var root = JsonElement.Parse(new ResultBudget(400, s_characters).Fit(json, TrimmableList.Plain("a"), TrimmableList.Plain("b.c")));
        Assert.AreEqual(0, root.GetProperty("a").GetArrayLength());
        Assert.IsGreaterThan(10, root.GetProperty("b").GetProperty("c").GetArrayLength());
    }

    [TestMethod]
    public void Fit_NothingLeftToCut_IsAnError()
    {
        ToolFailureException failure = Assert.ThrowsExactly<ToolFailureException>(
            () => new ResultBudget(100, s_characters).Fit("{\"text\":\"" + new string('x', 200) + "\"}", TrimmableList.Plain("items")));
        Assert.AreEqual("PSA0501", failure.Error.Code);
    }

    [TestMethod]
    public async Task DescribePresentation_LargeDeck_NamesTheMissingSlides()
    {
        const int Budget = 1500;
        using var session = new PresentationSession();
        string slides = string.Join(',', Enumerable.Range(0, 60).Select(static i => "{\"kind\":\"bullets\",\"title\":\"Slide " + i + "\",\"bullets\":[{\"text\":\"First point of the slide\"},{\"text\":\"Second point of the slide\"}]}"));
        DeckHandle deck = (await session.BuildAsync(DeckOutline.FromJson("{\"slides\":[" + slides + "]}"))).Deck!.Value;
        PowerSharpToolFunction tool = PowerSharpTools.Create(new ToolsetOptions { Session = session, MaxResultTokens = Budget }).Cast<PowerSharpToolFunction>().First(static item => item.Name == "describe_presentation");
        string text = (string)(await tool.InvokeAsync())!;
        Assert.IsLessThanOrEqualTo(Budget, ToolsetOptions.Default.Tokens.Count(text));
        var view = JsonElement.Parse(text);
        Schemas.AssertValid(tool.ReturnJsonSchema!.Value, view, "describe_presentation");
        int shown = view.GetProperty("deck").GetProperty("slides").GetArrayLength();
        Assert.IsTrue(view.GetProperty("truncated").GetBoolean());
        string[] refs = [.. await session.ReadAsync(deck, static presentation => presentation.Slides.Select(static slide => AgentInterface.ElementRef.Of(slide).ToString()).ToArray())];
        if (shown < 60)
        {
            Assert.AreEqual(60 - shown, view.GetProperty("omitted").GetProperty("count").GetInt32());
            Assert.AreEqual(refs[shown], view.GetProperty("omitted").GetProperty("refs")[0].GetString());
        }
    }

    [TestMethod]
    public async Task EveryReadTool_TinyBudget_StaysWithinIt()
    {
        const int Budget = 700;
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { MaxResultTokens = Budget });
        string shape = (await test.ShapesAsync(1))[1];
        foreach ((string tool, string arguments) in ((string, string)[])[
            ("describe_presentation", "{\"detail\":\"full\"}"), ("describe_slide", "{\"slide\":\"slide#2\",\"detail\":\"full\"}"), ("describe_template", "{}"),
            ("find_text", "{\"query\":\"e\"}"), ("lint_presentation", "{}"), ("get_schema", "{}"), ("get_schema", "{\"name\":\"deck-operation\"}"),
            ("explain_formatting", "{\"target\":\"" + shape + "/text/para:0/run:0\"}"), ("measure_text", "{\"target\":\"" + shape + "\"}"), ("explain_text_layout", "{\"target\":\"" + shape + "\"}")])
        {
            string text = (string)(await test.InvokeAsync(tool, arguments))!;
            Assert.IsLessThanOrEqualTo(Budget, ToolsetOptions.Default.Tokens.Count(text), tool);
            _ = await test.CallAsync(tool, arguments);
        }
    }

    // One character is one token, which makes the sums of the tests exact.
    private sealed class CharacterEstimator : ITokenEstimator
    {
        public int Count(ReadOnlySpan<char> text)
        {
            return text.Length;
        }
    }
}
