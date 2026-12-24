// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Stores;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-026")]
[Requirement("SR-AGT-040")]
public sealed partial class PathSafetyTests
{
    private static readonly string[] s_hostile = ["../../escape", "/etc/passwd", "C:\\Windows", "con", "a\0b", "..", "x:stream", "\u202egnp.exe", "%2e%2e%2f", new('n', 180)];

    [TestMethod]
    public async Task Host_HostileNames_ReachNoPath()
    {
        using var directory = new TestTempDirectory();
        using (var stores = FileSystemStores.Open(directory.GetPath("root")))
        {
            await using var host = new AgentHost(TestHost.Options().With(stores));
            byte[] deck = TestHost.Deck(DocumentFormat.Potx, "One");
            foreach (string text in s_hostile)
            {
                var principal = new Principal(text, text);
                string id = (await host.Workspaces.CreateFromStreamAsync(principal, new MemoryStream(deck), fileName: text)).Id;
                _ = await host.Threads.CreateAsync(principal, id, HostText.IsName(text) ? text : "..");
                if (!text.Any(char.IsControl) && !text.Contains('\u202e', StringComparison.Ordinal))
                {
                    Assert.AreEqual(text, (await host.Workspaces.RenameAsync(principal, id, text)).Title);
                }

                await host.AddSlideAsync(principal, id, "Two");
                await host.Workspaces.SaveAsync(principal, id);
            }
        }

        string[] paths = [.. Directory.EnumerateFileSystemEntries(directory.Path, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(directory.Path, path).Replace('\\', '/'))];
        foreach (string path in paths)
        {
            StringAssert.Matches(path, LayoutPattern());
        }

        Assert.HasCount(s_hostile.Length, paths.Where(path => path.EndsWith("/deck.pptx", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(s_hostile.Length, paths.Where(path => path.EndsWith("/content", StringComparison.Ordinal)).ToArray());
    }

    [TestMethod]
    [UnsupportedOSPlatform("windows")]
    public async Task Files_OnUnix_AreForTheOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows has no mode bits: the files inherit the rules of the data root.");
        }

        using var directory = new TestTempDirectory();
        string root = directory.GetPath("root");
        using var stores = FileSystemStores.Open(root);
        await using var host = new AgentHost(TestHost.Options().With(stores));
        string id = (await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream(TestHost.Deck(DocumentFormat.Potx, "One")))).Id;
        _ = await host.Threads.CreateAsync(TestHost.Ann, id);
        await host.AddSlideAsync(TestHost.Ann, id, "Two");
        await host.Workspaces.SaveAsync(TestHost.Ann, id);

        const UnixFileMode Others = (UnixFileMode)0b000_111_111;
        foreach (string path in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Append(root))
        {
            Assert.AreEqual(UnixFileMode.None, File.GetUnixFileMode(path) & Others, path);
        }
    }

    [GeneratedRegex("^root(/lock|/principals(/[0-9a-f]{64}(/principal\\.json|/workspaces(/w_[0-9a-f]{32}(/workspace\\.json|/deck\\.pptx|/oplog\\.jsonl|/threads(/[0-9a-f]{64}\\.json)?|/uploads(/u_[0-9a-f]{32}(/content|/meta\\.json)?)?)?)?)?)?)?$")]
    private static partial Regex LayoutPattern();
}
