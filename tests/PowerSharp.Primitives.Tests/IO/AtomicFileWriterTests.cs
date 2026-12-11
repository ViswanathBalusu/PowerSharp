// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Versioning;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.IO;

/// <summary>
/// Tests of <see cref="AtomicFileWriter"/> (T05.03.05, FR-DIA-195, spec 05 section 6.8): the deterministic temporary name, the
/// replacement on success, an unchanged target and a deleted temporary file on cancellation and failure, the file system's
/// errors, and the scope overloads.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-195")]
public sealed class AtomicFileWriterTests
{
    private static readonly byte[] s_original = [1, 2, 3, 4, 5, 6, 7, 8];

    private static readonly byte[] s_single = [42];

    private static readonly byte[] s_replacement = [9, 8, 7, 6, 5, 4, 3, 2, 1, 0];

    private static string[] FileNames(TestTempDirectory temp)
    {
        return [.. Directory.EnumerateFiles(temp.Path).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
    }

    private static string MakeTarget(TestTempDirectory temp, string name = "deck.pptx")
    {
        return temp.WriteAllBytes(name, s_original);
    }

    private static OperationScope NewScope(TestTempDirectory temp, CancellationToken cancellation = default)
    {
        return new OperationScope(
            ResourceLimits.Server,
            new DiagnosticsReporter(new CollectingDiagnosticsSink()),
            temporaryDirectory: temp.Path,
            cancellation: cancellation);
    }

    // ---- Success ----

    [TestMethod]
    public void Write_NewTarget_CreatesTheFileAndLeavesNoTemporaryFile()
    {
        using var temp = new TestTempDirectory();
        string target = temp.GetPath("new.pptx");

        AtomicFileWriter.Write(target, stream => stream.Write(s_replacement));

        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target));
        Assert.AreEqual("new.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_ExistingTarget_ReplacesItWithTheNewBytes()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);

        AtomicFileWriter.Write(target, stream => stream.Write(s_replacement));

        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_ShorterContentThanTheOldTarget_DoesNotKeepTheOldTail()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);

        AtomicFileWriter.Write(target, stream => stream.Write(s_single));

