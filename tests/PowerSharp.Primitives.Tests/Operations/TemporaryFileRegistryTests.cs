// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Operations;

/// <summary>
/// Tests of <see cref="TemporaryFileRegistry"/> (T05.03.04, FR-DIA-193, spec 05 sections 6.7 and 6.8): deterministic names, files that
/// are never overwritten, deletion in reverse order that never throws, ownership hand-over, and the closed state.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-193")]
public sealed class TemporaryFileRegistryTests
{
    // ---- Construction ----

    [TestMethod]
    public void Constructor_WithoutDirectory_UsesTheSystemTemporaryDirectory()
    {
        var registry = new TemporaryFileRegistry();

        Assert.AreEqual(Path.GetFullPath(Path.GetTempPath()), registry.Directory);
        Assert.AreEqual(0, registry.Count);
        Assert.IsFalse(registry.IsClosed);
    }

    [TestMethod]
    public void Constructor_RelativeDirectory_IsMadeAbsolute()
    {
        var registry = new TemporaryFileRegistry("relative-dir");

        Assert.IsTrue(Path.IsPathRooted(registry.Directory));
    }

    [TestMethod]
    public void Constructor_BlankDirectory_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new TemporaryFileRegistry(" "));
        Assert.ThrowsExactly<ArgumentException>(() => new TemporaryFileRegistry(string.Empty));
    }

    // ---- Create (spec 05 section 6.8, step 1) ----

    [TestMethod]
    public void Create_MakesDeterministicNamesFromThePrefixAndACounter()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);

        using FileStream first = registry.Create("deck.pptx");
        using FileStream second = registry.Create("deck.pptx");
        using FileStream third = registry.Create();

        Assert.AreEqual(Path.Combine(registry.Directory, "deck.pptx.000001.tmp"), first.Name);
        Assert.AreEqual(Path.Combine(registry.Directory, "deck.pptx.000002.tmp"), second.Name);
        Assert.AreEqual(Path.Combine(registry.Directory, "powersharp.000003.tmp"), third.Name);
        Assert.AreEqual(3, registry.Count);
        CollectionAssert.AreEqual(new[] { first.Name, second.Name, third.Name }, registry.GetPaths().ToArray());
    }

    [TestMethod]
    public void Create_TwoRegistriesOnTheSameDirectory_NeverShareAFile()
    {
        using var temp = new TestTempDirectory();
        var one = new TemporaryFileRegistry(temp.Path);
        var two = new TemporaryFileRegistry(temp.Path);

        using FileStream fromOne = one.Create("shared");
        using FileStream fromTwo = two.Create("shared");

        Assert.AreNotEqual(fromOne.Name, fromTwo.Name);
        Assert.AreEqual(Path.Combine(one.Directory, "shared.000002.tmp"), fromTwo.Name);
    }

    [TestMethod]
    public void Create_ExistingFileWithTheName_IsSkippedAndNeverOverwrittenOrDeleted()
    {
        using var temp = new TestTempDirectory();
        string foreign = temp.WriteAllBytes("keep.000001.tmp", [1, 2, 3]);
        var registry = new TemporaryFileRegistry(temp.Path);

        FileStream stream = registry.Create("keep");
        string name = stream.Name;
        stream.Dispose();
        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.AreEqual(Path.Combine(registry.Directory, "keep.000002.tmp"), name);
        Assert.IsEmpty(failures);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(foreign));
        Assert.IsFalse(File.Exists(name));
    }

    // Other processes use the same names in the same directory, and delete their files at any moment.
    [TestMethod]
    public void Create_WhileOthersCreateAndDeleteTheSameNames_NeverFails()
    {
        using var temp = new TestTempDirectory();
        string directory = temp.Path;

        _ = Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            for (int i = 0; i < 100; i++)
            {
                var registry = new TemporaryFileRegistry(directory);
                using (registry.Create())
                {
                }

                Assert.IsEmpty(registry.DeleteAll());
            }
        });

        Assert.IsEmpty(Directory.GetFiles(directory));
    }

    [TestMethod]
    public void Create_ReturnsAnEmptyReadableAndWritableStream()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);

        using FileStream stream = registry.Create();
        stream.Write([7, 8, 9]);
        stream.Position = 0;
        byte[] read = new byte[3];
        stream.ReadExactly(read);

        CollectionAssert.AreEqual(new byte[] { 7, 8, 9 }, read);
        Assert.IsTrue(stream.CanRead);
        Assert.IsTrue(stream.CanWrite);
    }

    [TestMethod]
    public void Create_InAnotherDirectory_UsesIt()
    {
        using var temp = new TestTempDirectory();
        Directory.CreateDirectory(temp.GetPath("target"));
        var registry = new TemporaryFileRegistry(temp.Path);

        using FileStream stream = registry.Create("out.pptx", temp.GetPath("target"));

        Assert.AreEqual(Path.Combine(temp.GetPath("target"), "out.pptx.000001.tmp"), stream.Name);
    }

    [TestMethod]
    public void Create_MissingDirectory_ThrowsIoExceptionAndRegistersNothing()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.GetPath("missing"));

        Assert.ThrowsExactly<DirectoryNotFoundException>(() => registry.Create());

        Assert.AreEqual(0, registry.Count);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("a/b")]
    [DataRow("..")]
    public void Create_PrefixThatIsNotAPlainName_Throws(string prefix)
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);

        Assert.Throws<ArgumentException>(() => registry.Create(prefix));
        Assert.AreEqual(0, registry.Count);
    }

    [TestMethod]
    public void Create_Concurrently_GivesEveryCallerItsOwnFile()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        var names = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 64, _ =>
        {
            using FileStream stream = registry.Create("p");
            names.Add(stream.Name);
        });

        Assert.AreEqual(64, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.AreEqual(64, registry.Count);
    }

    // ---- Register, Contains, Detach ----

    [TestMethod]
    public void Register_FileThatDoesNotExistYet_IsDeletedLaterWhenItWasWritten()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        string path = temp.GetPath("late.bin");

        string registered = registry.Register(path);
        File.WriteAllBytes(path, [1]);
        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.AreEqual(Path.GetFullPath(path), registered);
        Assert.IsEmpty(failures);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public void Register_RegisteredNameThatNeverGotAFile_IsNotAnError()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        _ = registry.Register(temp.GetPath("never.bin"));
        _ = registry.Register(temp.GetPath("no-such-dir", "never.bin"));

        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.IsEmpty(failures);
    }

    [TestMethod]
    public void Register_TwiceOrWithAnotherSpelling_CountsOnce()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);

        _ = registry.Register(temp.GetPath("a.bin"));
        _ = registry.Register(temp.GetPath("sub", "..", "a.bin"));

        Assert.AreEqual(1, registry.Count);
        Assert.IsTrue(registry.Contains(temp.GetPath("a.bin")));
        Assert.IsFalse(registry.Contains(temp.GetPath("b.bin")));
    }

    [TestMethod]
    public void RegisterAndContains_BlankPath_Throw()
    {
        var registry = new TemporaryFileRegistry();

        Assert.Throws<ArgumentException>(() => registry.Register(" "));
        Assert.Throws<ArgumentNullException>(() => registry.Contains(null!));
        Assert.Throws<ArgumentException>(() => registry.Detach(string.Empty));
        Assert.Throws<ArgumentException>(() => registry.Delete(string.Empty));
    }

    [TestMethod]
    public void Detach_ReleasesTheFileWithoutDeletingIt()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        FileStream stream = registry.Create("spill");
        string path = stream.Name;
        stream.Dispose();

        Assert.IsTrue(registry.Detach(path));
        Assert.IsFalse(registry.Detach(path));
        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.IsEmpty(failures);
        Assert.IsTrue(File.Exists(path));
        Assert.AreEqual(0, registry.Count);
    }

    [TestMethod]
    public void DetachAll_ReturnsThePathsInRegistrationOrderAndKeepsTheFiles()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        FileStream first = registry.Create("a");
        FileStream second = registry.Create("b");
        string[] expected = [first.Name, second.Name];
        first.Dispose();
        second.Dispose();

        IReadOnlyList<string> detached = registry.DetachAll();
        _ = registry.DeleteAll();

        CollectionAssert.AreEqual(expected, detached.ToArray());
        Assert.IsTrue(expected.All(File.Exists));
    }

    // ---- Delete ----

    [TestMethod]
    public void Delete_RemovesOneRegisteredFileNow()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        FileStream keep = registry.Create("keep");
        FileStream drop = registry.Create("drop");
        string dropPath = drop.Name;
        keep.Dispose();
        drop.Dispose();

        Assert.IsTrue(registry.Delete(dropPath));
        Assert.IsFalse(registry.Delete(dropPath));

        Assert.IsFalse(File.Exists(dropPath));
        Assert.IsTrue(File.Exists(keep.Name));
        Assert.AreEqual(1, registry.Count);
    }

    [TestMethod]
    public void Delete_FileThatIsNotRegistered_IsLeftAlone()
    {
        using var temp = new TestTempDirectory();
        string foreign = temp.WriteAllText("foreign.txt", "x");
        var registry = new TemporaryFileRegistry(temp.Path);

        Assert.IsFalse(registry.Delete(foreign));

        Assert.IsTrue(File.Exists(foreign));
    }

    [TestMethod]
    public void Delete_Failure_PropagatesAndKeepsTheFileRegistered()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path, static _ => throw new IOException("locked"));
        string path = registry.Register(temp.GetPath("held.bin"));

        Assert.Throws<IOException>(() => registry.Delete(path));

        Assert.IsTrue(registry.Contains(path));
    }

    // ---- DeleteAll (spec 05 section 6.7) ----

    [TestMethod]
    public void DeleteAll_DeletesNewestFirstAndCloses()
    {
        using var temp = new TestTempDirectory();
        var order = new List<string>();
        var registry = new TemporaryFileRegistry(temp.Path, path => order.Add(Path.GetFileName(path)));
        _ = registry.Register(temp.GetPath("one"));
        _ = registry.Register(temp.GetPath("two"));
        _ = registry.Register(temp.GetPath("three"));

        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.IsEmpty(failures);
        Assert.AreEqual("three,two,one", string.Join(',', order));
        Assert.IsTrue(registry.IsClosed);
        Assert.AreEqual(0, registry.Count);
    }

    [TestMethod]
    public void DeleteAll_FailingFiles_NeverThrowAndTheOthersAreStillDeleted()
    {
        using var temp = new TestTempDirectory();
        var deleted = new List<string>();
        var registry = new TemporaryFileRegistry(
            temp.Path,
            path =>
            {
                string name = Path.GetFileName(path);
                if (name == "bad1" || name == "bad2")
                {
                    throw new IOException("cannot delete " + name);
                }

                deleted.Add(name);
            });
        _ = registry.Register(temp.GetPath("good1"));
        _ = registry.Register(temp.GetPath("bad1"));
        _ = registry.Register(temp.GetPath("good2"));
        _ = registry.Register(temp.GetPath("bad2"));

        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.AreEqual("good2,good1", string.Join(',', deleted));
        Assert.HasCount(2, failures);
        Assert.IsTrue(failures.All(static failure => failure is IOException));
        Assert.AreEqual("cannot delete bad2", failures[0].Message);
        Assert.AreEqual("cannot delete bad1", failures[1].Message);
    }

    [TestMethod]
    public void DeleteAll_CalledTwice_DoesNothingTheSecondTime()
    {
        using var temp = new TestTempDirectory();
        int calls = 0;
        var registry = new TemporaryFileRegistry(temp.Path, _ => calls++);
        _ = registry.Register(temp.GetPath("a"));

        _ = registry.DeleteAll();
        IReadOnlyList<Exception> again = registry.DeleteAll();

        Assert.AreEqual(1, calls);
        Assert.IsEmpty(again);
    }

    // ---- The closed state ----

    [TestMethod]
    public void Create_AfterDeleteAll_ThrowsObjectDisposedAndCreatesNothing()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        _ = registry.DeleteAll();

        Assert.ThrowsExactly<ObjectDisposedException>(() => registry.Create());

        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    [TestMethod]
    public void Register_AfterDeleteAll_DeletesTheFileAtOnce()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        _ = registry.DeleteAll();
        string path = temp.WriteAllText("late.txt", "x");

        string registered = registry.Register(path);

        Assert.AreEqual(Path.GetFullPath(path), registered);
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(0, registry.Count);
    }

    [TestMethod]
    public void Register_AfterDeleteAllWithAFailingDelete_GoesToTheLateFailureHandler()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path, static _ => throw new IOException("late"));
        var handled = new List<Exception>();
        registry.LateFailureHandler = handled.Add;
        _ = registry.DeleteAll();

        _ = registry.Register(temp.GetPath("late.bin"));

        Assert.HasCount(1, handled);
        Assert.AreEqual("late", handled[0].Message);
    }

    [TestMethod]
    public void Detach_AfterDeleteAll_ReturnsFalse()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        string path = registry.Register(temp.GetPath("a"));
        _ = registry.DeleteAll();

        Assert.IsFalse(registry.Detach(path));
    }

    // ---- The real file system ----

    [TestMethod]
    public void DeleteAll_RealFiles_AreGoneAfterTheStreamsWereClosed()
    {
        using var temp = new TestTempDirectory();
        var registry = new TemporaryFileRegistry(temp.Path);
        FileStream first = registry.Create("r");
        FileStream second = registry.Create("r");
        first.Write([1]);
        string[] paths = [first.Name, second.Name];
        first.Dispose();
        second.Dispose();

        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.IsEmpty(failures);
        Assert.IsTrue(paths.All(static path => !File.Exists(path)));
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    [TestMethod]
    public void DeleteAll_PathThatIsADirectory_IsReportedNotThrown()
    {
        using var temp = new TestTempDirectory();
        string directory = temp.GetPath("not-a-file");
        Directory.CreateDirectory(directory);
        var registry = new TemporaryFileRegistry(temp.Path);
        _ = registry.Register(directory);

        IReadOnlyList<Exception> failures = registry.DeleteAll();

        Assert.HasCount(1, failures);
        Assert.IsTrue(Directory.Exists(directory));
    }
}
