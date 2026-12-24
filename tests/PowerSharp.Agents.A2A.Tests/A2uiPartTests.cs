// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>The surfaces of the host for the A2UI extension of A2A (T41.11.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-310")]
[Requirement("FR-AGT-311")]
[Requirement("FR-AGT-303")]
public sealed class A2uiPartTests
{
    private const string Extension = "https://a2ui.org/a2a-extension/a2ui/v1.0";
    private const string Basic = """{"1.0":{"supportedCatalogIds":["https://example.com/other.json","https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"]}}""";

    [TestMethod]
    [DataRow("A2A-Extensions", Basic, true)]
    [DataRow("X-A2A-Extensions", Basic, true)]
    [DataRow(null, Basic, false)]
    [DataRow("A2A-Extensions", null, false)]
    [DataRow("A2A-Extensions", """{"1.0":{"supportedCatalogIds":["https://example.com/other.json"]}}""", false)]
    [DataRow("A2A-Extensions", """{"0.9":{"supportedCatalogIds":["https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"]}}""", false)]
    [DataRow("A2A-Extensions", """{"1.0":{"supportedCatalogIds":"https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"}}""", false)]
    [DataRow("A2A-Extensions", "[]", false)]
    public async Task Surface_IsThereOnlyForWhoCanShowIt(string? header, string? capabilities, bool isThere)
    {
        foreach (Way way in Enum.GetValues<Way>())
        {
            await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete());
            JsonElement asked = await SendAsync(test, way, Offer(test.Message("Delete it."), capabilities), header);
            Assert.AreEqual(TaskStates.InputRequired, A2ATest.StateOf(asked));
            JsonElement[] parts = A2ATest.PartsOf(asked);
            Assert.HasCount(isThere ? 3 : 2, parts);
            Assert.AreEqual(InteractionParts.QuestionType, parts[1].GetProperty("mediaType").GetString(), "The question of PowerSharp is there for everybody.");
            if (isThere)
            {
                Assert.AreEqual("application/a2ui+json", parts[2].GetProperty("mediaType").GetString());
                Assert.AreEqual("application/a2ui+json", parts[2].GetProperty("metadata").GetProperty("mimeType").GetString());
                JsonElement surface = parts[2].GetProperty("data")[0].GetProperty("createSurface");
                Assert.AreEqual(A2ATest.QuestionOf(asked), surface.GetProperty("surfaceId").GetString());
                Assert.Contains("Approve", parts[0].GetProperty("text").GetString()!, "The text says what the surface says.");
            }

            // Nobody offered anything with this request.
            Assert.HasCount(2, A2ATest.PartsOf(await test.GetAsync(A2ATest.IdOf(asked), way)));
        }
    }

    [TestMethod]
    public async Task Stream_EndsWithTheSurface()
    {
        foreach (Way way in Enum.GetValues<Way>())
        {
            await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete());
            using HttpResponseMessage response = await test.RequestAsync(way, "SendStreamingMessage", Offer(test.Message("Delete it."), Basic), headers: [("A2A-Extensions", Extension)]);
            string text = await response.Content.ReadAsStringAsync().WaitAsync(A2ATest.Patience);
            Assert.AreEqual(Extension, response.Headers.GetValues("A2A-Extensions").Single());
            Assert.Contains("createSurface", text.TrimEnd().Split("\n\n")[^1]);
        }
    }

    [TestMethod]
    [DataRow("mediaType")]
    [DataRow("mimeType")]
    public async Task Action_InEitherMarking_AnswersTheQuestion(string mark)
    {
        foreach (Way way in Enum.GetValues<Way>())
        {
            await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete().Respond("Done."));
            JsonElement asked = await SendAsync(test, way, Offer(test.Message("Delete it."), Basic), "X-A2A-Extensions");
            JsonObject message = test.Message([Part(mark, Resolve(A2ATest.QuestionOf(asked), """{"approved":true}"""))], taskId: A2ATest.IdOf(asked));
            JsonElement done = await SendAsync(test, way, Offer(message, Basic), "X-A2A-Extensions");
            Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(done), done.GetRawText());
            CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
        }
    }

    [TestMethod]
    public async Task WrongAction_LeavesTheQuestionOpen()
    {
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete().Respond("Done."));
        JsonElement asked = await SendAsync(test, Way.Http, Offer(test.Message("Delete it."), Basic), "A2A-Extensions");
        string task = A2ATest.IdOf(asked);
        string question = A2ATest.QuestionOf(asked);
        foreach (Way way in Enum.GetValues<Way>())
        {
            // What does not fit is said in the task, like every other wrong answer.
            foreach (JsonObject wrong in (JsonObject[])[Resolve(question, """{"approved":"yes"}"""), Resolve(question, """{"approved":true}""", "powersharp.approveAll")])
            {
                JsonElement still = await SendAsync(test, way, test.Message([Part("mediaType", wrong)], taskId: task), "A2A-Extensions");
                Assert.AreEqual(TaskStates.InputRequired, A2ATest.StateOf(still));
                Assert.AreEqual(question, A2ATest.QuestionOf(still));
            }

            // Another question, a list that is none, and an action where there is no task.
            _ = await test.FailAsync(way, "SendMessage", test.Message([Part("mediaType", Resolve("int_other", """{"approved":true}"""))], taskId: task), A2AError.InvalidParams);
            _ = await test.FailAsync(way, "SendMessage", test.Message([new JsonObject { ["data"] = new JsonObject(), ["mediaType"] = "application/a2ui+json" }], taskId: task), A2AError.InvalidParams);
            _ = await test.FailAsync(way, "SendMessage", test.Message([Part("mediaType", Resolve(question, """{"approved":true}"""))]), A2AError.InvalidParams);
        }

        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Card_DeclaresTheExtension()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        using HttpResponseMessage response = await test.Server.Client.GetAsync(new Uri(AgentCardBuilder.Address, UriKind.Relative));
        var card = JsonElement.Parse(await response.Content.ReadAsStringAsync());
        JsonElement extension = Assert.ContainsSingle(card.GetProperty("capabilities").GetProperty("extensions").EnumerateArray());
        Assert.AreEqual(Extension, extension.GetProperty("uri").GetString());
        Assert.IsFalse(extension.GetProperty("required").GetBoolean());
        Assert.AreEqual(
            """{"supportedCatalogIds":["https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"],"acceptsInlineCatalogs":false}""",
            JsonSerializer.Serialize(extension.GetProperty("params")));
    }

    [TestMethod]
    public void Offer_CountsForItsMessageOnly()
    {
        var http = new DefaultHttpContext();
        var message = new InputMessage("m", null, null, [], [], null) { CanShowA2ui = true };
        Assert.IsFalse(A2uiParts.IsWanted(http.Request, message));
        http.Request.Headers["A2A-Extensions"] = "urn:other, " + Extension;
        Assert.IsTrue(A2uiParts.IsWanted(http.Request, message));
        Assert.IsFalse(A2uiParts.IsWanted(http.Request, message with { CanShowA2ui = false }));
    }

    private static JsonObject Offer(JsonObject request, string? capabilities)
    {
        if (capabilities is not null)
        {
            JsonObject message = request["message"]!.AsObject();
            JsonObject metadata = message["metadata"]?.AsObject() ?? [];
            metadata["a2uiRendererCapabilities"] = JsonNode.Parse(capabilities);
            message["metadata"] ??= metadata;
        }

        return request;
    }

    private static JsonObject Resolve(string interaction, string response, string name = "powersharp.resolve")
    {
        return new JsonObject
        {
            ["version"] = "1.0",
            ["action"] = new JsonObject
            {
                ["name"] = name,
                ["surfaceId"] = interaction,
                ["sourceComponentId"] = "approveButton",
                ["timestamp"] = "2026-03-01T10:00:00Z",
                ["context"] = new JsonObject { ["interactionId"] = interaction, ["response"] = JsonNode.Parse(response) },
            },
        };
    }

    private static JsonObject Part(string mark, JsonObject message)
    {
        var part = new JsonObject { ["data"] = new JsonArray(message.DeepClone()) };
        part[mark == "mediaType" ? mark : "metadata"] = mark == "mediaType" ? "application/a2ui+json" : new JsonObject { ["mimeType"] = "application/a2ui+json" };
        return part;
    }

    private static async Task<JsonElement> SendAsync(A2ATest test, Way way, JsonObject request, string? header)
    {
        using HttpResponseMessage response = await test.RequestAsync(way, "SendMessage", request, headers: header is null ? [] : [(header, Extension)]);
        string text = await response.Content.ReadAsStringAsync().WaitAsync(A2ATest.Patience);
        Assert.IsTrue(response.IsSuccessStatusCode, text);
        JsonElement answer = A2ATest.Unwrap(way, JsonElement.Parse(text));
        ProtocolSchema.Instance.AssertValid(answer, "SendMessageResponse");
        return answer.GetProperty("task");
    }
}