        CollectionAssert.AreEqual(s_single, File.ReadAllBytes(target));
    }

    [TestMethod]
    public void Write_RelativePath_IsResolvedAgainstTheCurrentDirectory()
    {
        using var temp = new TestTempDirectory();
        string target = temp.GetPath("rel.bin");
        string relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), target);

        AtomicFileWriter.Write(relative, stream => stream.Write(s_replacement));

        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target));
    }

    // ---- The temporary file ----

    [TestMethod]
    public void Write_TemporaryFile_HasADeterministicNameInTheTargetDirectory()
    {
        using var temp = new TestTempDirectory();
        string target = temp.GetPath("deck.pptx");
        var names = new List<string>();

        for (int i = 0; i < 2; i++)
        {
            AtomicFileWriter.Write(
                target,
                stream =>
                {
                    var file = (FileStream)stream;
                    names.Add(file.Name);
                    Assert.IsTrue(File.Exists(file.Name), "The temporary file exists while the delegate writes.");
                    Assert.IsFalse(File.Exists(target) && i == 0, "The target is not created before the replacement.");
                    stream.Write(s_replacement);
                });
        }

        Assert.AreEqual(temp.GetPath("deck.pptx.000001.tmp"), names[0]);
        Assert.AreEqual(names[0], names[1], "Every save has its own registry, so the name repeats: it never depends on the clock or a random value.");
    }

    [TestMethod]
    public void Write_TemporaryNameTaken_UsesTheNextCounterValueAndKeepsTheOtherFile()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        string squatter = temp.WriteAllText("deck.pptx.000001.tmp", "not ours");
        string? used = null;

        AtomicFileWriter.Write(target, stream => used = ((FileStream)stream).Name);

        Assert.AreEqual(temp.GetPath("deck.pptx.000002.tmp"), used);
        Assert.AreEqual("not ours", File.ReadAllText(squatter));
    }

    [TestMethod]
    public void Write_Success_ContentIsReadableByOthersAfterTheReturn()
    {
        using var temp = new TestTempDirectory();
        string target = temp.GetPath("big.bin");
        byte[] big = new byte[300_000];
        new Random(7).NextBytes(big);

        AtomicFileWriter.Write(target, stream => stream.Write(big));

        using var reader = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.AreEqual(big.Length, reader.Length);
    }

    // ---- Cancellation and failure ----

    [TestMethod]
    public void Write_CancelledMidWrite_LeavesTheOriginalBytesAndNoTemporaryFile()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            AtomicFileWriter.Write(
                target,
                stream =>
                {
                    stream.Write(s_replacement);
                    cts.Cancel();
                    cts.Token.ThrowIfCancellationRequested();
                },
                cts.Token));

        Assert.AreEqual(cts.Token, exception.CancellationToken);
        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_CancelledAfterTheDelegateReturned_DoesNotReplaceTheTarget()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            AtomicFileWriter.Write(
                target,
                stream =>
                {
                    stream.Write(s_replacement);
                    cts.Cancel();
                },
                cts.Token));

        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_TokenCancelledBeforeTheStart_CreatesNothing()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        bool called = false;

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            AtomicFileWriter.Write(target, _ => called = true, new CancellationToken(canceled: true)));

        Assert.IsFalse(called);
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
    }

    [TestMethod]
    public void Write_DelegateFails_RethrowsTheSameExceptionDeletesTheTemporaryFileAndKeepsTheTarget()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        var failure = new InvalidOperationException("boom");

        InvalidOperationException caught = Assert.ThrowsExactly<InvalidOperationException>(() =>
            AtomicFileWriter.Write(
                target,
                stream =>
                {
                    stream.Write(s_replacement);
                    throw failure;
                }));

        Assert.AreSame(failure, caught);
        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_FailureOnANewTarget_LeavesNothingBehind()
    {
        using var temp = new TestTempDirectory();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            AtomicFileWriter.Write(temp.GetPath("none.pptx"), _ => throw new InvalidOperationException()));

        Assert.AreEqual(0, FileNames(temp).Length);
    }

    // ---- File system errors ----

    [TestMethod]
    public void Write_MissingDirectory_ReportsTheIoErrorAndCreatesNothing()
    {
        using var temp = new TestTempDirectory();
        string target = temp.GetPath("missing", "deck.pptx");
        bool called = false;

        Assert.ThrowsExactly<DirectoryNotFoundException>(() => AtomicFileWriter.Write(target, _ => called = true));

        Assert.IsFalse(called);
        Assert.IsFalse(Directory.Exists(temp.GetPath("missing")), "The writer does not create the directory.");
    }

    [TestMethod]
    public void Write_ReadOnlyTargetFile_ReportsTheErrorAndLeavesTheTargetAndNoTemporaryFile()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("A read-only file can be replaced by a rename on Unix; the Unix case is the read-only directory test.");
        }

        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        File.SetAttributes(target, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsExactly<UnauthorizedAccessException>(() => AtomicFileWriter.Write(target, stream => stream.Write(s_replacement)));

            CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
            Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
        }
        finally
        {
            File.SetAttributes(target, FileAttributes.Normal);
        }
    }

    [TestMethod]
    [UnsupportedOSPlatform("windows")]
    public void Write_ReadOnlyDirectory_ReportsTheIoError()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("A directory attribute does not stop file creation on Windows; the Windows case is the read-only file test.");
        }

        using var temp = new TestTempDirectory();
        string directory = temp.GetPath("ro");
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "deck.pptx");
        File.WriteAllBytes(target, s_original);
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            if (CanCreateFileIn(directory))
            {
                Assert.Inconclusive("The process can write to a read-only directory (running as root).");
            }

            Assert.ThrowsExactly<UnauthorizedAccessException>(() => AtomicFileWriter.Write(target, stream => stream.Write(s_replacement)));

            CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        }
        finally
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static bool CanCreateFileIn(string directory)
    {
        string probe = Path.Combine(directory, "probe.tmp");
        try
        {
            using (File.Create(probe))
            {
            }

            File.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    [TestMethod]
    public void Write_TargetIsADirectory_ReportsTheErrorAndDeletesTheTemporaryFile()
    {
        using var temp = new TestTempDirectory();
        string target = temp.GetPath("deck.pptx");
        Directory.CreateDirectory(target);

        // The move onto a directory is an access error on Windows and an IO error on Unix.
        Exception caught = Assert.Throws<Exception>(() => AtomicFileWriter.Write(target, stream => stream.Write(s_replacement)));

        Assert.IsTrue(caught is IOException or UnauthorizedAccessException, caught.GetType().Name);
        Assert.IsTrue(Directory.Exists(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp).Concat(Directory.EnumerateDirectories(temp.Path).Select(static d => Path.GetFileName(d)))));
    }

    [TestMethod]
    public void Write_InvalidArguments_Throw()
    {
        using var temp = new TestTempDirectory();

        Assert.ThrowsExactly<ArgumentNullException>(() => AtomicFileWriter.Write(null!, _ => { }));
        Assert.ThrowsExactly<ArgumentException>(() => AtomicFileWriter.Write(" ", _ => { }));
        Assert.ThrowsExactly<ArgumentNullException>(() => AtomicFileWriter.Write(temp.GetPath("a.bin"), null!));
        Assert.ThrowsExactly<ArgumentException>(() => AtomicFileWriter.Write(temp.Path + Path.DirectorySeparatorChar, _ => { }));
        Assert.ThrowsExactly<ArgumentNullException>(() => AtomicFileWriter.Write(null!, temp.GetPath("a.bin"), _ => { }));
        Assert.ThrowsExactly<ArgumentNullException>(() => AtomicFileWriter.WriteAsync(null!, (_, _) => ValueTask.CompletedTask, CancellationToken.None));
        Assert.AreEqual(0, FileNames(temp).Length);
    }

    // ---- Scope overloads ----

    [TestMethod]
    public void Write_WithScope_RegistersTheTemporaryFileWhileWritingAndReleasesItAfterTheReplacement()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using OperationScope scope = NewScope(temp);
        bool registeredWhileWriting = false;

        AtomicFileWriter.Write(
            scope,
            target,
            stream =>
            {
                registeredWhileWriting = scope.TemporaryFiles.Contains(((FileStream)stream).Name);
                stream.Write(s_replacement);
            });

        Assert.IsTrue(registeredWhileWriting);
        Assert.AreEqual(0, scope.TemporaryFiles.Count);
        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target));
        scope.Complete();
        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target), "The scope's cleanup does not touch the saved target.");
    }

    [TestMethod]
    public void Write_WithScopeAndCallerCancellationMidWrite_LeavesTheTargetAndTheScopeHoldsNoFiles()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cts.Token);

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            scope.Run(s =>
                AtomicFileWriter.Write(
                    s,
                    target,
                    stream =>
                    {
                        stream.Write(s_replacement);
                        cts.Cancel();
                        s.CreateCheckpoint(1).Check();
                    })));

        Assert.AreEqual(cts.Token, exception.CancellationToken);
        Assert.AreEqual(0, scope.TemporaryFiles.Count);
        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_WithScopeAndCancellationAfterTheDelegate_ThrowsFromTheScopeCheckpointBeforeTheReplacement()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cts.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            scope.Run(s => AtomicFileWriter.Write(s, target, stream =>
            {
                stream.Write(s_replacement);
                cts.Cancel();
            })));

        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_WithScopeThatEnded_ThrowsAndCreatesNoFile()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using OperationScope scope = NewScope(temp);
        scope.Complete();

        Assert.ThrowsExactly<ObjectDisposedException>(() => AtomicFileWriter.Write(scope, target, stream => stream.Write(s_replacement)));

        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public void Write_TemporaryFileThatCannotBeDeleted_KeepsTheOriginalExceptionAndTheFileStaysRegistered()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Unix deletes open files; the failure to delete is simulated by a second handle on Windows only.");
        }

        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using OperationScope scope = NewScope(temp);
        FileStream? other = null;
        var failure = new InvalidOperationException("boom");
        try
        {
            InvalidOperationException caught = Assert.ThrowsExactly<InvalidOperationException>(() =>
                AtomicFileWriter.Write(
                    scope,
                    target,
                    stream =>
                    {
                        other = new FileStream(((FileStream)stream).Name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        throw failure;
                    }));

            Assert.AreSame(failure, caught);
            Assert.AreEqual(1, scope.TemporaryFiles.Count, "The undeleted file stays registered so that the scope's cleanup tries again.");
            CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        }
        finally
        {
            other?.Dispose();
        }

        scope.Fail(failure);
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    // ---- Asynchronous overloads ----

    [TestMethod]
    public async Task WriteAsync_Success_ReplacesTheTarget()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);

        await AtomicFileWriter.WriteAsync(
            target,
            async (stream, token) =>
            {
                await stream.WriteAsync(s_replacement, token);
                await Task.Yield();
            },
            CancellationToken.None);

        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public async Task WriteAsync_CancelledMidWrite_LeavesTheOriginalBytes()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await AtomicFileWriter.WriteAsync(
                target,
                async (stream, token) =>
                {
                    await stream.WriteAsync(s_replacement, token);
                    await cts.CancelAsync();
                    token.ThrowIfCancellationRequested();
                },
                cts.Token));

        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public async Task WriteAsync_DelegateFails_DeletesTheTemporaryFileAndKeepsTheTarget()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
            await AtomicFileWriter.WriteAsync(
                target,
                async (stream, token) =>
                {
                    await stream.WriteAsync(s_replacement, token);
                    throw new InvalidOperationException("boom");
                },
                CancellationToken.None));

        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public async Task WriteAsync_WithScope_UsesTheScopeTokenAndRegistry()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cts.Token);
        bool registered = false;
        CancellationToken seen = default;

        await AtomicFileWriter.WriteAsync(
            scope,
            target,
            async (stream, token) =>
            {
                seen = token;
                registered = scope.TemporaryFiles.Contains(((FileStream)stream).Name);
                await stream.WriteAsync(s_replacement, token);
            },
            CancellationToken.None);

        Assert.IsTrue(registered);
        Assert.AreEqual(scope.Cancellation, seen);
        Assert.AreEqual(0, scope.TemporaryFiles.Count);
        CollectionAssert.AreEqual(s_replacement, File.ReadAllBytes(target));
    }

    [TestMethod]
    public async Task WriteAsync_WithScopeCancelledMidWrite_LeavesTheTarget()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using var cts = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cts.Token);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await AtomicFileWriter.WriteAsync(
                scope,
                target,
                async (stream, token) =>
                {
                    await stream.WriteAsync(s_replacement, token);
                    await cts.CancelAsync();
                },
                CancellationToken.None));

        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }

    [TestMethod]
    public async Task WriteAsync_WithScopeAndAnExtraToken_TheExtraTokenCancelsTheSave()
    {
        using var temp = new TestTempDirectory();
        string target = MakeTarget(temp);
        using OperationScope scope = NewScope(temp);
        using var extra = new CancellationTokenSource();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await AtomicFileWriter.WriteAsync(
                scope,
                target,
                async (stream, token) =>
                {
                    await stream.WriteAsync(s_replacement, token);
                    await extra.CancelAsync();
                    token.ThrowIfCancellationRequested();
                },
                extra.Token));

        CollectionAssert.AreEqual(s_original, File.ReadAllBytes(target));
        Assert.AreEqual("deck.pptx", string.Join("|", FileNames(temp)));
    }
}
