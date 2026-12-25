// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Benchmarks.Packaging;

/// <summary>
/// T06.14.03: the opening of a compound file of 1 GB from disk (under 50 ms, NFR-PKG-006). The file is written once to a temporary folder,
/// which the benchmark deletes, so it needs 1 GB of free space.
/// </summary>
internal static class CfbBenchmarks
{
    private const long StreamBytes = 1L << 30;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("pkg.cfb.open.1GB", "packaging", static () => new Holder(), static holder => holder.Open(), "NFR-PKG-006");
    }

    private sealed class Holder : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("powersharp-bench-");
        private readonly string _path;

        public Holder()
        {
            _path = Path.Combine(_folder.FullName, "large.cfb");
            using var compound = CompoundFile.Create(CfbVersion.V4);
            compound.Root.AddStream("large").SetContent(new Zeros());
            using FileStream output = File.Create(_path);
            using OperationScope scope = ZipBenchmarks.Scope();
            compound.Save(output, new CfbWriteOptions(), scope);
        }

        public void Open()
        {
            using OperationScope scope = ZipBenchmarks.Scope();
            using FileStream file = File.OpenRead(_path);
            using var compound = CompoundFile.Open(file, scope);
        }

        public void Dispose()
        {
            _folder.Delete(recursive: true);
        }
    }

    private sealed class Zeros : IBlobSource
    {
        public long Length => StreamBytes;

        public Stream OpenRead()
        {
            return new ZeroStream();
        }
    }

    private sealed class ZeroStream : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => StreamBytes;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = (int)Math.Min(count, StreamBytes - _position);
            buffer.AsSpan(offset, read).Clear();
            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
