// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Security;

/// <summary>
/// Temporary-file permissions (T35.11.05, NFR-NFR-177): temporary files are created in the configured directory with owner-only
/// permissions and are deleted on dispose, including after exceptions. The tests drive the three places that make such files through
/// the public API: the spill files of a <see cref="BlobStore"/>, the copy of a <see cref="PackageSource"/> (<c>CopyToTemp</c> and
/// spooling), and the files of an <see cref="OperationScope"/> and of <see cref="AtomicFileWriter"/>.
/// </summary>
/// <remarks>
/// <para>
/// The permission check is the one that the operating system has. On Unix (Linux and macOS) the mode of the file must be exactly
/// owner read and write (0600). On Windows the library cannot set an access list (the file inherits that of its directory), so the
/// check has two parts: while the library holds the file, another handle must not get it for writing or deleting (the share mode),
/// and its access list must not grant access to the broad groups Everyone, Users or Authenticated Users. When the directory itself
/// grants those groups access (a shared <c>TEMP</c>), no file below it can be private and the test ends as inconclusive, saying so,
/// after its other assertions. Each leg of the CI matrix (Linux, macOS, Windows) therefore runs the check that applies to it.
/// </para>
/// <para>
/// Deletion is checked in a separate set of tests that do not depend on the operating system: the file is there while the owner is
/// alive and gone after dispose, after a failed copy, after a cancelled copy, and after an operation that threw.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("NFR-NFR-177")]
public sealed class TempFileTests
{
    private static byte[] Bytes(int length, int seed = 1)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static string CreateDirectory(TestTempDirectory temp)
    {
        string directory = temp.GetPath("configured-temp");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static BlobStore NewStore(string directory, long maxInMemory = 0)
    {
        return new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = maxInMemory, AllowTemporaryFiles = true, TemporaryDirectory = directory });
    }

    private static string[] FilesIn(string directory)
    {
        return Directory.GetFiles(directory);
    }

    private static string OnlyFileIn(string directory)
    {
        string[] files = FilesIn(directory);
        Assert.HasCount(1, files, "Expected exactly one temporary file in " + directory + ": " + string.Join(", ", files));
        return files[0];
    }

    private static void AssertInDirectory(string file, string directory)
    {
        StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        Assert.IsTrue(
            string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar), comparison),
            "The temporary file " + file + " is not in the configured directory " + directory + ".");
    }

    /// <summary>
    /// Checks the permissions of a temporary file that its owner still holds open. Unix: mode 0600. Windows: not shareable for write
    /// or delete, and no access for broad groups; inconclusive (after the checks that did apply) when the directory is not private.
    /// </summary>
    private static void AssertOwnerOnly(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            AssertOwnerOnlyOnWindows(file);
            return;
        }

        UnixFileMode mode = File.GetUnixFileMode(file);
        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode, "The temporary file must be readable and writable by its owner only (0600).");
    }

    [SupportedOSPlatform("windows")]
    private static void AssertOwnerOnlyOnWindows(string file)
    {
        // The library holds the file: no other handle may write to it or delete it.
        AssertRefused(() => new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose());
        AssertRefused(() => new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete).Dispose());
        AssertRefused(() => File.Delete(file));

        string directory = Path.GetDirectoryName(file)!;
        if (GrantsToBroadGroups(new DirectoryInfo(directory).GetAccessControl()))
        {
            Assert.Inconclusive("The directory " + directory + " grants access to Everyone, Users or Authenticated Users, so the files below it inherit that access; owner-only cannot be checked here. The share-mode checks passed.");
        }

        Assert.IsFalse(GrantsToBroadGroups(new FileInfo(file).GetAccessControl()), "The access list of the temporary file grants access to Everyone, Users or Authenticated Users.");
    }

    [SupportedOSPlatform("windows")]
    private static bool GrantsToBroadGroups(FileSystemSecurity security)
    {
        const FileSystemRights Access = FileSystemRights.ReadData | FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete;
        SecurityIdentifier[] broad =
        [
            new(WellKnownSidType.WorldSid, null),
            new(WellKnownSidType.BuiltinUsersSid, null),
            new(WellKnownSidType.AuthenticatedUserSid, null),
        ];
        foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType == AccessControlType.Allow
                && (rule.FileSystemRights & Access) != 0
                && broad.Contains((SecurityIdentifier)rule.IdentityReference))
            {
                return true;
            }
        }

        return false;
    }

    private static void AssertRefused(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        Assert.Fail("The operation on the temporary file succeeded, but the file must not be shared for writing or deleting.");
    }

    // ---- Permissions ----

    [TestMethod]
    public void SpilledBlob_IsCreatedInTheConfiguredDirectoryAsOwnerOnly()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using BlobStore store = NewStore(directory);

        store.Add(Bytes(50_000));

        string file = OnlyFileIn(directory);
        AssertInDirectory(file, directory);
        Assert.AreEqual(1, store.TemporaryFileCount);
        AssertOwnerOnly(file);
    }

    [TestMethod]
    public void CopyToTemp_File_IsCreatedInTheConfiguredDirectoryAsOwnerOnly()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        string original = temp.WriteAllBytes("deck.pptx", Bytes(70_000));
        using BlobStore store = NewStore(directory, maxInMemory: 1_000_000);

        using var source = PackageSource.Open(original, SourceAccess.CopyToTemp, store);

        string file = OnlyFileIn(directory);
        AssertInDirectory(file, directory);
        AssertOwnerOnly(file);
    }

    [TestMethod]
    public void SpooledNonSeekableStream_IsCreatedInTheConfiguredDirectoryAsOwnerOnly()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using BlobStore store = NewStore(directory, maxInMemory: 1_000_000);
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(Bytes(60_000)));

        using var source = PackageSource.Open(stream, SourceAccess.KeepOpen, store);

        string file = OnlyFileIn(directory);
        AssertInDirectory(file, directory);
        AssertOwnerOnly(file);
    }

    [TestMethod]
    public void OperationScopeFile_IsCreatedInTheConfiguredDirectoryAsOwnerOnly()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using OperationScope scope = new(ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), temporaryDirectory: directory);

        using FileStream created = scope.TemporaryFiles.Create("scratch");

        string file = OnlyFileIn(directory);
        AssertInDirectory(file, directory);
        Assert.AreEqual(Path.GetFullPath(file), Path.GetFullPath(created.Name));
        AssertOwnerOnly(file);
    }

    [TestMethod]
    public void AtomicFileWriter_TemporaryFile_IsOwnerOnlyWhileTheDelegateWrites()
    {
        using TestTempDirectory temp = new();
        string target = temp.GetPath("out.pptx");
        string? observed = null;

        AtomicFileWriter.Write(
            target,
            stream =>
            {
                stream.Write(Bytes(1000));
                observed = Directory.GetFiles(temp.Path).Single(path => !string.Equals(path, target, StringComparison.OrdinalIgnoreCase));
                AssertOwnerOnly(observed);
            });

        Assert.IsNotNull(observed);
        Assert.IsTrue(File.Exists(target));
    }

    // ---- Deletion ----

    [TestMethod]
    public void SpilledBlob_IsDeletedWhenTheStoreIsDisposed()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        BlobStore store = NewStore(directory);
        store.Add(Bytes(50_000, seed: 1));
        store.Add(Bytes(40_000, seed: 2));
        Assert.HasCount(2, FilesIn(directory), "The files exist while the store is alive.");

        store.Dispose();

        Assert.IsEmpty(FilesIn(directory));
        Assert.IsEmpty(store.CleanupFailures);
    }

    [TestMethod]
    public void CopyToTemp_File_IsDeletedWhenTheSourceIsDisposed()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        string original = temp.WriteAllBytes("deck.pptx", Bytes(70_000));
        using BlobStore store = NewStore(directory, maxInMemory: 1_000_000);
        var source = PackageSource.Open(original, SourceAccess.CopyToTemp, store);
        Assert.HasCount(1, FilesIn(directory));

        source.Dispose();

        Assert.IsEmpty(FilesIn(directory));
    }

    [TestMethod]
    public void CopyToTemp_File_IsDeletedWhenTheSourceIsDisposedAfterTheStore()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        string original = temp.WriteAllBytes("deck.pptx", Bytes(70_000));
        BlobStore store = NewStore(directory, maxInMemory: 1_000_000);
        var source = PackageSource.Open(original, SourceAccess.CopyToTemp, store);

        // The source still holds its copy open, so the store cannot delete it (it reports that in CleanupFailures); the source does.
        store.Dispose();
        source.Dispose();

        Assert.IsEmpty(FilesIn(directory));
    }

    [TestMethod]
    public void FailedCopy_LeavesNoTemporaryFile()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using BlobStore store = NewStore(directory, maxInMemory: 1_000_000);
        using Stream failing = TestStreams.FailAfter(new MemoryStream(Bytes(300_000)), 100_000);

        Assert.Throws<IOException>(() => PackageSource.Open(failing, SourceAccess.CopyToTemp, store));

        Assert.IsEmpty(FilesIn(directory));
    }

    [TestMethod]
    public void FailedBlobAdd_LeavesNoTemporaryFile()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using BlobStore store = NewStore(directory);
        using Stream failing = TestStreams.FailAfter(new MemoryStream(Bytes(300_000)), 100_000);

        Assert.Throws<IOException>(() => store.Add(failing));

        Assert.IsEmpty(FilesIn(directory));
        Assert.AreEqual(0, store.Count);
    }

    [TestMethod]
    public void CanceledCopy_LeavesNoTemporaryFile()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        string original = temp.WriteAllBytes("deck.pptx", Bytes(300_000));
        using BlobStore store = NewStore(directory, maxInMemory: 1_000_000);
        using CancellationTokenSource cancellation = new();
        using Stream source = new MemoryStream(Bytes(300_000));
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => PackageSource.Open(original, SourceAccess.CopyToTemp, store, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => store.Add(source, cancellation.Token));

        Assert.IsEmpty(FilesIn(directory));
    }

    [TestMethod]
    public void OperationScope_DeletesItsFilesWhenTheOperationSucceeds()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using OperationScope scope = new(ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), temporaryDirectory: directory);

        scope.Run(inner =>
        {
            using FileStream file = inner.TemporaryFiles.Create("scratch");
            file.Write(Bytes(100));
            Assert.HasCount(1, FilesIn(directory));
        });

        Assert.IsEmpty(FilesIn(directory));
    }

    [TestMethod]
    public void OperationScope_DeletesItsFilesWhenTheOperationThrows()
    {
        using TestTempDirectory temp = new();
        string directory = CreateDirectory(temp);
        using OperationScope scope = new(ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), temporaryDirectory: directory);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => scope.Run(inner =>
        {
            FileStream file = inner.TemporaryFiles.Create("scratch");
            inner.Register(file);
            file.Write(Bytes(100));
            throw new InvalidOperationException("The operation failed.");
        }));

        Assert.AreEqual("The operation failed.", exception.Message);
        Assert.IsEmpty(FilesIn(directory));
        Assert.IsEmpty(scope.CleanupFailures);
    }

    [TestMethod]
    public void AtomicFileWriter_LeavesNoTemporaryFileWhenTheDelegateThrows()
    {
        using TestTempDirectory temp = new();
        string target = temp.WriteAllBytes("out.pptx", [1, 2, 3]);

        Assert.Throws<InvalidOperationException>(() => AtomicFileWriter.Write(
            target,
            stream =>
            {
                stream.Write(Bytes(1000));
                throw new InvalidOperationException("The write failed.");
            }));

        CollectionAssert.AreEqual(new[] { target }, FilesIn(temp.Path));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(target), "The target is unchanged.");
    }

    [TestMethod]
    public void AtomicFileWriter_LeavesOnlyTheTargetWhenTheWriteSucceeds()
    {
        using TestTempDirectory temp = new();
        string target = temp.GetPath("out.pptx");

        AtomicFileWriter.Write(target, stream => stream.Write(Bytes(1000)));

        CollectionAssert.AreEqual(new[] { target }, FilesIn(temp.Path));
    }
}
