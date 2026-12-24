// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Agents.Stores.FileSystem;

namespace PowerSharp.Agents.Tests.Stores;

/// <summary>The process has ended here, as far as the stores can tell.</summary>
internal sealed class StopException : Exception;

/// <summary>Files that stop to work at a chosen operation, as if the process had ended there. A host writes from more than one thread.</summary>
internal sealed class StoppingFiles : IStoreFiles
{
    private readonly StoreFiles _files = StoreFiles.Instance;
    private readonly ConcurrentDictionary<string, bool> _unflushed = [];
    private int _left = int.MaxValue;
    private int _steps;

    /// <summary>Gets how many operations there were that change something.</summary>
    internal int Steps => Volatile.Read(ref _steps);

    /// <summary>Chooses the operation that fails, counted from now, and all after it.</summary>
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
        _unflushed[path] = true;
        return new StoppingStream(this, path, _files.CreateFile(path));
    }

    public void FlushToDisk(Stream file)
    {
        Step();
        var stream = (StoppingStream)file;
        _files.FlushToDisk(stream.Inner);
        _ = _unflushed.TryRemove(stream.Path, out _);
    }

    public Stream OpenRead(string path)
    {
        ThrowIfStopped();
        return _files.OpenRead(path);
    }

    public void MoveFile(string source, string target)
    {
        Step();
        Assert.IsFalse(_unflushed.ContainsKey(source), "A file has to be on the disk before it takes the name of another.");
        _files.MoveFile(source, target);
    }

    public void MoveDirectory(string source, string target)
    {
        Step();
        Assert.IsFalse(_unflushed.Keys.Any(path => path.StartsWith(source, StringComparison.Ordinal)), "What is in a directory has to be on the disk before it is seen.");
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
        if (Volatile.Read(ref _left) <= 0)
        {
            throw new StopException();
        }
    }

    private void Step()
    {
        _ = Interlocked.Increment(ref _steps);
        _ = Interlocked.Decrement(ref _left);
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
