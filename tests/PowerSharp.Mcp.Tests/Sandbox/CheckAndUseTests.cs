// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Ai;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Sandbox;

/// <summary>Links that change between the check of a path and its use, files that are none, and directories of one principal.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-130")]
public sealed class CheckAndUseTests
{
    [TestMethod]
    public async Task Open_DirectoryThatBecomesALink_IsRefused()
    {
        using var folder = new TestFolder();
        Prepare(folder);
        await File.WriteAllTextAsync(folder.File("allowed/sub/deck.pptx"), "mine");
        await File.WriteAllTextAsync(folder.File("outside/deck.pptx"), "secret");
        var sandbox = new PathSandbox([folder.File("allowed")]) { Checked = () => Swap(folder) };
        if (OperatingSystem.IsMacOS())
        {
            Assert.Inconclusive("macOS does not tell the path of an open file.");
        }

        ToolFailureException refusal = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.OpenInputAsync("sub/deck.pptx", CancellationToken.None));
        Assert.AreEqual("PSA0503", refusal.Error.Code);
    }

    [TestMethod]
    public async Task Open_ThroughALinkThatStaysInside_Works()
    {
        using var folder = new TestFolder();
        Prepare(folder);
        await File.WriteAllTextAsync(folder.File("allowed/sub/deck.pptx"), "mine");
        PathSandboxTests.Link(folder.File("allowed/link"), folder.File("allowed/sub"));
        PathSandboxTests.Link(folder.File("root"), folder.File("allowed"));
        foreach (string root in new[] { "allowed", "root", "allowed/" })
        {
            await using FileStream file = await new PathSandbox([folder.File(root)]).OpenInputAsync("link/deck.pptx", CancellationToken.None);
            using var reader = new StreamReader(file, Encoding.UTF8);
            Assert.AreEqual("mine", await reader.ReadToEndAsync(), root);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Save_DirectoryThatBecomesALink_WritesNothingOutside(bool afterTheCheck)
    {
        using var folder = new TestFolder();
        Prepare(folder);
        var sandbox = new PathSandbox([folder.File("allowed")]) { Checked = () => { if (afterTheCheck) { Swap(folder); } } };
        ToolFailureException refusal = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () =>
        {
            await using OutputFile file = await sandbox.CreateOutputAsync("sub/deck.pptx", CancellationToken.None);
            file.Stream.WriteByte(1);

            // Without a handle in the directory, as on Unix, it can be swapped while the file is written.
            await file.Stream.DisposeAsync();
            Swap(folder);
            await file.CommitAsync(replace: false, CancellationToken.None);
        });
        Assert.AreEqual("PSA0503", refusal.Error.Code);
        Assert.IsEmpty(Directory.GetFiles(folder.File("outside")));
    }

    [TestMethod]
    public async Task Save_LinkMadeWhileSomebodyIsAsked_WritesNothingOutside()
    {
        using var folder = new TestFolder();
        Prepare(folder);
        await File.WriteAllTextAsync(folder.File("allowed/sub/deck.pptx"), "old");
        await File.WriteAllTextAsync(folder.File("outside/deck.pptx"), "secret");
        var tools = new ToolsetOptions { Approval = new Approver(() => Swap(folder)) };
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.File("allowed")], Tools = tools });
        _ = await client.UseAsync("create_presentation");
        _ = await client.FailAsync("save_presentation", """{"path":"sub/deck.pptx","overwrite":true}""", "PSA0503");
        Assert.AreEqual("secret", await File.ReadAllTextAsync(folder.File("outside/deck.pptx")));
        Assert.HasCount(1, Directory.GetFiles(folder.File("outside")));
    }

    [TestMethod]
    public async Task Save_FileThatAppearsLater_IsNotReplaced()
    {
        using var folder = new TestFolder();
        Prepare(folder);
        var tools = new ToolsetOptions { ApprovalScope = ApprovalScope.EveryChange, Approval = new Approver(() => File.WriteAllText(folder.File("allowed/deck.pptx"), "other")) };
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.File("allowed")], Tools = tools });
        _ = await client.UseAsync("create_presentation");

        // What was approved is a new file, and not the loss of the one that came in between.
        _ = await client.FailAsync("save_presentation", """{"path":"deck.pptx","overwrite":true}""", "PSA3902");
        Assert.AreEqual("other", await File.ReadAllTextAsync(folder.File("allowed/deck.pptx")));
        Assert.HasCount(1, Directory.GetFiles(folder.File("allowed")));
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = false)]
    public async Task Open_NamedPipe_IsRefusedWithoutWaiting()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Named pipes are files only on Unix.");
        }

        using var folder = new TestFolder();
        using (var make = Process.Start("mkfifo", folder.File("deck.pptx")))
        {
            await make.WaitForExitAsync();
            Assert.AreEqual(0, make.ExitCode);
        }

        await File.WriteAllTextAsync(folder.File("real.pptx"), "x");
        var sandbox = new PathSandbox([folder.Path]);
        ToolFailureException refusal = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.OpenInputAsync("deck.pptx", CancellationToken.None));
        Assert.AreEqual("PSA0503", refusal.Error.Code);
        await using FileStream real = await sandbox.OpenInputAsync("real.pptx", CancellationToken.None);
        Assert.AreEqual(1, real.Length);
    }

    [TestMethod]
    [Requirement("FR-AIS-132")]
    public async Task Roots_OfEachPrincipal_KeepTheFilesApart()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("ann"));
        _ = Directory.CreateDirectory(folder.File("bob"));
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions
        {
            RootsOfPrincipal = principal => principal switch
            {
                "ann" => [folder.File("ann")],
                "bob" => [folder.File("bob")],
                "wrong" => ["relative"],
                _ => [],
            },
        });
        await using var ann = new TestClient(server, owns: false, "ann");
        await using var bob = new TestClient(server, owns: false, "bob");
        await using var eve = new TestClient(server, owns: false, "eve");
        await using var wrong = new TestClient(server, owns: false, "wrong");
        _ = await ann.UseAsync("create_presentation");
        _ = await ann.UseAsync("save_presentation", """{"path":"deck.pptx"}""");
        Assert.IsTrue(File.Exists(folder.File("ann/deck.pptx")));
        _ = await ann.UseAsync("open_presentation", """{"path":"deck.pptx"}""");
        _ = await bob.FailAsync("open_presentation", """{"path":"deck.pptx"}""", "PSA0504");
        _ = await bob.FailAsync("open_presentation", """{"path":"../ann/deck.pptx"}""", "PSA0503");
        _ = await eve.FailAsync("open_presentation", """{"path":"deck.pptx"}""", "PSA0503");
        _ = await wrong.FailAsync("open_presentation", """{"path":"deck.pptx"}""", "PSA3809");
    }

    private static void Prepare(TestFolder folder)
    {
        _ = Directory.CreateDirectory(folder.File("allowed/sub"));
        _ = Directory.CreateDirectory(folder.File("outside"));
    }

    // What a program of another user below the root can do at any moment.
    private static void Swap(TestFolder folder)
    {
        if (!Directory.Exists(folder.File("allowed/before")))
        {
            Directory.Move(folder.File("allowed/sub"), folder.File("allowed/before"));
            PathSandboxTests.Link(folder.File("allowed/sub"), folder.File("outside"));
        }
    }

    private sealed class Approver(Action meanwhile) : IApprovalHandler
    {
        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            if (request.Tool == "save_presentation")
            {
                meanwhile();
            }

            return ValueTask.FromResult(ApprovalDecision.Approved);
        }
    }
}
