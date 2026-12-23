// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Sandbox;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-115")]
[Requirement("FR-AIS-130")]
public sealed class PathSandboxTests
{
    [TestMethod]
    public async Task Resolve_BelowARoot_GivesThePath()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("inner folder"));
        await File.WriteAllTextAsync(folder.File("inner folder/ä#1 %41.pptx"), "x");
        var sandbox = new PathSandbox([folder.Path]);
        foreach (string path in new[] { "inner folder/ä#1 %41.pptx", "./inner folder/../inner folder/ä#1 %41.pptx", folder.File("inner folder/ä#1 %41.pptx") })
        {
            Assert.AreEqual(Path.GetFullPath(folder.File("inner folder/ä#1 %41.pptx")), await sandbox.ResolveInputAsync(path, CancellationToken.None), path);
        }

        Assert.AreEqual((Path.GetFullPath(folder.File("new.pptx")), false), await sandbox.ResolveOutputAsync("new.pptx", CancellationToken.None));
    }

    [TestMethod]
    [DataRow("../outside.pptx")]
    [DataRow("inner/../../outside.pptx")]
    [DataRow("..\\outside.pptx")]
    [DataRow("../allowed-not/outside.pptx")]
    [DataRow("//server/share/outside.pptx")]
    [DataRow("\\\\server\\share\\outside.pptx")]
    [DataRow("\\\\?\\C:\\Windows\\win.ini")]
    [DataRow("\\\\.\\C:")]
    [DataRow("C:\\Windows\\win.ini")]
    [DataRow("/etc/passwd")]
    [DataRow("a\0b.pptx")]
    [DataRow("outside.pptx\0.txt")]
    public async Task Resolve_WaysOut_AreRefusedForReadingAndWriting(string path)
    {
        // A backslash is an ordinary character of a name on Unix.
        if (!OperatingSystem.IsWindows() && path.Contains('\\', StringComparison.Ordinal))
        {
            Assert.Inconclusive("The path is a way out only on Windows.");
        }

        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed/inner"));
        _ = Directory.CreateDirectory(folder.File("allowed-not"));
        await File.WriteAllTextAsync(folder.File("outside.pptx"), "x");
        await File.WriteAllTextAsync(folder.File("allowed-not/outside.pptx"), "x");
        var sandbox = new PathSandbox([folder.File("allowed")]);

        ToolFailureException read = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveInputAsync(path, CancellationToken.None));
        Assert.AreEqual("PSA0503", read.Error.Code);
        Assert.DoesNotContain(Path.GetFileName(folder.Path), read.Error.ToString());
        ToolFailureException write = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveOutputAsync(path, CancellationToken.None));
        Assert.AreEqual("PSA0503", write.Error.Code);
    }

    [TestMethod]
    [DataRow("NUL")]
    [DataRow("NUL.pptx")]
    [DataRow("COM1.pptx")]
    [DataRow("deck.pptx:stream")]
    [DataRow("deck.pptx::$DATA")]
    [OSCondition(OperatingSystems.Windows)]
    public async Task Resolve_DevicesAndStreams_AreRefused(string path)
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("deck.pptx"), "x");
        var sandbox = new PathSandbox([folder.Path]);
        _ = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveInputAsync(path, CancellationToken.None));
        _ = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveOutputAsync(path, CancellationToken.None));
    }

    [TestMethod]
    public async Task Resolve_LinkOutOfTheRoot_IsRefused()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed"));
        _ = Directory.CreateDirectory(folder.File("secret"));
        await File.WriteAllTextAsync(folder.File("secret/deck.pptx"), "x");
        Link(folder.File("allowed/link"), folder.File("secret"));
        try
        {
            var sandbox = new PathSandbox([folder.File("allowed")]);
            ToolFailureException read = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveInputAsync("link/deck.pptx", CancellationToken.None));
            Assert.AreEqual("PSA0503", read.Error.Code);
            ToolFailureException write = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveOutputAsync("link/new.pptx", CancellationToken.None));
            Assert.AreEqual("PSA0503", write.Error.Code);
            Assert.DoesNotContain("secret", read.Error + write.Error.ToString());
        }
        finally
        {
            // Only the link goes, not what it leads to.
            Directory.Delete(folder.File("allowed/link"));
        }
    }

    [TestMethod]
    public async Task Resolve_OtherCase_IsTheSameDirectoryOnlyWhereTheSystemSaysSo()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed"));
        await File.WriteAllTextAsync(folder.File("allowed/deck.pptx"), "x");
        var sandbox = new PathSandbox([folder.File("allowed")]);
        string shouted = folder.File("ALLOWED/deck.pptx");
        if (OperatingSystem.IsWindows())
        {
            Assert.IsTrue(File.Exists(await sandbox.ResolveInputAsync(shouted, CancellationToken.None)));
        }
        else
        {
            _ = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveInputAsync(shouted, CancellationToken.None));
        }

        // The other case is no way around the check of what is beside the root.
        _ = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveInputAsync("../ALLOWED-NOT/deck.pptx", CancellationToken.None));
    }

    [TestMethod]
    public async Task Resolve_FileThatIsALinkOutOfTheRoot_IsRefused()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed"));
        await File.WriteAllTextAsync(folder.File("secret.pptx"), "x");
        try
        {
            _ = File.CreateSymbolicLink(folder.File("allowed/deck.pptx"), folder.File("secret.pptx"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Links to files need a privilege on Windows.");
        }

        var sandbox = new PathSandbox([folder.File("allowed")]);
        ToolFailureException read = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveInputAsync("deck.pptx", CancellationToken.None));
        Assert.AreEqual("PSA0503", read.Error.Code);
        ToolFailureException write = await Assert.ThrowsExactlyAsync<ToolFailureException>(async () => await sandbox.ResolveOutputAsync("deck.pptx", CancellationToken.None));
        Assert.AreEqual("PSA0503", write.Error.Code);
    }

    [TestMethod]
    public async Task Server_WithoutRoots_HasNoFileAccess()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        _ = await client.FailAsync("open_presentation", """{"path":"deck.pptx"}""", "PSA0503");
        _ = await client.FailAsync("save_presentation", """{"path":"deck.pptx"}""", "PSA0503");
    }

    [TestMethod]
    public async Task Server_PathsOutside_WriteNothing()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed"));
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.File("allowed")] });
        _ = await client.BuildAsync();
        foreach (string path in new[] { "../a.pptx", folder.File("a.pptx"), "none/a.pptx" })
        {
            JsonElement result = await client.CallAsync("save_presentation", "{\"path\":" + JsonSerializer.Serialize(path) + ",\"overwrite\":true}");
            Assert.IsTrue(result.GetProperty("isError").GetBoolean(), path);
        }

        Assert.IsEmpty(Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories));
    }

    internal static void Link(string link, string target)
    {
        try
        {
            _ = Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            // Symbolic links need a privilege; a junction needs none.
            using Process process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", Path.GetFullPath(link), Path.GetFullPath(target)]) { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            process.WaitForExit();
            Assert.AreEqual(0, process.ExitCode);
        }
    }
}
