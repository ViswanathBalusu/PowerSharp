// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-011")]
public sealed class MutatingToolTests
{
    [TestMethod]
    public async Task ApplyOperations_Batch_ChangesTheDeckAndGivesTheVersions()
    {
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Origin = "agent-1" });
        SessionCommit? commit = null;
        using IDisposable subscription = test.Session.Subscribe(item => commit = item);
        long before = await test.VersionAsync();
        string shape = (await test.ShapesAsync(1))[0];
        JsonElement result = await test.CallAsync("apply_operations", SetText(shape, "New goals"));
        Assert.AreEqual("applied", result.GetProperty("status").GetString());
        Assert.AreEqual(before, result.GetProperty("versionBefore").GetInt64());
        Assert.AreEqual(await test.VersionAsync(), result.GetProperty("versionAfter").GetInt64());
        Assert.AreEqual("agent-1", commit!.Origin);
        Assert.IsTrue(commit.Changed.Any(item => item.ToString() == shape), string.Join(' ', commit.Changed));
        StringAssert.Contains((await test.CallAsync("describe_slide", "{\"slide\":\"slide#2\"}")).ToString(), "New goals");
    }

    [TestMethod]
    public async Task ApplyOperations_InvalidBatch_ListsTheErrorsAndChangesNothing()
    {
        using TestSession test = await TestSession.CreateAsync();
        long before = await test.VersionAsync();
        JsonElement unknown = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"setTxt\",\"target\":\"slide#1\"}]}");
        Assert.AreEqual("rejected", unknown.GetProperty("status").GetString());
        Assert.IsGreaterThan(0, unknown.GetProperty("errors").GetArrayLength());
        JsonElement stale = await test.CallAsync("apply_operations", "{\"ifMatchVersion\":0,\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#1\"]}]}");
        Assert.AreEqual("PSA3801", stale.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.AreEqual(before, await test.VersionAsync());
    }

    [TestMethod]
    public async Task ApplyOperations_DryRun_AsksNobodyAndChangesNothing()
    {
        var handler = new Handler(static _ => ApprovalDecision.Refuse());
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        long before = await test.VersionAsync();
        JsonElement result = await test.CallAsync("apply_operations", "{\"dryRun\":true,\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#2\"]}]}");
        Assert.AreEqual("applied", result.GetProperty("status").GetString());
        Assert.AreEqual(before, await test.VersionAsync());
        Assert.HasCount(0, handler.Requests);
    }

    [TestMethod]
    public async Task ApplyOperations_DestructiveAndRefused_KeepsTheDeck()
    {
        var handler = new Handler(static _ => ApprovalDecision.Refuse("Keep the slide."));
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        long before = await test.VersionAsync();
        JsonElement error = await test.ErrorAsync("apply_operations", "{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#2\"]}]}", "PSA3901");
        Assert.AreEqual("Keep the slide.", error.GetProperty("found").GetString());
        Assert.AreEqual(before, await test.VersionAsync());
        ApprovalRequest request = handler.Requests.Single();
        Assert.AreEqual("apply_operations", request.Tool);
        Assert.AreEqual(test.Deck, request.Deck);
        Assert.AreEqual(before, request.DeckVersion);
        CollectionAssert.AreEqual((string[])["deleteSlide"], request.DestructiveOperations.ToArray());
        Assert.IsTrue(request.DryRun!.IsDryRun);
        Assert.AreEqual("deleteSlide", request.Arguments.GetProperty("ops")[0].GetProperty("op").GetString());
    }

    [TestMethod]
    [Requirement("FR-SEC-303")]
    [Requirement("FR-VBA-202")]
    [DataRow("""{"op":"removePassword"}""", "PSA3203")]
    [DataRow("""{"op":"removeWriteProtection"}""", "PSA3203")]
    [DataRow("""{"op":"setSensitivityLabel","labelId":"2c6f3a10-1111-4222-8333-444455556666","siteId":"7d1e2b20-aaaa-4bbb-8ccc-ddddeeeeffff"}""", "PSA3203")]
    [DataRow("""{"op":"removeSignatures","all":true}""", "PSA3203")]
    [DataRow("""{"op":"setMacroSource","module":"Tools","source":"Sub A()\nEnd Sub","kind":"standard"}""", "PSA3303")]
    [DataRow("""{"op":"removeVbaProject"}""", "PSA3303")]
    public async Task ApplyOperations_ProtectionOrMacrosAndRefused_HasItsOwnCode(string operation, string code)
    {
        var handler = new Handler(static _ => ApprovalDecision.Refuse());
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        long before = await test.VersionAsync();

        _ = await test.ErrorAsync("apply_operations", "{\"ops\":[" + operation + "]}", code);

        Assert.HasCount(1, handler.Requests);
        Assert.AreEqual(before, await test.VersionAsync());
    }

    [TestMethod]
    [Requirement("FR-SEC-302")]
    public async Task ApplyOperations_ThePasswordOfAnOperation_ComesFromTheHostOfTheSession()
    {
        const string Batch = """{"ops":[{"op":"setPassword","secretRef":"deck"}]}""";
        using TestSession without = await TestSession.CreateAsync();
        using TestSession test = await TestSession.CreateAsync(session: new PresentationSessionOptions { Secrets = new Secrets() });

        JsonElement refused = await without.CallAsync("apply_operations", Batch);
        JsonElement applied = await test.CallAsync("apply_operations", Batch);

        Assert.AreEqual("PSA3201", refused.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.AreEqual("applied", applied.GetProperty("status").GetString());
        Assert.DoesNotContain("Canary", applied.GetRawText());
        Assert.IsTrue(await test.Session.ReadAsync(test.Deck, static presentation => presentation.Security.HasPassword));
    }

    [TestMethod]
    public async Task ApplyOperations_DestructiveAndApproved_IsApplied()
    {
        var handler = new Handler(static _ => ApprovalDecision.Approved);
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        JsonElement result = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#2\"]}]}");
        Assert.AreEqual("applied", result.GetProperty("status").GetString());
        Assert.AreEqual(2, test.Session.GetDecks()[0].SlideCount);
        Assert.HasCount(1, handler.Requests);
    }

    [TestMethod]
    public async Task ApplyOperations_InvalidDestructiveBatch_AsksNobody()
    {
        var handler = new Handler(static _ => ApprovalDecision.Approved);
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        JsonElement result = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide:9999\"]}]}");
        Assert.AreEqual("rejected", result.GetProperty("status").GetString());
        Assert.HasCount(0, handler.Requests);
    }

    [TestMethod]
    public async Task ApplyOperations_DeckChangesWhileAPersonDecides_IsStale()
    {
        TestSession? test = null;
        var handler = new Handler(request =>
        {
            string shape = test!.ShapesAsync(0).GetAwaiter().GetResult()[0];
            _ = test.Session.ApplyAsync(request.Deck!.Value, Requests.Read(SetText(shape, "Changed by a person"))).AsTask().GetAwaiter().GetResult();
            return ApprovalDecision.Approved;
        });
        test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        using (test)
        {
            JsonElement result = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#2\"]}]}");
            Assert.AreEqual("PSA3801", result.GetProperty("errors")[0].GetProperty("code").GetString());
            Assert.AreEqual(3, test.Session.GetDecks()[0].SlideCount);
        }
    }

    [TestMethod]
    public async Task ApplyOperations_EveryChange_AsksForHarmlessOnesToo()
    {
        var handler = new Handler(static _ => ApprovalDecision.Refuse());
        using TestSession plain = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        string shape = (await plain.ShapesAsync(1))[0];
        Assert.AreEqual("applied", (await plain.CallAsync("apply_operations", SetText(shape, "x"))).GetProperty("status").GetString());
        Assert.HasCount(0, handler.Requests);
        using TestSession strict = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler, ApprovalScope = ApprovalScope.EveryChange });
        shape = (await strict.ShapesAsync(1))[0];
        _ = await strict.ErrorAsync("apply_operations", SetText(shape, "x"), "PSA3901");
        _ = await strict.ErrorAsync("build_from_outline", "{\"outline\":{\"title\":\"A\",\"slides\":[{\"kind\":\"title\",\"title\":\"A\"}]}}", "PSA3901");
        Assert.HasCount(1, strict.Session.GetDecks());
    }

    [TestMethod]
    public async Task BuildFromOutline_NewDeck_LeavesTheOpenOneAlone()
    {
        using TestSession test = await TestSession.CreateAsync();
        long before = await test.VersionAsync();
        JsonElement result = await test.CallAsync("build_from_outline", "{\"template\":\"" + test.Deck + "\",\"name\":\"Second\",\"outline\":" + TestSession.Outline + "}");
        Assert.IsTrue(DeckHandle.TryParse(result.GetProperty("deck").GetString(), out DeckHandle deck));
        Assert.AreNotEqual(test.Deck, deck);
        Assert.AreEqual("Second", test.Session.GetDecks()[1].Name);
        Assert.AreEqual(3, test.Session.GetDecks()[1].SlideCount);
        Assert.AreEqual(before, await test.VersionAsync());
        Assert.AreEqual(3, test.Session.GetDecks()[0].SlideCount);
    }

    [TestMethod]
    public async Task BuildFromOutline_ExampleOfItsDescription_Builds()
    {
        using TestSession test = await TestSession.CreateAsync();
        string description = test.Tool("build_from_outline").Description;
        JsonElement result = await test.CallAsync("build_from_outline", description[(description.IndexOf("Example: ", StringComparison.Ordinal) + 9)..]);
        Assert.IsTrue(result.TryGetProperty("deck", out _), result.ToString());
        Assert.AreEqual(2, test.Session.GetDecks()[1].SlideCount);
    }

    [TestMethod]
    public async Task BuildFromOutline_DryRunAndErrors_KeepNoDeck()
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement dry = await test.CallAsync("build_from_outline", "{\"dryRun\":true,\"outline\":" + TestSession.Outline + "}");
        Assert.IsTrue(dry.GetProperty("isDryRun").GetBoolean());
        Assert.IsFalse(dry.TryGetProperty("deck", out _));
        Assert.HasCount(1, test.Session.GetDecks());
        JsonElement error = await test.ErrorAsync("build_from_outline", "{\"outline\":{\"slides\":[{\"kind\":\"titel\"}]}}", "PSA3805");
        StringAssert.StartsWith(error.GetProperty("jsonPointer").GetString(), "/outline");
        _ = await test.ErrorAsync("build_from_outline", "{\"outline\":{\"slides\":[]},\"template\":\"C:/secret.pptx\"}", "PSA4010");
        Assert.HasCount(1, test.Session.GetDecks());
    }

    [TestMethod]
    public async Task BuildFromOutline_Images_ComeOnlyFromTheResolverOfTheHost()
    {
        using var directory = new TestTempDirectory();
        const string Pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
        _ = directory.WriteAllBytes("in/logo.png", Convert.FromBase64String(Pixel));
        _ = directory.WriteAllBytes("secret.png", Convert.FromBase64String(Pixel));
        var session = new PresentationSessionOptions { Resources = ResourceResolvers.FileSystem(new FileSystemResolverOptions([directory.GetPath("in")])) };
        using TestSession with = await TestSession.CreateAsync(session: session);
        using TestSession without = await TestSession.CreateAsync();

        Assert.AreEqual(1, await PicturesAsync(with, "logo.png"));
        Assert.AreEqual(0, await PicturesAsync(with, "../secret.png"));
        Assert.AreEqual(0, await PicturesAsync(with, directory.GetPath("secret.png").Replace('\\', '/')));
        Assert.AreEqual(0, await PicturesAsync(without, directory.GetPath("in", "logo.png").Replace('\\', '/')));

        static async Task<int> PicturesAsync(TestSession test, string source)
        {
            JsonElement result = await test.CallAsync(
                "build_from_outline", "{\"outline\":{\"slides\":[{\"kind\":\"picture\",\"title\":\"P\",\"image\":{\"source\":\"" + source + "\",\"altText\":\"A pixel\"}}]}}");
            if (!result.TryGetProperty("deck", out JsonElement handle))
            {
                return 0;
            }

            Assert.IsTrue(DeckHandle.TryParse(handle.GetString(), out DeckHandle deck));
            return await test.Session.ReadAsync(deck, static presentation => presentation.Images.Count);
        }
    }

    [TestMethod]
    public async Task Undo_Steps_TakesTheNewestBack()
    {
        var handler = new Handler(static _ => ApprovalDecision.Approved);
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = handler });
        string shape = (await test.ShapesAsync(1))[0];
        foreach (string text in (string[])["One", "Two", "Three"])
        {
            _ = await test.CallAsync("apply_operations", SetText(shape, text));
        }

        JsonElement dry = await test.CallAsync("undo", "{\"steps\":2,\"dryRun\":true}");
        Assert.AreEqual(2, dry.GetProperty("undone").GetArrayLength());
        Assert.HasCount(0, handler.Requests);
        StringAssert.Contains((await test.CallAsync("describe_slide", "{\"slide\":\"slide#2\"}")).ToString(), "Three");

        JsonElement undone = await test.CallAsync("undo", "{\"steps\":2}");
        Assert.AreEqual(2, undone.GetProperty("undone").GetArrayLength());
        Assert.HasCount(1, handler.Requests);
        StringAssert.Contains((await test.CallAsync("describe_slide", "{\"slide\":\"slide#2\"}")).ToString(), "One");

        JsonElement rest = await test.CallAsync("undo", "{\"steps\":100}");
        Assert.AreEqual(1, rest.GetProperty("undone").GetArrayLength());
        Assert.AreEqual(0, rest.GetProperty("remaining").GetInt32());
        JsonElement nothing = await test.CallAsync("undo");
        Assert.AreEqual(0, nothing.GetProperty("undone").GetArrayLength());
        StringAssert.Contains((await test.CallAsync("describe_slide", "{\"slide\":\"slide#2\"}")).ToString(), "Goals");
    }

    [TestMethod]
    public async Task Undo_Refused_KeepsTheDeck()
    {
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { Approval = new Handler(static _ => ApprovalDecision.Refuse()) });
        _ = await test.CallAsync("apply_operations", SetText((await test.ShapesAsync(1))[0], "One"));
        long before = await test.VersionAsync();
        _ = await test.ErrorAsync("undo", "{}", "PSA3901");
        Assert.AreEqual(before, await test.VersionAsync());
    }

    private static string SetText(string shape, string text)
    {
        return "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + shape + "\",\"text\":\"" + text + "\"}]}";
    }

    private sealed class Secrets : ISecretProvider
    {
        public SecretValue? GetSecret(string reference)
        {
            return reference == "deck" ? SecretValue.FromChars("Canary-Phrase-41") : null;
        }
    }

    private sealed class Handler(Func<ApprovalRequest, ApprovalDecision> decide) : IApprovalHandler
    {
        internal List<ApprovalRequest> Requests { get; } = [];

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult(decide(request));
        }
    }
}
