// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>How much of the past a client gets, and which other tasks the agent hears of.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-266")]
public sealed class HistoryTests
{
    [TestMethod]
    [DataRow(null, "client-message-1,said,asked")]
    [DataRow(0, null)]
    [DataRow(1, "asked")]
    [DataRow(2, "said,asked")]
    [DataRow(3, "client-message-1,said,asked")]
    [DataRow(1000, "client-message-1,said,asked")]
    public async Task HistoryLength_TakesTheNewestMessages(int? length, string? expected)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithContents(new Microsoft.Extensions.AI.TextContent("I am going to delete it."), A2ATest.Call("call-1", "apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""")))
            .Respond("Done.").Respond("Done."));
        JsonElement asked = await test.SendAsync(test.Message("Delete it."));
        JsonObject answer = test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), """{"approved":true}""")], taskId: A2ATest.IdOf(asked));
        if (length is { } most)
        {
            answer["configuration"] = new JsonObject { ["historyLength"] = most };
        }

        Assert.AreEqual(expected, HistoryOf(await test.SendAsync(answer)));
        foreach (Way way in Enum.GetValues<Way>())
        {
            JsonObject request = A2ATest.Task(A2ATest.IdOf(asked));
            if (length is not null)
            {
                request["historyLength"] = length;
            }

            Assert.AreEqual(expected, HistoryOf(await test.CallAsync(way, "GetTask", request)));
        }

        // The last answer is in the status and not here as well. The IDs of the host are named by what the message says.
        static string? HistoryOf(JsonElement task)
        {
            Assert.AreEqual("Done.", A2ATest.TextOf(task));
            return !task.TryGetProperty("history", out JsonElement history) ? null
                : string.Join(',', history.EnumerateArray().Select(message => message.GetProperty("role").GetString() == "ROLE_USER" ? message.GetProperty("messageId").GetString()
                    : message.GetProperty("parts")[0].GetProperty("text").GetString()!.StartsWith("I am", StringComparison.Ordinal) ? "said" : "asked"));
        }
    }

    [TestMethod]
    public async Task ReferenceTasks_AreContext_WhenTheyBelongToThePrincipal()
    {
        const string Mine = "A sentence of Ann";
        const string Foreign = "A sentence of Bob";
        ChatScript script = new ChatScript().Respond("The answer to Bob.").Respond("The answer to Ann.").Respond("Done.");
        await using A2ATest test = await A2ATest.CreateAsync(script);
        JsonObject bobs = test.Message(Foreign);
        _ = bobs["message"]!.AsObject().Remove("metadata");
        string foreign = A2ATest.IdOf(await test.SendAsync(bobs, principal: A2ATest.Bob));
        string mine = A2ATest.IdOf(await test.SendAsync(test.Message(Mine)));
        JsonObject request = test.Message("Go on with that.");
        request["message"]!["referenceTaskIds"] = new JsonArray(foreign, mine, "r_no", mine);
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(await test.SendAsync(request)), "Nothing tells that a task belongs to somebody else.");
        string seen = string.Join('\n', test.Kit.Client.Requests[^1].Messages.Select(message => message.Text));
        Assert.Contains(Mine, seen);
        Assert.Contains("The answer to Ann.", seen);
        Assert.DoesNotContain(Foreign, seen);
        Assert.DoesNotContain("The answer to Bob.", seen);
        Assert.DoesNotContain(foreign, seen);
    }

    [TestMethod]
    public async Task ReferenceTasks_StayWithinTheSizeThatTheHostTakes()
    {
        var script = new ChatScript();
        for (int i = 0; i <= HistoryOptions.MaxReferences + 2; i++)
        {
            _ = script.Respond(new string('\u4e00', 9_000));
        }

        await using A2ATest test = await A2ATest.CreateAsync(script);
        var ids = new JsonArray();
        for (int i = 0; i < HistoryOptions.MaxReferences + 2; i++)
        {
            ids.Add((JsonNode)A2ATest.IdOf(await test.SendAsync(test.Message(string.Concat(Enumerable.Repeat("\U0001F600", 5_000))))));
        }

        JsonObject request = test.Message("Go on with these.");
        request["message"]!["referenceTaskIds"] = ids;
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(await test.SendAsync(request)));
    }
}
