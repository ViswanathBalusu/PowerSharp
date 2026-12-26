// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-100")]
public sealed class SessionToolTests
{
    [TestMethod]
    [Requirement("FR-AIS-090")]
    public async Task Tools_CreateSaveCloseOpenList_ManageTheDecks()
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        string deck = await client.BuildAsync();

        JsonElement saved = await client.UseAsync("save_presentation", """{"path":"plan.pptx"}""");
        Assert.AreEqual("pptx", saved.GetProperty("format").GetString());
        Assert.AreEqual("plan.pptx", saved.GetProperty("path").GetString());
        Assert.IsFalse(saved.GetProperty("replaced").GetBoolean());
        Assert.AreEqual(new FileInfo(folder.File("plan.pptx")).Length, saved.GetProperty("bytes").GetInt64());
        Assert.HasCount(1, Directory.GetFiles(folder.Path), "No temporary file is left.");

        JsonElement closed = await client.UseAsync("close_presentation", "{\"deck\":\"" + deck + "\"}");
        Assert.IsFalse(closed.GetProperty("discardedChanges").GetBoolean());
        Assert.AreEqual(0, (await client.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());

        JsonElement opened = await client.UseAsync("open_presentation", """{"path":"plan.pptx"}""");
        Assert.AreNotEqual(deck, opened.GetProperty("deck").GetString());
        Assert.AreEqual("plan.pptx", opened.GetProperty("name").GetString());
        Assert.AreEqual(2, opened.GetProperty("slideCount").GetInt32());
        _ = await client.UseAsync("open_presentation", "{\"path\":" + JsonSerializer.Serialize(folder.File("plan.pptx")) + ",\"name\":\"Again\"}");
        Assert.AreEqual(2, (await client.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());

        // The file is free while the deck is open.
        File.Delete(folder.File("plan.pptx"));
        _ = await client.UseAsync("describe_presentation", "{\"deck\":\"" + opened.GetProperty("deck").GetString() + "\"}");
    }

    [TestMethod]
    public async Task Save_ExistingFile_NeedsOverwrite()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pptx"), "old");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], AllowOverwriteWithoutApproval = true });
        _ = await client.BuildAsync();
        JsonElement error = await client.FailAsync("save_presentation", """{"path":"old.pptx"}""", "PSA3902");
        Assert.AreEqual("/path", error.GetProperty("jsonPointer").GetString());
        Assert.Contains("overwrite", error.GetProperty("hint").GetString()!);
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.pptx")));

        Assert.IsTrue((await client.UseAsync("save_presentation", """{"path":"old.pptx","overwrite":true}""")).GetProperty("replaced").GetBoolean());
        Assert.IsGreaterThan(1000, new FileInfo(folder.File("old.pptx")).Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-503")]
    public async Task Save_AsOdp_ThatMustNotLoseAnything_WritesNothingAndSaysWhat()
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        _ = await client.UseAsync("describe_presentation");
        _ = await client.UseAsync(
            "apply_operations",
            """{"ops":[{"op":"addChart","slide":"slide#1","bounds":{"x":"1in","y":"1in","width":"6in","height":"4in"},"type":"waterfall","data":{"categories":["a","b"],"series":[{"name":"s","values":[1,2]}]}}]}""");

        JsonElement error = await client.FailAsync("save_presentation", """{"path":"plan.odp","odpSaveOptions":{"lossPolicy":"fail"}}""", "PSA2302");

        Assert.AreEqual("/odpSaveOptions/lossPolicy", error.GetProperty("jsonPointer").GetString());
        Assert.AreEqual("odp", error.GetProperty("report").GetProperty("targetFormat").GetString());
        Assert.IsTrue(error.GetProperty("report").GetProperty("losses").EnumerateArray().Any(static loss => loss.GetProperty("code").ValueEquals("PS2348")), error.ToString());
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Path), "Nothing is written, no temporary file either.");

