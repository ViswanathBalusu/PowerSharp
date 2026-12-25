// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Agents.Tests.State;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>What holds for every stream of the adapter: the shape of each event, as the published schema has it, and their order (FR-AGT-202, FR-AGT-207).</summary>
internal static class StreamRules
{
    /// <summary>Reads the bytes of an event stream, which has nothing but data fields, comments and line feeds (FR-AGT-200).</summary>
    internal static (List<JsonElement> Events, int Comments) Parse(string stream)
    {
        Assert.DoesNotContain("\r", stream);
        Assert.EndsWith("\n\n", stream);
        var events = new List<JsonElement>();
        int comments = 0;
        foreach (string block in stream[..^2].Split("\n\n"))
        {
            Assert.DoesNotContain("\n", block, "Each event is one line.");
            if (block.StartsWith(':'))
            {
                comments++;
                continue;
            }

            Assert.StartsWith("data: ", block);
            events.Add(JsonElement.Parse(block["data: ".Length..], new JsonDocumentOptions { MaxDepth = 1_024, AllowDuplicateProperties = false }));
        }

        return (events, comments);
    }

    /// <summary>Checks a whole stream.</summary>
    /// <returns>The state that a client has at the end, or <see langword="null"/> when there was none.</returns>
    internal static JsonElement? Check(IReadOnlyList<JsonElement> events, string threadId, string runId)
    {
        string all = string.Join('\n', events.Select(item => item.GetRawText()));
        Assert.IsNotEmpty(events);
        foreach (JsonElement item in events)
        {
            IReadOnlyList<string> errors = SpecSchema.Instance.Validate(item);
            Assert.IsEmpty(errors, string.Join('\n', errors) + "\n" + item.GetRawText());
        }

        string first = TypeOf(events[0]);
        Assert.IsTrue(first is "RUN_STARTED" or "RUN_ERROR", all);
        var texts = new HashSet<string>();
        var thoughts = new HashSet<string>();
        var spans = new HashSet<string>();
        var calls = new HashSet<string>();
        var steps = new List<string>();
        var unanswered = new List<string>();
        byte[]? state = null;
        for (int i = 0; i < events.Count; i++)
        {
            JsonElement item = events[i];
            string type = TypeOf(item);
            bool isLast = i == events.Count - 1;
            Assert.AreEqual(isLast, type is "RUN_FINISHED" or "RUN_ERROR", "There is one end, and it is the last event.\n" + all);
            Assert.AreEqual(i == 0, type == "RUN_STARTED" || (i == 0 && first == "RUN_ERROR"), all);
            switch (type)
            {
                case "RUN_STARTED":
                    Assert.AreEqual("1.0", item.GetProperty("protocolVersion").GetString());
                    Assert.AreEqual(threadId, item.GetProperty("threadId").GetString());
                    Assert.AreEqual(runId, item.GetProperty("runId").GetString());
                    break;
                case "RUN_FINISHED":
                    Assert.AreEqual(threadId, item.GetProperty("threadId").GetString());
                    Assert.AreEqual(runId, item.GetProperty("runId").GetString());
                    Assert.IsTrue(item.TryGetProperty("outcome", out JsonElement outcome), all);
                    if (outcome.TryGetProperty("pendingToolCallIds", out JsonElement pending))
                    {
                        CollectionAssert.AreEqual(unanswered, pending.EnumerateArray().Select(id => id.GetString()).ToArray(), "The list agrees with the stream.\n" + all);
                    }
                    else if (outcome.GetProperty("type").ValueEquals("success"))
                    {
                        Assert.IsEmpty(unanswered, all);
                    }

                    break;
                case "TEXT_MESSAGE_START":
                    Assert.IsTrue(texts.Add(Id("messageId")), all);
                    break;
                case "TEXT_MESSAGE_CONTENT":
                    Assert.Contains(Id("messageId"), texts, all);
                    Assert.AreNotEqual(string.Empty, Id("delta"));
                    break;
                case "TEXT_MESSAGE_END":
                    Assert.IsTrue(texts.Remove(Id("messageId")), all);
                    break;
                case "REASONING_START":
                    Assert.IsTrue(spans.Add(Id("messageId")), all);
                    break;
                case "REASONING_MESSAGE_START":
                    Assert.Contains(Id("messageId"), spans, all);
                    Assert.IsTrue(thoughts.Add(Id("messageId")), all);
                    break;
                case "REASONING_MESSAGE_CONTENT":
                    Assert.Contains(Id("messageId"), thoughts, all);
                    Assert.AreNotEqual(string.Empty, Id("delta"));
                    break;
                case "REASONING_MESSAGE_END":
                    Assert.IsTrue(thoughts.Remove(Id("messageId")), all);
                    break;
                case "REASONING_END":
                    Assert.DoesNotContain(Id("messageId"), thoughts, all);
                    Assert.IsTrue(spans.Remove(Id("messageId")), all);
                    break;
                case "TOOL_CALL_START":
                    Assert.IsTrue(calls.Add(Id("toolCallId")), all);
                    unanswered.Add(Id("toolCallId"));
                    break;
                case "TOOL_CALL_ARGS":
                    Assert.Contains(Id("toolCallId"), calls, all);
                    break;
                case "TOOL_CALL_END":
                    Assert.IsTrue(calls.Remove(Id("toolCallId")), all);
                    break;
                case "TOOL_CALL_RESULT":
                    Assert.DoesNotContain(Id("toolCallId"), calls, "A result follows the end of its call.\n" + all);
                    Assert.DoesNotContain("base64", Id("content"));
                    _ = unanswered.Remove(Id("toolCallId"));
                    break;
                case "STEP_STARTED":
                    Assert.DoesNotContain(Id("stepName"), steps, all);
                    steps.Add(Id("stepName"));
                    break;
                case "STEP_FINISHED":
                    Assert.IsTrue(steps.Remove(Id("stepName")), all);
                    break;
                case "STATE_SNAPSHOT":
                    state = Encoding.UTF8.GetBytes(item.GetProperty("snapshot").GetRawText());
                    break;
                case "STATE_DELTA":
                    Assert.IsNotNull(state, "A patch follows a snapshot.\n" + all);
                    state = JsonPatch.Apply(state, Encoding.UTF8.GetBytes(item.GetProperty("delta").GetRawText()));
                    break;
            }

            string Id(string name)
            {
                return item.GetProperty(name).GetString()!;
            }
        }

        Assert.IsEmpty(texts, all);
        Assert.IsEmpty(thoughts, all);
        Assert.IsEmpty(spans, all);
        Assert.IsEmpty(calls, all);
        Assert.IsEmpty(steps, all);
        return state is null ? null : JsonElement.Parse(state);
    }

    internal static string TypeOf(JsonElement item)
    {
        return item.GetProperty("type").GetString()!;
    }
}
