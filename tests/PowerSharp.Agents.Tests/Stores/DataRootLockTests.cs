// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Stores;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-031")]
public sealed class DataRootLockTests
{
    [TestMethod]
    public async Task Open_SecondHostOnTheSameRoot_IsRefusedUntilTheFirstEnds()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("data", "root");
        var first = FileSystemStores.Open(root);

        AgentHostException exception = await TestHost.FailsAsync("PSA4114", () => Task.FromResult(FileSystemStores.Open(root)));
        Assert.DoesNotContain(directory.Path, exception.Message + exception.Hint);
        Assert.AreEqual(0, (await first.Workspaces.ListAsync(TestHost.Ann, default)).Count, "The first one still works.");

        first.Dispose();
        using var second = FileSystemStores.Open(root);
        _ = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await first.Workspaces.ListAsync(TestHost.Ann, default));
        Assert.IsEmpty(await second.Workspaces.ListAsync(TestHost.Ann, default));
    }

    [TestMethod]
    public void Open_RootThatIsAFileOrEmpty_IsRefused()
    {
        using var directory = new TestTempDirectory();
        string file = directory.WriteAllText("file", "x");

        Assert.AreEqual("PSA4114", Assert.ThrowsExactly<AgentHostException>(() => FileSystemStores.Open(file)).Code.ToString());
        _ = Assert.ThrowsExactly<ArgumentException>(() => FileSystemStores.Open(" "));
        Assert.AreEqual("x", File.ReadAllText(file));
    }
}
