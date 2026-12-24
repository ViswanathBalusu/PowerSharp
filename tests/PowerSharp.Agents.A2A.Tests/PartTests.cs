// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>What a client sends and what it gets: texts, files, URLs and data. <see cref="SmokeTests"/> checks that nothing went out to the network.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-259")]
[Requirement("FR-AGT-260")]
[Requirement("SR-AGT-021")]
public sealed class PartTests
{
    private const string Yes = """{"approved":true}""";
    private const string Url = "https://files.example.com/notes.txt";

    private static readonly byte[] s_notes = "# Notes\n\nThe quarter was good.\n"u8.ToArray();

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task TextsAndFiles_AreOneMessageWithUploads(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Thanks."));
        JsonObject file = Raw(s_notes, "notes.md", "text/markdown");
        JsonElement task = await test.SendAsync(test.Message([A2ATest.Text("Use this"), file, Raw(A2ATest.Deck("Three"), "old.pptx", null), A2ATest.Text("for the deck.")]), way);
        IReadOnlyList<UploadRecord> uploads = await test.Host.Artifacts.ListUploadsAsync(A2ATest.Ann, test.Workspace);
        CollectionAssert.AreEquivalent((string[])["notes.md", "old.pptx"], uploads.Select(upload => upload.Name).ToArray());
        var message = (UserMessage)(await test.Host.Threads.GetAsync(A2ATest.Ann, test.Workspace, A2ATest.ContextOf(task))).Messages[0];
        Assert.AreEqual("Use this\n\nfor the deck.", message.Text.ReplaceLineEndings("\n"));
        CollectionAssert.AreEquivalent(uploads.Select(upload => upload.Id).ToArray(), message.Uploads.ToArray());
        JsonElement named = task.GetProperty("history")[0].GetProperty("metadata").GetProperty("powersharp").GetProperty("uploads");
        CollectionAssert.AreEqual(message.Uploads.ToArray(), named.EnumerateArray().Select(id => id.GetString()).ToArray());
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync(), "An upload changes no deck.");
    }

    [TestMethod]
    public async Task File_IsWhatItsContentIs()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Thanks."));
        _ = await test.SendAsync(test.Message([A2ATest.Text("Look"), Raw(s_notes, "photo.png", "image/png")]));
        UploadRecord upload = Assert.ContainsSingle(await test.Host.Artifacts.ListUploadsAsync(A2ATest.Ann, test.Workspace));
        Assert.AreEqual(("text/markdown", UploadType.Text), (upload.MediaType, upload.Type));

        foreach (Way way in Enum.GetValues<Way>())
        {
            JsonObject program = Raw([0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00], "photo.png", "image/png");
            (_, JsonElement[] details) = await test.FailAsync(way, "SendMessage", test.Message([A2ATest.Text("Look"), Raw(s_notes, "a.md", null), program]), A2AError.ContentTypeNotSupported);
            Assert.AreEqual("message.parts[2]", A2ATest.FieldOf(details));
        }

        Assert.HasCount(1, await test.Host.Artifacts.ListUploadsAsync(A2ATest.Ann, test.Workspace), "The file beside it is not kept.");
    }

    [TestMethod]
    [DataRow("IyBO", true)]
    [DataRow("IyBOb3Rlcw", true)]
    [DataRow("IyA_Pj8-", true)]
    [DataRow("IyBO*", false)]
    [DataRow("I", false)]
    public async Task Content_IsBase64OfEitherAlphabet(string raw, bool isValid)
    {
        await using A2ATest test = await A2ATest.CreateAsync(isValid ? new ChatScript().Respond("Thanks.") : new ChatScript());
        JsonObject request = test.Message([A2ATest.Text("Look"), new JsonObject { ["raw"] = raw }]);
        if (isValid)
        {
            Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(await test.SendAsync(request)));
        }
        else
        {
            (_, JsonElement[] details) = await test.FailAsync(Way.Http, "SendMessage", request, A2AError.InvalidParams);
            Assert.AreEqual("message.parts[1].raw", A2ATest.FieldOf(details));
        }
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task Url_WithoutAResolver_IsRefused(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        JsonObject request = test.Message([A2ATest.Text("Look"), new JsonObject { ["url"] = Url }]);
        _ = request["message"]!.AsObject().Remove("metadata");
        (string message, JsonElement[] details) = await test.FailAsync(way, "SendMessage", request, A2AError.ContentTypeNotSupported);
        Assert.AreEqual("message.parts[1].url", A2ATest.FieldOf(details));
        Assert.DoesNotContain("files.example.com", message);
        Assert.HasCount(1, await test.Host.Workspaces.ListAsync(A2ATest.Ann), "No workspace was made for it.");
    }

    [TestMethod]
    public async Task Url_GoesToTheResolverOfTheApplication_WhichMayRefuseIt()
    {
        var resolver = new Resolver();
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Thanks."), options: A2ATest.Options with { UrlPartResolver = resolver });
        _ = await test.SendAsync(test.Message([A2ATest.Text("Look"), new JsonObject { ["url"] = Url, ["filename"] = "notes.md", ["mediaType"] = "text/plain" }]));
        UploadRecord upload = Assert.ContainsSingle(await test.Host.Artifacts.ListUploadsAsync(A2ATest.Ann, test.Workspace));
        Assert.AreEqual(("notes.md", "text/markdown"), (upload.Name, upload.MediaType));
        Assert.AreEqual((A2ATest.Ann.Id, new Uri(Url), "text/plain"), resolver.Asked);

        foreach (string url in (string[])["https://other.example.com/a", "notes.txt", "file:///etc/hosts"])
        {
            JsonObject request = test.Message([A2ATest.Text("Look"), new JsonObject { ["url"] = url }]);
            _ = await test.FailAsync(Way.Http, "SendMessage", request, A2AError.ContentTypeNotSupported);
        }

        Assert.HasCount(1, await test.Host.Artifacts.ListUploadsAsync(A2ATest.Ann, test.Workspace));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("application/json")]
    [DataRow("application/vnd.powersharp.interaction+json")]
    [DataRow("application/a2ui+json")]
    public async Task Data_OfATypeThatIsNotDocumented_IsRefused(string? mediaType)
    {
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete());
        var part = new JsonObject { ["data"] = new JsonObject { ["approved"] = true } };
        if (mediaType is not null)
        {
            part["mediaType"] = mediaType;
        }

        foreach (Way way in Enum.GetValues<Way>())
        {
            (_, JsonElement[] details) = await test.FailAsync(way, "SendMessage", test.Message([A2ATest.Text("Look"), part.DeepClone().AsObject()]), A2AError.ContentTypeNotSupported);
            Assert.AreEqual("message.parts[1].mediaType", A2ATest.FieldOf(details));
        }

        string id = A2ATest.IdOf(await test.SendAsync(test.Message("Delete it.")));
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message([part.DeepClone().AsObject()], taskId: id), A2AError.ContentTypeNotSupported);
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message([Raw(s_notes, "a.md", null)], taskId: id), A2AError.InvalidParams);
        Assert.AreEqual(TaskStates.InputRequired, A2ATest.StateOf(await test.GetAsync(id)));
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task SmallFile_IsInTheAnswer_AndALargerOneIsNamed(Way way)
    {
        // The size of the file is known when it was made once.
        (long size, byte[] content) = await MeasureAsync();
        JsonElement part = PartOf(await ExportAsync(size + 1, null));
        CollectionAssert.AreEqual(content, part.GetProperty("raw").GetBytesFromBase64());
        Assert.IsFalse(part.TryGetProperty("url", out _));

        part = PartOf(await ExportAsync(size, null));
        Assert.IsFalse(part.TryGetProperty("raw", out _));
        Assert.StartsWith("http://localhost/files/", part.GetProperty("url").GetString()!);

        Assert.IsTrue(PartOf(await ExportAsync(size + 1, ["text/plain", "image/*"])).TryGetProperty("raw", out _));
        Assert.IsTrue(PartOf(await ExportAsync(size + 1, ["text/plain", "application/pdf"])).TryGetProperty("url", out _));
        Assert.IsTrue(PartOf(await ExportAsync(0, null)).TryGetProperty("url", out _));

        async Task<JsonElement> ExportAsync(long most, string[]? accepted)
        {
            await using A2ATest test = await A2ATest.CreateAsync(Export(), options: A2ATest.Options with { MaxInlineArtifactBytes = most });
            JsonElement asked = await test.SendAsync(test.Message("Export slide 2."), way);
            JsonObject answer = test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), Yes)], taskId: A2ATest.IdOf(asked));
            if (accepted is not null)
            {
                answer["configuration"] = new JsonObject { ["acceptedOutputModes"] = new JsonArray([.. accepted.Select(mode => (JsonNode)mode)]) };
            }

            JsonElement task = await test.SendAsync(answer, way);
            Assert.AreEqual("Here it is.", A2ATest.TextOf(task));
            JsonElement artifact = Assert.ContainsSingle(task.GetProperty("artifacts").EnumerateArray());
            ArtifactRecord record = Assert.ContainsSingle(await test.Host.Artifacts.ListArtifactsAsync(A2ATest.Ann, test.Workspace));
            Assert.AreEqual(record.Id, artifact.GetProperty("artifactId").GetString());
            Assert.AreEqual("second.png", artifact.GetProperty("name").GetString());
            Assert.Contains("image/png", artifact.GetProperty("description").GetString()!);

            // A question about the task has no list of types with it, so it always gets the address.
            JsonElement again = PartOf(await test.GetAsync(A2ATest.IdOf(task), way));
            Assert.AreEqual($"http://localhost/files/{test.Workspace}/{record.Id}", again.GetProperty("url").GetString());
            JsonElement listed = (await test.CallAsync(way, "ListTasks", new JsonObject { ["includeArtifacts"] = true })).GetProperty("tasks")[0];
            Assert.IsTrue(JsonElement.DeepEquals(again, PartOf(listed)));
            return task;
        }

        static JsonElement PartOf(JsonElement task)
        {
            JsonElement part = Assert.ContainsSingle(task.GetProperty("artifacts")[0].GetProperty("parts").EnumerateArray());
            Assert.AreEqual("image/png", part.GetProperty("mediaType").GetString());
            Assert.AreEqual("second.png", part.GetProperty("filename").GetString());
            return part;
        }
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task File_ComesOnceInAStream(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(Export());
        JsonElement asked = await test.SendAsync(test.Message("Export slide 2."), way);
        IReadOnlyList<JsonElement> events = await test.StreamAsync(way, "SendStreamingMessage", test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), Yes)], taskId: A2ATest.IdOf(asked)));
        JsonElement update = Assert.ContainsSingle(events.Where(item => item.TryGetProperty("artifactUpdate", out _))).GetProperty("artifactUpdate");
        Assert.IsTrue(update.GetProperty("lastChunk").GetBoolean());
        Assert.AreEqual("second.png", update.GetProperty("artifact").GetProperty("name").GetString());
        Assert.IsGreaterThan(0, update.GetProperty("artifact").GetProperty("parts")[0].GetProperty("raw").GetBytesFromBase64().Length);
        Assert.AreEqual(TaskStates.Completed, A2AStream.StateOf(events[^1]));
    }

    [TestMethod]
    [DataRow("", "image/png", true)]
    [DataRow("*/*", "image/png", true)]
    [DataRow("IMAGE/PNG", "image/png", true)]
    [DataRow("image/*;q=0.5", "image/png", true)]
    [DataRow("image", "image/png", false)]
    [DataRow("application/*", "image/png", false)]
    public void AcceptedModes_AreTypesAndRanges(string mode, string mediaType, bool isAccepted)
    {
        Assert.AreEqual(isAccepted, ArtifactMapper.Accepts(mode.Length == 0 ? [] : ["text/plain", mode], mediaType));
    }

    private static ChatScript Export()
    {
        return new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(A2ATest.Call("call-1", "export_presentation", """{"format":"png","slides":["slide:257"],"output":{"target":"second.png"}}""")))
            .Respond("Here it is.");
    }

    private static async Task<(long Size, byte[] Content)> MeasureAsync()
    {
        await using A2ATest test = await A2ATest.CreateAsync(Export());
        JsonElement asked = await test.SendAsync(test.Message("Export slide 2."));
        _ = await test.SendAsync(test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), Yes)], taskId: A2ATest.IdOf(asked)));
        ArtifactRecord record = Assert.ContainsSingle(await test.Host.Artifacts.ListArtifactsAsync(A2ATest.Ann, test.Workspace));
        using var copy = new MemoryStream();
        await using Stream stream = await test.Host.Artifacts.OpenArtifactAsync(A2ATest.Ann, test.Workspace, record.Id);
        await stream.CopyToAsync(copy);
        Assert.AreEqual(record.Size, copy.Length);
        return (record.Size, copy.ToArray());
    }

    private static JsonObject Raw(byte[] content, string filename, string? mediaType)
    {
        var part = new JsonObject { ["raw"] = Convert.ToBase64String(content), ["filename"] = filename };
        if (mediaType is not null)
        {
            part["mediaType"] = mediaType;
        }

        return part;
    }

    private sealed class Resolver : IA2AUrlPartResolver
    {
        internal (string Principal, Uri Url, string? MediaType) Asked { get; private set; }

        public ValueTask<Stream?> OpenAsync(Principal principal, Uri url, string? mediaType, CancellationToken cancellationToken)
        {
            if (url.AbsoluteUri != Url)
            {
                return new ValueTask<Stream?>((Stream?)null);
            }

            Asked = (principal.Id, url, mediaType);
            return new ValueTask<Stream?>(new MemoryStream(s_notes));
        }
    }
}
