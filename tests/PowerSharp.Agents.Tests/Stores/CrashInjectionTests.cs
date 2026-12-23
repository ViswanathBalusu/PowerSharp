// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.Stores.FileSystem;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Stores;

/// <summary>
/// Ends the process, as far as the stores can tell, at every operation on a file: from then on every operation fails, so that no clean-up runs either. After a new
/// start the stores have to be in the state before or after the change.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-026")]
public sealed class CrashInjectionTests
{
    private const string Workspace = "w_00000000000000000000000000000001";
    private const string Other = "w_00000000000000000000000000000002";
    private const string Upload = "u_00000000000000000000000000000003";
    private const string NewUpload = "u_00000000000000000000000000000004";

    [TestMethod]
    public async Task Create_StoppedAnywhere_IsThereOrNot()
    {
        await RunAsync(
            stores => stores.Workspaces.CreateAsync(TestHost.Ann, Record(Other, "New"), Write("new"), default),
            async stores =>
            {
                bool isThere = (await stores.Workspaces.ListAsync(TestHost.Ann, default)).Contains(Other);
                Assert.AreEqual(isThere ? "New" : null, (await stores.Workspaces.GetAsync(TestHost.Ann, Other, default))?.Title);
                Assert.AreEqual(isThere ? "new" : null, await TextAsync(await stores.Workspaces.OpenDeckAsync(TestHost.Ann, Other, default)));
                return isThere;
            });
    }

    [TestMethod]
    public async Task Update_StoppedAnywhere_HasTheOldOrTheNewDeck()
    {
        await RunAsync(
            async stores => Assert.IsTrue(await stores.Workspaces.UpdateAsync(TestHost.Ann, Record(Workspace, "New"), Write("new"), default)),
            async stores =>
            {
                string? deck = await TextAsync(await stores.Workspaces.OpenDeckAsync(TestHost.Ann, Workspace, default));
                string title = (await stores.Workspaces.GetAsync(TestHost.Ann, Workspace, default))!.Title;
                CollectionAssert.Contains((string[])["old Old", "new Old", "new New"], deck + " " + title);
                return title == "New";
            });
    }

    [TestMethod]
    public async Task Delete_StoppedAnywhere_IsWholeOrGone()
    {
        await RunAsync(
            async stores => Assert.IsTrue(await stores.Workspaces.DeleteAsync(TestHost.Ann, Workspace, default)),
            async stores =>
            {
                if (await stores.Workspaces.GetAsync(TestHost.Ann, Workspace, default) is null)
                {
                    Assert.IsEmpty(await stores.Workspaces.ListAsync(TestHost.Ann, default));
                    return true;
                }

                Assert.AreEqual("old", await TextAsync(await stores.Workspaces.OpenDeckAsync(TestHost.Ann, Workspace, default)));
                Assert.AreEqual(1, (await stores.Threads.GetAsync(TestHost.Ann, Workspace, "thread", default))!.Messages.Count);
                Assert.AreEqual("old", await TextAsync(await stores.Artifacts.OpenAsync(TestHost.Ann, Workspace, Upload, default)));
                return false;
            });
    }

    [TestMethod]
    public async Task SaveThread_StoppedAnywhere_HasTheOldOrTheNewMessages()
    {
        await RunAsync(
            stores => stores.Threads.SaveAsync(TestHost.Ann, Thread(2), default),
            async stores =>
            {
                AgentThread thread = (await stores.Threads.GetAsync(TestHost.Ann, Workspace, "thread", default))!;
                Assert.HasCount(thread.Info.MessageCount, thread.Messages);
                return thread.Messages.Count == 2;
            });
    }

    [TestMethod]
    public async Task CreateFile_StoppedAnywhere_IsThereOrNot()
    {
        await RunAsync(
            async stores => _ = await stores.Artifacts.CreateAsync(TestHost.Ann, Workspace, File(NewUpload), Write("new"), default),
            async stores =>
            {
                StoredFile? file = await stores.Artifacts.GetAsync(TestHost.Ann, Workspace, NewUpload, default);
                Assert.AreEqual(file is null ? null : "new", await TextAsync(await stores.Artifacts.OpenAsync(TestHost.Ann, Workspace, NewUpload, default)));
                Assert.HasCount(file is null ? 1 : 2, await stores.Artifacts.ListAsync(TestHost.Ann, Workspace, StoredFileKind.Upload, default));
                return file is not null;
            });
    }

    [TestMethod]
    public async Task DeleteFile_StoppedAnywhere_IsWholeOrGone()
    {
        await RunAsync(
            async stores => Assert.IsTrue(await stores.Artifacts.DeleteAsync(TestHost.Ann, Workspace, Upload, default)),
            async stores =>
            {
                StoredFile? file = await stores.Artifacts.GetAsync(TestHost.Ann, Workspace, Upload, default);
                Assert.AreEqual(file is null ? null : "old", await TextAsync(await stores.Artifacts.OpenAsync(TestHost.Ann, Workspace, Upload, default)));
                return file is null;
            });
    }

