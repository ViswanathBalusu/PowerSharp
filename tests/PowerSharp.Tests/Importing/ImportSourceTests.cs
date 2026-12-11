// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Importing;

/// <summary>
/// Tests of <see cref="ImportSource"/> (T31.01.06, FR-IMP-008, FR-IMP-009, FR-IMP-504): the three inputs, a stream that cannot seek, the
/// SHA-256, hash stability, reading again from the start, cancellation, and that no path is remembered.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-009")]
public sealed class ImportSourceTests
{
    private static readonly (string Name, Type PropertyType)[] s_properties = [("Id", typeof(BlobId)), ("Sha256", typeof(string)), ("Length", typeof(long))];

    private static byte[] Content(int length = 5000)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 31) + 7);
        }

        return bytes;
    }

    private static string HashOf(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static byte[] ReadAll(ImportSource source)
    {
        using Stream stream = source.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    public void FromMemory_Bytes_HoldsTheContentAndItsSha256()
    {
        using var store = new BlobStore();
        byte[] bytes = Content();

        var source = ImportSource.FromMemory(bytes, store);

        Assert.AreEqual(bytes.Length, source.Length);
        Assert.AreEqual(HashOf(bytes), source.Sha256);
        Assert.AreEqual(source.Sha256, source.Id.ToString());
        CollectionAssert.AreEqual(bytes, ReadAll(source));
    }

    [TestMethod]
    public void FromMemory_CopiesTheBytes()
    {
        using var store = new BlobStore();
        byte[] bytes = Content(100);

        var source = ImportSource.FromMemory(bytes, store);
        Array.Clear(bytes);

        CollectionAssert.AreNotEqual(bytes, ReadAll(source));
        Assert.AreEqual(100, ReadAll(source).Length);
    }

    [TestMethod]
    public void FromMemory_Empty_IsAnEmptySourceWithTheHashOfNothing()
    {
        using var store = new BlobStore();

        var source = ImportSource.FromMemory(ReadOnlyMemory<byte>.Empty, store);

        Assert.AreEqual(0, source.Length);
        Assert.AreEqual(HashOf([]), source.Sha256);
        Assert.IsEmpty(ReadAll(source));
    }

    [TestMethod]
    public void FromStream_SeekableStream_IsReadFromItsCurrentPosition()
    {
        using var store = new BlobStore();
        byte[] bytes = Content();
        using var stream = new MemoryStream(bytes) { Position = 10 };

        var source = ImportSource.FromStream(stream, store);

        CollectionAssert.AreEqual(bytes.AsSpan(10).ToArray(), ReadAll(source));
        Assert.AreEqual(bytes.Length - 10, source.Length);
        Assert.IsTrue(stream.CanRead, "The caller's stream stays open.");
    }

    [TestMethod]
    public void FromStream_NonSeekableStream_IsBufferedAndReadableTwice()
    {
        using var store = new BlobStore();
        byte[] bytes = Content();
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(bytes));

        var source = ImportSource.FromStream(stream, store);

        Assert.IsFalse(stream.CanSeek);
        Assert.AreEqual(HashOf(bytes), source.Sha256);
        CollectionAssert.AreEqual(bytes, ReadAll(source));
        CollectionAssert.AreEqual(bytes, ReadAll(source));
        using Stream seekable = source.OpenRead();
        Assert.IsTrue(seekable.CanSeek);
        Assert.AreEqual(bytes.Length, seekable.Length);
    }

    [TestMethod]
    public void FromStream_SlowNonSeekableStream_IsReadToTheEnd()
    {
        using var store = new BlobStore();
        byte[] bytes = Content(70_000);
        using Stream stream = TestStreams.NonSeekable(TestStreams.Slow(new MemoryStream(bytes), 13));

        var source = ImportSource.FromStream(stream, store);

        Assert.AreEqual(HashOf(bytes), source.Sha256);
        Assert.AreEqual(bytes.Length, source.Length);
    }

    [TestMethod]
    public async Task FromStreamAsync_NonSeekableStream_GivesTheSameSourceAsTheSyncOverload()
    {
        using var store = new BlobStore();
        byte[] bytes = Content();
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(bytes));

        ImportSource source = await ImportSource.FromStreamAsync(stream, store);

        Assert.AreEqual(ImportSource.FromMemory(bytes, store).Id, source.Id);
        CollectionAssert.AreEqual(bytes, ReadAll(source));
    }

    [TestMethod]
    public void FromPath_File_HoldsTheContentAndReleasesTheFile()
    {
        using var directory = new TestTempDirectory();
        byte[] bytes = Content();
        string path = directory.WriteAllBytes("deck.pdf", bytes);
        using var store = new BlobStore();

        var source = ImportSource.FromPath(path, store);

        Assert.AreEqual(HashOf(bytes), source.Sha256);
        CollectionAssert.AreEqual(bytes, ReadAll(source));
        File.Delete(path);
        Assert.IsFalse(File.Exists(path), "The file is not held open.");
        CollectionAssert.AreEqual(bytes, ReadAll(source));
    }

    [TestMethod]
    public void FromPath_MissingFile_Throws()
    {
        using var directory = new TestTempDirectory();
        using var store = new BlobStore();

        Assert.ThrowsExactly<FileNotFoundException>(() => ImportSource.FromPath(directory.GetPath("none.pdf"), store));
    }

    [TestMethod]
    public void Sha256_SameBytesFromEveryInput_IsTheSame()
    {
        using var directory = new TestTempDirectory();
        byte[] bytes = Content();
        string path = directory.WriteAllBytes("a.html", bytes);
        using var store = new BlobStore();
        using var otherStore = new BlobStore();
        using var seekable = new MemoryStream(bytes);
        using Stream nonSeekable = TestStreams.NonSeekable(new MemoryStream(bytes));

        string[] hashes =
        [
            ImportSource.FromMemory(bytes, store).Sha256,
            ImportSource.FromStream(seekable, store).Sha256,
            ImportSource.FromStream(nonSeekable, store).Sha256,
            ImportSource.FromPath(path, store).Sha256,
            ImportSource.FromMemory(bytes, otherStore).Sha256,
        ];

        Assert.IsTrue(hashes.All(hash => hash == hashes[0]), string.Join(",", hashes));
        Assert.AreEqual(HashOf(bytes), hashes[0]);
        Assert.AreEqual(1, store.Count, "Equal content is kept once.");
    }

    [TestMethod]
    public void Sha256_DifferentBytes_Differ()
    {
        using var store = new BlobStore();
        byte[] one = Content();
        byte[] two = Content();
        two[^1] ^= 1;

        Assert.AreNotEqual(ImportSource.FromMemory(one, store).Sha256, ImportSource.FromMemory(two, store).Sha256);
    }

    [TestMethod]
    public void Sha256_IsSixtyFourLowerCaseHexDigits()
    {
        using var store = new BlobStore();

        string hash = ImportSource.FromMemory(Content(), store).Sha256;

        Assert.HasCount(64, hash.ToCharArray());
        Assert.IsTrue(hash.All(static c => char.IsAsciiDigit(c) || (c >= 'a' && c <= 'f')), hash);
    }

    [TestMethod]
    public void TryGetMemory_SmallContent_ExposesTheBytes()
    {
        using var store = new BlobStore();
        byte[] bytes = Content(300);

        var source = ImportSource.FromMemory(bytes, store);

        Assert.IsTrue(source.TryGetMemory(out ReadOnlyMemory<byte> memory));
        CollectionAssert.AreEqual(bytes, memory.ToArray());
    }

    [TestMethod]
    public void FromStream_ContentLargerThanTheMemoryBudget_SpillsToATemporaryFile()
    {
        using var directory = new TestTempDirectory();
        using var store = new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = 1024, TemporaryDirectory = directory.Path });
        byte[] bytes = Content(20_000);
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(bytes));

        var source = ImportSource.FromStream(stream, store);

        Assert.IsFalse(source.TryGetMemory(out _));
        CollectionAssert.AreEqual(bytes, ReadAll(source));
        Assert.AreEqual(HashOf(bytes), source.Sha256);
    }

    [TestMethod]
    public void FromStream_ContentThatCannotBeHeld_ThrowsResourceLimitExceeded()
    {
        using var store = new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = 1024, AllowTemporaryFiles = false });
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(Content(20_000)));

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => ImportSource.FromStream(stream, store));
    }

    [TestMethod]
    public void FromStream_CanceledToken_ThrowsAndKeepsNothing()
    {
        using var store = new BlobStore();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(Content()));

        Assert.ThrowsExactly<OperationCanceledException>(() => ImportSource.FromStream(stream, store, cancellation.Token));
        Assert.AreEqual(0, store.Count);
    }

    [TestMethod]
    public void FromStream_FailingStream_PropagatesAndKeepsNothing()
    {
        using var store = new BlobStore();
        using Stream stream = TestStreams.NonSeekable(TestStreams.FailAfter(new MemoryStream(Content()), 100, new IOException("boom")));

        Assert.ThrowsExactly<IOException>(() => ImportSource.FromStream(stream, store));
        Assert.AreEqual(0, store.Count);
    }

    [TestMethod]
    public void OpenRead_AfterTheStoreWasDisposed_Throws()
    {
        var store = new BlobStore();
        var source = ImportSource.FromMemory(Content(), store);

        store.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => source.OpenRead());
    }

    [TestMethod]
    public void Factories_InvalidArguments_Throw()
    {
        using var store = new BlobStore();
        using var stream = new MemoryStream();
        using var writeOnly = new WriteOnlyStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => ImportSource.FromStream(null!, store));
        Assert.ThrowsExactly<ArgumentNullException>(() => ImportSource.FromStream(stream, null!));
        Assert.ThrowsExactly<ArgumentException>(() => ImportSource.FromStream(writeOnly, store));
        Assert.ThrowsExactly<ArgumentNullException>(() => ImportSource.FromMemory(Content(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ImportSource.FromPath("a.pdf", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ImportSource.FromPath(null!, store));
        Assert.ThrowsExactly<ArgumentException>(() => ImportSource.FromPath(" ", store));
    }

    [TestMethod]
    public void Type_RemembersNoPathOrName()
    {
        // FR-IMP-504: the only instance state is the store, the id and the length; no member of the type is a string other than the hash.
        (string Name, Type PropertyType)[] members = typeof(ImportSource)
            .GetProperties()
            .Select(static property => (property.Name, property.PropertyType))
            .ToArray();

        CollectionAssert.AreEquivalent(
            s_properties,
            members);
        Assert.IsEmpty(typeof(ImportSource).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Where(static field => field.FieldType == typeof(string)).ToArray());
    }

    private sealed class WriteOnlyStream : MemoryStream
    {
        public override bool CanRead => false;
    }
}
