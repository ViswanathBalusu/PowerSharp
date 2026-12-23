// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Counts and hashes what is written to another stream, which stays open.</summary>
internal sealed class HashingStream(Stream target) : ForwardWriteStream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _size;

    /// <summary>Gives the file its size and its hash.</summary>
    internal StoredFile Complete(StoredFile file)
    {
        return file with { Size = _size, Sha256 = Convert.ToHexStringLower(_hash.GetCurrentHash()) };
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        target.Write(buffer);
        Add(buffer);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await target.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        Add(buffer.Span);
    }

    public override void Flush()
    {
        target.Flush();
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return target.FlushAsync(cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hash.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Add(ReadOnlySpan<byte> buffer)
    {
        _hash.AppendData(buffer);
        _size += buffer.Length;
    }
}