        _ = await client.UseAsync("save_presentation", """{"path":"plan.odp","odpSaveOptions":{"version":"odf12"}}""");
        Assert.HasCount(1, Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    [Requirement("FR-ODP-502")]
    [DataRow("plan.odp", """{"lossPolicy":"ignore"}""", "PSA2301", "/odpSaveOptions/lossPolicy")]
    [DataRow("plan.odp", """{"flat":true}""", "PSA2301", "/odpSaveOptions/flat")]
    [DataRow("plan.pptx", """{"lossPolicy":"fail"}""", "PSA2301", "/odpSaveOptions")]
    [DataRow("plan.odp", """{"writeThumbnail":1}""", "PSA3805", "/odpSaveOptions/writeThumbnail")]
    public async Task Save_WrongOdpOptions_AreRefused(string path, string options, string code, string place)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();

        JsonElement error = await client.FailAsync("save_presentation", "{\"path\":\"" + path + "\",\"odpSaveOptions\":" + options + "}", code);

        Assert.AreEqual(place, error.GetProperty("jsonPointer").GetString());
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Path));
    }

    [TestMethod]
    [Requirement("FR-PPT-502")]
    [Requirement("FR-PPT-503")]
    [Requirement("FR-PKG-501")]
    [DataRow("plan.ppt", "pptSaveOptions", """{"lossPolicy":"ignore"}""", "PSA2202", "/pptSaveOptions/lossPolicy")]
    [DataRow("plan.ppt", "pptSaveOptions", """{"writeThumbnail":1}""", "PSA2202", "/pptSaveOptions/writeThumbnail")]
    [DataRow("plan.pptx", "pptSaveOptions", "{}", "PSA2202", "/pptSaveOptions")]
    [DataRow("plan.pptx", "package", """{"compressionLevel":12}""", "PSA0601", "/package/compressionLevel")]
    [DataRow("plan.pptx", "package", """{"zip":"always"}""", "PSA0604", "/package/zip")]
    [DataRow("plan.odp", "package", "{}", "PSA0604", "/package")]
    public async Task Save_WrongOptions_AreRefused(string path, string argument, string options, string code, string place)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();

        JsonElement error = await client.FailAsync("save_presentation", "{\"path\":\"" + path + "\",\"" + argument + "\":" + options + "}", code);

        Assert.AreEqual(place, error.GetProperty("jsonPointer").GetString());
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Path));
    }

    [TestMethod]
    [Requirement("FR-PPT-503")]
    [Requirement("FR-PKG-501")]
    public async Task Save_WithPptAndPackageOptions_UsesThem()
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        _ = await client.UseAsync(
            "apply_operations",
            """{"ops":[{"op":"addChart","slide":"slide#1","bounds":{"x":"1in","y":"1in","width":"6in","height":"4in"},"type":"waterfall","data":{"categories":["a","b"],"series":[{"name":"s","values":[1,2]}]}}]}""");

        JsonElement error = await client.FailAsync("save_presentation", """{"path":"plan.ppt","pptSaveOptions":{"lossPolicy":"fail"}}""", "PSA2203");

        Assert.AreEqual("/pptSaveOptions/lossPolicy", error.GetProperty("jsonPointer").GetString());
        Assert.AreNotEqual(0, error.GetProperty("report").GetProperty("losses").GetArrayLength());
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Path));

        _ = await client.UseAsync("save_presentation", """{"path":"small.pptx","package":{"compressionLevel":9,"conformance":"strict","allowContentLoss":true}}""");
        _ = await client.UseAsync("save_presentation", """{"path":"large.pptx","package":{"compressionLevel":0}}""");
        Assert.IsGreaterThan(new FileInfo(folder.File("small.pptx")).Length, new FileInfo(folder.File("large.pptx")).Length);
        using var strict = Presentation.Load(folder.File("small.pptx"));
        Assert.AreEqual(PowerSharp.Formats.Pptx.OoxmlConformance.Strict, strict.SourceConformance);
    }

    [TestMethod]
    [Requirement("FR-AIS-011")]
    public async Task Save_OverAFile_WithNobodyToAsk_IsRefused()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pptx"), "old");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        _ = await client.FailAsync("save_presentation", """{"path":"old.pptx","overwrite":true}""", "PSA3901");
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.pptx")));
        _ = await client.UseAsync("save_presentation", """{"path":"new.pptx","overwrite":true}""");
        Assert.HasCount(2, Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    public async Task SaveAndClose_WhatLosesSomething_NeedsApproval()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pptx"), "old");
        var approval = new Approval();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], Tools = new ToolsetOptions { Approval = approval } });
        string deck = await client.BuildAsync();
        _ = await client.FailAsync("save_presentation", """{"path":"old.pptx","overwrite":true}""", "PSA3901");
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.pptx")));
        _ = await client.FailAsync("close_presentation", "{\"deck\":\"" + deck + "\"}", "PSA3901");
        CollectionAssert.AreEqual((string[])["save_presentation", "close_presentation"], approval.Tools);

        // A new file replaces nothing, and closing a saved deck loses nothing.
        _ = await client.UseAsync("save_presentation", """{"path":"new.pptx"}""");
        _ = await client.UseAsync("close_presentation", "{\"deck\":\"" + deck + "\"}");
        Assert.HasCount(2, approval.Tools);
    }

    [TestMethod]
    [DataRow("deck.txt")]
    [DataRow("deck")]
    [DataRow("deck.exe")]
    public async Task Save_OtherExtension_IsRefused(string path)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        JsonElement error = await client.FailAsync("save_presentation", "{\"path\":\"" + path + "\"}", "PSA3805");
        Assert.AreEqual("/path", error.GetProperty("jsonPointer").GetString());
        Assert.IsEmpty(Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    public async Task Open_FilesThatAreNoDecks_AreErrorsOfTheTool()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("text.pptx"), "This is no presentation.");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions
        {
            AllowedRoots = [folder.Path],
            Session = PresentationSessionOptions.Default with { Limits = PresentationSessionOptions.Default.Limits with { MaxInputBytes = 100 } },
        });
        JsonElement result = await client.CallAsync("open_presentation", """{"path":"text.pptx"}""");
        Assert.IsTrue(result.GetProperty("isError").GetBoolean());
        Assert.DoesNotContain(Path.GetFileName(folder.Path), result.ToString(), "The place of the file is not told.");

        _ = await client.FailAsync("open_presentation", """{"path":"none.pptx"}""", "PSA0504");
        await File.WriteAllBytesAsync(folder.File("large.pptx"), new byte[101]);
        _ = await client.FailAsync("open_presentation", """{"path":"large.pptx"}""", "PSA0505");
    }

    private sealed class Approval : IApprovalHandler
    {
        internal List<string> Tools { get; } = [];

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Tools.Add(request.Tool);
            return ValueTask.FromResult(ApprovalDecision.Refuse("Not today."));
        }
    }
}
