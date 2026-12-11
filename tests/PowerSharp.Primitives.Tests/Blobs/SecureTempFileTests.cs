// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.AccessControl;
using System.Security.Principal;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Blobs;

/// <summary>
/// Tests of <see cref="SecureTempFile"/> (T32.03.06, spec 32 FR-SEC-009): the file exists only when the blob-store policy allows
/// temporary files, it is restricted to its owner, and it is deleted on dispose and with the store.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-009")]
public sealed class SecureTempFileTests
{
    private static BlobStore StoreIn(TestTempDirectory directory, bool allowFiles = true)
    {
        return new BlobStore(new BlobStoreOptions { TemporaryDirectory = directory.Path, AllowTemporaryFiles = allowFiles });
    }

    [TestMethod]
    public void Create_MakesAnEmptyReadWriteFileInTheStoreDirectory()
    {
        using var directory = new TestTempDirectory();
        using BlobStore store = StoreIn(directory);

        using var file = SecureTempFile.Create(store, 10);

        Assert.AreEqual(directory.Path, Path.GetDirectoryName(file.Path));
        StringAssert.StartsWith(Path.GetFileName(file.Path), "powersharp-secure.");
        Assert.IsTrue(File.Exists(file.Path));
        Assert.AreEqual(0, file.Stream.Length);
        Assert.IsFalse(file.IsDisposed);

        byte[] content = [1, 2, 3, 4, 5];
        file.Stream.Write(content);
        file.Stream.Flush();
        file.Stream.Position = 0;
        byte[] back = new byte[5];
        file.Stream.ReadExactly(back);
        CollectionAssert.AreEqual(content, back);
    }

    [TestMethod]
    public void Create_TwoFiles_GetDifferentNames()
    {
        using var directory = new TestTempDirectory();
        using BlobStore store = StoreIn(directory);

        using var first = SecureTempFile.Create(store);
        using var second = SecureTempFile.Create(store);

        Assert.AreNotEqual(first.Path, second.Path);
        Assert.AreEqual(2, Directory.GetFiles(directory.Path).Length);
    }

    [TestMethod]
    public void Dispose_DeletesTheFile_AndIsIdempotent()
    {
        using var directory = new TestTempDirectory();
        using BlobStore store = StoreIn(directory);
        var file = SecureTempFile.Create(store);
        file.Stream.Write([9, 9, 9]);
        string path = file.Path;

        file.Dispose();
        file.Dispose();

        Assert.IsFalse(File.Exists(path));
        Assert.IsTrue(file.IsDisposed);
        Assert.AreEqual(path, file.Path);
        Assert.Throws<ObjectDisposedException>(() => _ = file.Stream);
        Assert.AreEqual(0, Directory.GetFiles(directory.Path).Length);
    }

    [TestMethod]
    public void DisposingTheStoreFirst_LeavesNoFileOnceTheFileIsDisposed()
    {
        using var directory = new TestTempDirectory();
        BlobStore store = StoreIn(directory);
        var file = SecureTempFile.Create(store);
        string path = file.Path;
        Assert.IsTrue(File.Exists(path));

        store.Dispose();
        if (!OperatingSystem.IsWindows())
        {
            // Unix unlinks a file that is open; on Windows the store cannot delete it while the handle is open and lists the failure.
            Assert.IsFalse(File.Exists(path));
        }

        file.Dispose();

        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(0, Directory.GetFiles(directory.Path).Length);
    }

    [TestMethod]
    public void Create_WhenTemporaryFilesAreNotAllowed_FailsWithPS0511_AndCreatesNothing()
    {
        using var directory = new TestTempDirectory();
        using BlobStore store = StoreIn(directory, allowFiles: false);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => SecureTempFile.Create(store, 100));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0, Directory.GetFiles(directory.Path).Length);
    }

    [TestMethod]
    public void Create_RejectsNullStoreNegativeSizeAndDisposedStore()
    {
        using var directory = new TestTempDirectory();
        BlobStore store = StoreIn(directory);

        Assert.Throws<ArgumentNullException>(() => SecureTempFile.Create(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => SecureTempFile.Create(store, -1));
        store.Dispose();
        Assert.Throws<ObjectDisposedException>(() => SecureTempFile.Create(store));
        Assert.AreEqual(0, Directory.GetFiles(directory.Path).Length);
    }

    [TestMethod]
    public void Create_OnUnix_GivesTheFileTheMode0600()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Unix modes do not exist on Windows; the Windows case is the access-rule test.");
            return;
        }

        using var directory = new TestTempDirectory();
        using BlobStore store = StoreIn(directory);

        using var file = SecureTempFile.Create(store);

        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file.Path));
    }

    [TestMethod]
    public void EnsureOwnerOnly_OnUnix_TightensAFileThatOthersCanRead()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Unix modes do not exist on Windows; the Windows case is the access-rule test.");
            return;
        }

        using var directory = new TestTempDirectory();
        string path = directory.GetPath("loose.tmp");
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        TemporaryDirectoryDefaults.EnsureOwnerOnly(stream);

        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    [TestMethod]
    public void Create_OnWindows_ReplacesTheAccessRulesWithOneRuleForTheCurrentUser()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("The Windows access rules do not exist elsewhere; the Unix case is the mode test.");
            return;
        }

        using var directory = new TestTempDirectory();
        using BlobStore store = StoreIn(directory);

        using var file = SecureTempFile.Create(store);

        FileSecurity security = new FileInfo(file.Path).GetAccessControl();
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User!;
        AuthorizationRuleCollection rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
        Assert.IsTrue(security.AreAccessRulesProtected, "The file no longer inherits the rules of its directory.");
        Assert.AreEqual(1, rules.Count);
        var rule = (FileSystemAccessRule)rules[0]!;
        Assert.AreEqual(user, rule.IdentityReference);
        Assert.AreEqual(AccessControlType.Allow, rule.AccessControlType);
        Assert.AreEqual(FileSystemRights.FullControl, rule.FileSystemRights);
        Assert.IsFalse(rule.IsInherited);
        file.Stream.Write([1, 2, 3]);
    }
}