    // Checks the state after a stop at the first, the second and each further operation, until the change gets to its end.
    private static async Task RunAsync(Func<FileSystemStores, ValueTask> change, Func<FileSystemStores, Task<bool>> isChanged)
    {
        int stops = 0;
        while (true)
        {
            using var directory = new TestTempDirectory();
            string root = directory.GetPath("root");
            using (var stores = FileSystemStores.Open(root))
            {
                await stores.Workspaces.CreateAsync(TestHost.Ann, Record(Workspace, "Old"), Write("old"), default);
                await stores.Threads.SaveAsync(TestHost.Ann, Thread(1), default);
                _ = await stores.Artifacts.CreateAsync(TestHost.Ann, Workspace, File(Upload), Write("old"), default);
            }

            var files = new StoppingFiles();
            bool isStopped = false;
            using (var stores = FileSystemStores.Open(root, files))
            {
                files.StopAt(stops + 1);
                try
                {
                    await change(stores);
                }
                catch (StopException)
                {
                    isStopped = true;
                }
            }

            using (var stores = FileSystemStores.Open(root))
            {
                bool changed = await isChanged(stores);
                Assert.IsTrue(isStopped || changed);
                string[] leftovers =
                [
                    .. Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
                        .Where(path => path.EndsWith(".tmp", StringComparison.Ordinal) || path.EndsWith(".new", StringComparison.Ordinal) || path.EndsWith(".deleted", StringComparison.Ordinal)),
                ];
                Assert.IsEmpty(leftovers);

                // The next change works as if nothing had happened.
                await stores.Workspaces.CreateAsync(TestHost.Ann, Record("w_0000000000000000000000000000000f", "Next"), Write("next"), default);
            }

            if (!isStopped)
            {
                Assert.IsGreaterThan(1, stops);
                return;
            }

            stops++;
        }
    }

    private static WorkspaceRecord Record(string id, string title)
    {
        return new WorkspaceRecord(id, title, default, default, 1);
    }

    private static StoredFile File(string id)
    {
        return new StoredFile(id, StoredFileKind.Upload, "name", "text/plain", default);
    }

    private static AgentThread Thread(int messages)
    {
        return new AgentThread(
            new ThreadInfo("thread", Workspace, default, default, messages),
            [.. Enumerable.Range(0, messages).Select(index => new UserMessage("m" + index, default, null, "Text", []))]);
    }

    private static Func<Stream, CancellationToken, ValueTask> Write(string text)
    {
        return (stream, token) => stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text), token);
    }

    private static async Task<string?> TextAsync(Stream? stream)
    {
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private sealed class StopException : Exception;

    private sealed class StoppingFiles : IStoreFiles
    {
        private readonly StoreFiles _files = StoreFiles.Instance;
        private readonly HashSet<string> _unflushed = [];
        private int _left = int.MaxValue;

        internal void StopAt(int operation)
        {
            _left = operation;
        }

        public bool FileExists(string path)
        {
            ThrowIfStopped();
            return _files.FileExists(path);
        }

        public bool DirectoryExists(string path)
        {
            ThrowIfStopped();
            return _files.DirectoryExists(path);
        }

        public void CreateDirectory(string path)
        {
            Step();
            _files.CreateDirectory(path);
        }

        public Stream CreateFile(string path)
        {
            Step();
            _ = _unflushed.Add(path);
            return new StoppingStream(this, path, _files.CreateFile(path));
        }

        public void FlushToDisk(Stream file)
        {
            Step();
            var stream = (StoppingStream)file;
            _files.FlushToDisk(stream.Inner);
            _ = _unflushed.Remove(stream.Path);
        }

        public Stream OpenRead(string path)
        {
            ThrowIfStopped();
            return _files.OpenRead(path);
        }

        public void MoveFile(string source, string target)
        {
            Step();
            Assert.DoesNotContain(source, _unflushed, "A file has to be on the disk before it takes the name of another.");
            _files.MoveFile(source, target);
        }

        public void MoveDirectory(string source, string target)
        {
            Step();
            Assert.IsFalse(_unflushed.Any(path => path.StartsWith(source, StringComparison.Ordinal)), "What is in a directory has to be on the disk before it is seen.");
            _files.MoveDirectory(source, target);
        }

        public void DeleteFile(string path)
        {
            Step();
            _files.DeleteFile(path);
        }

        public void DeleteDirectory(string path)
        {
            // A process can end when some of the files are gone.
            if (_left == 1 && Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).FirstOrDefault() is { } first)
            {
                _files.DeleteFile(first);
            }

            Step();
            _files.DeleteDirectory(path);
        }

        public IReadOnlyList<string> ListDirectories(string path)
        {
            ThrowIfStopped();
            return _files.ListDirectories(path);
        }

        public IReadOnlyList<string> ListFiles(string path)
        {
            ThrowIfStopped();
            return _files.ListFiles(path);
        }

        private void ThrowIfStopped()
        {
            if (_left <= 0)
            {
                throw new StopException();
            }
        }

        private void Step()
        {
            _left--;
            ThrowIfStopped();
        }

        private sealed class StoppingStream(StoppingFiles owner, string path, Stream inner) : ForwardWriteStream
        {
            internal string Path { get; } = path;

            internal Stream Inner { get; } = inner;

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                // Half of a write can get to the file.
                if (owner._left == 1)
                {
                    Inner.Write(buffer[..(buffer.Length / 2)]);
                }

                owner.Step();
                Inner.Write(buffer);
            }

            protected override void Dispose(bool disposing)
            {
                Inner.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
