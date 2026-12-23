// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Stores;

/// <summary>It measures what the whole process allocates, so nothing runs at the same time.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-AGT-005")]
public sealed class LargeStreamTests
{
    private const string Workspace = "w_00000000000000000000000000000001";
    private const string Upload = "u_00000000000000000000000000000002";
    private const int Size = 64 << 20;

    private readonly byte[] _buffer = new byte[80_000];

    [TestMethod]
    public async Task FileSystem_LargeFile_NeedsNoMemoryOfItsSize()
    {
        using var directory = new TestTempDirectory();
        using var stores = FileSystemStores.Open(directory.Path);

        long allocated = await RoundTripAsync(TestHost.Options().With(stores));

        Assert.IsLessThan(4L << 20, allocated);
    }

    [TestMethod]
    public async Task InMemory_LargeFile_IsKeptOnceInSmallPieces()
    {
        long allocated = await RoundTripAsync(TestHost.Options());

        // Two contents are kept: the deck and the upload.
        Assert.IsLessThan((2L * Size) + (4L << 20), allocated);
    }

    private async Task<long> RoundTripAsync(AgentHostOptions stores)
    {
        var record = new WorkspaceRecord(Workspace, "Large", default, default, 1);
        long before = GC.GetTotalAllocatedBytes(precise: true);

        await stores.WorkspaceStore.CreateAsync(TestHost.Ann, record, WriteAsync, default);
        StoredFile file = await stores.ArtifactStore.CreateAsync(
            TestHost.Ann, Workspace, new StoredFile(Upload, StoredFileKind.Upload, "n", "m", default), WriteAsync, default);
        long deck = await ReadAsync(await stores.WorkspaceStore.OpenDeckAsync(TestHost.Ann, Workspace, default));
        long upload = await ReadAsync(await stores.ArtifactStore.OpenAsync(TestHost.Ann, Workspace, Upload, default));

        long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        Assert.AreEqual(Size, deck);
        Assert.AreEqual(Size, upload);
        Assert.AreEqual(Size, file.Size);
        return allocated;
    }

    private async ValueTask WriteAsync(Stream stream, CancellationToken cancellationToken)
    {
        for (int left = Size; left > 0;)
        {
            int count = Math.Min(left, _buffer.Length);
            await stream.WriteAsync(_buffer.AsMemory(0, count), cancellationToken);
            left -= count;
        }
    }

    private async Task<long> ReadAsync(Stream? stream)
    {
        long total = 0;
        await using (stream!)
        {
            int count;
            while ((count = await stream!.ReadAsync(_buffer)) > 0)
            {
                total += count;
            }
        }

        return total;
    }
}
