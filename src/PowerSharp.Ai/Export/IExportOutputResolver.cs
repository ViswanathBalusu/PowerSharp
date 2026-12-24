// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Ai.Export;

/// <summary>Finds the place that an export may write to (spec 27 section 12.7, FR-PDF-484, FR-AIS-106): the sandbox of an MCP server, the artifacts of a workspace.</summary>
public interface IExportOutputResolver
{
    /// <summary>Finds the place of an output. Nothing is written or created yet, because a dry run asks too.</summary>
    /// <param name="target">The target of the request. It comes from a model, so it is only a name to check.</param>
    /// <param name="overwrite">Whether the request allows that something which exists is replaced.</param>
    /// <param name="ct">The token that cancels the call.</param>
    /// <returns>The place, or <see langword="null"/> when the host refuses the target (<c>PSA2704</c>).</returns>
    ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct);
}

/// <summary>
/// The place of one output. The exporter opens it at most once, writes the whole file, and then commits it; when it is disposed without a commit, nothing is there and what was
/// there before is unchanged.
/// </summary>
[ModelHierarchy]
public abstract class ExportOutputTarget : IAsyncDisposable
{
    /// <summary>Gets the address under which a client reads the output, or <see langword="null"/> when it has none.</summary>
    public virtual Uri? Link => null;

    /// <summary>Gets a value indicating whether the output replaces something that exists.</summary>
    public virtual bool Replaces => false;

    /// <summary>Opens the place for writing, out of sight until the commit.</summary>
    /// <param name="mediaType">The media type of the file.</param>
    /// <param name="ct">The token that cancels the call.</param>
    /// <returns>A stream that can be written, read and sought. It belongs to the target, which closes it.</returns>
    public abstract ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct);

    /// <summary>Puts the complete file in its place.</summary>
    /// <param name="ct">The token that cancels the call.</param>
    /// <returns>A task that completes when it is there.</returns>
    public abstract ValueTask CommitAsync(CancellationToken ct);

    /// <summary>Releases the target, and deletes what was written when it was not committed.</summary>
    /// <returns>A task that completes when it is done.</returns>
    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
