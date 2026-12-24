// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-202")]
[Requirement("FR-AGT-213")]
public sealed class StreamOrderingTests
{
    [TestMethod]
    public async Task Run_WithTextAndTools_HasItsEventsInOrder()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Apply("a", AgUiTest.SetTitle("slide:256", "New")), AgUiTest.Call("b", "describe_presentation")))
            .Turn(turn => turn.StreamText("Do", "ne.")));
        AgUiStream stream = await test.StreamAsync(test.Input("Change it."));
        CollectionAssert.AreEqual((string[])["RUN_STARTED", "STATE_SNAPSHOT"], stream.Types[..2]);
        Assert.AreEqual("success", stream.Outcome);
        Assert.AreEqual(1, stream.Types.Count(type => type == "RUN_STARTED"));
        foreach (string call in (string[])["a", "b"])
        {
            string[] events = [.. stream.Events.Where(item => item.TryGetProperty("toolCallId", out JsonElement id) && id.GetString() == call).Select(StreamRules.TypeOf).Distinct()];
            CollectionAssert.AreEqual((string[])["TOOL_CALL_START", "TOOL_CALL_ARGS", "TOOL_CALL_END", "TOOL_CALL_RESULT"], events);
        }

        Assert.AreEqual("Done.", string.Concat(stream.Of("TEXT_MESSAGE_CONTENT").Select(item => item.GetProperty("delta").GetString())));
        Assert.AreEqual("New", (await test.TitlesAsync())[0]);
    }

    [TestMethod]
    public async Task Image_OfASlide_IsAReferenceAndNotSent()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("a", "render_slide", """{"slide":"slide:256"}""")))
            .Respond("I have seen it."));
        AgUiStream stream = await test.StreamAsync(test.Input("Look at it."));
        string content = Assert.ContainsSingle(stream.Of("TOOL_CALL_RESULT")).GetProperty("content").GetString()!;
        Assert.Contains("slide:256", content);
        Assert.DoesNotContain("base64", content);
        Assert.DoesNotContain("iVBOR", stream.Text, "No PNG is in the stream.");
    }

    [TestMethod]
    public async Task Failure_InTheMiddle_ClosesWhatWasOpen()
    {
        // The model breaks off while it speaks, and never recovers.
        var script = new ChatScript();
        for (int i = 0; i < 3; i++)
        {
            _ = script.Turn(turn => turn.StreamText("Half of", " a sentence").ThrowAfterChunks(1, new InvalidOperationException("broken")));
        }

        await using AgUiTest test = await AgUiTest.CreateAsync(script);
        AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
        Assert.AreEqual("RUN_ERROR", stream.Types[^1]);
        Assert.AreEqual(stream.Of("TEXT_MESSAGE_START").Length, stream.Of("TEXT_MESSAGE_END").Length);
    }
}
