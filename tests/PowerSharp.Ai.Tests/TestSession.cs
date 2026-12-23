// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Builder;

namespace PowerSharp.Ai.Tests;

/// <summary>A session with one deck of three slides, and short ways to call its tools.</summary>
internal sealed class TestSession : IDisposable
{
    internal const string Outline = """
        {"title":"Plan 2027","slides":[
          {"kind":"title","title":"Plan 2027","subtitle":"Draft"},
          {"kind":"bullets","title":"Goals","bullets":[{"text":"Grow in the North"},{"text":"Learn faster"},{"text":"Spend less in 2027"}],"notes":"Speak slowly."},
          {"kind":"bullets","title":"Risks","bullets":[{"text":"Costs"}]}]}
        """;

    private TestSession(PresentationSession session, DeckHandle deck, ToolsetOptions? options)
    {
        Session = session;
        Deck = deck;
        Tools = PowerSharpTools.Create((options ?? new ToolsetOptions()) with { Session = session });
    }

    internal PresentationSession Session { get; }

    internal DeckHandle Deck { get; }

    internal IReadOnlyList<AIFunction> Tools { get; }

    internal static async Task<TestSession> CreateAsync(ToolsetOptions? options = null, PresentationSessionOptions? session = null)
    {
        var owner = new PresentationSession(session);
        SessionBuildResult built = await owner.BuildAsync(DeckOutline.FromJson(Outline));
        return new TestSession(owner, built.Deck!.Value, options);
    }

    public void Dispose()
    {
        Session.Dispose();
    }

    internal async Task<string> SlideAsync(int index)
    {
        return await Session.ReadAsync(Deck, presentation => PowerSharp.AgentInterface.ElementRef.Of(presentation.Slides[index]).ToString());
    }

    /// <summary>The refs of the shapes of a slide, in order.</summary>
    internal async Task<string[]> ShapesAsync(int index)
    {
        return await Session.ReadAsync(
            Deck, presentation => (string[])[.. presentation.Slides[index].Shapes.Shapes.Select(static shape => PowerSharp.AgentInterface.ElementRef.Of(shape).ToString())]);
    }

    internal async Task<long> VersionAsync()
    {
        return await Session.ReadAsync(Deck, static presentation => presentation.Version);
    }

    internal PowerSharpToolFunction Tool(string name)
    {
        return (PowerSharpToolFunction)Tools.Single(tool => tool.Name == name);
    }

    internal async Task<object?> InvokeAsync(string name, string arguments = "{}")
    {
        var values = new AIFunctionArguments();
        foreach (JsonProperty member in JsonElement.Parse(arguments).EnumerateObject())
        {
            values[member.Name] = member.Value;
        }

        return await Tool(name).InvokeAsync(values);
    }

    /// <summary>Calls a tool, checks the result against the output schema of the tool, and returns it.</summary>
    internal async Task<JsonElement> CallAsync(string name, string arguments = "{}")
    {
        object? result = await InvokeAsync(name, arguments);
        string text = result as string ?? ((AIContent[])result!).OfType<TextContent>().Single().Text;
        var json = JsonElement.Parse(text);
        if (!json.TryGetProperty("error", out _))
        {
            Schemas.AssertValid(Tool(name).ReturnJsonSchema!.Value, json, name);
        }

        return json;
    }

    internal async Task<JsonElement> ErrorAsync(string name, string arguments, string code)
    {
        JsonElement result = await CallAsync(name, arguments);
        Assert.IsTrue(result.TryGetProperty("error", out JsonElement error), result.ToString());
        Assert.AreEqual(code, error.GetProperty("code").GetString(), result.ToString());
        Assert.IsGreaterThan(0, error.GetProperty("message").GetString()!.Length);
        return error;
    }
}
