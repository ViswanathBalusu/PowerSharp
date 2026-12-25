// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>How much of the operation log of a workspace is in the store.</summary>
/// <param name="TakenSequence">The number that the deck in memory gave its last entry that is stored, or 0. Not a count, because a redaction removes the entries in memory (FR-ENH-263).</param>
/// <param name="LastSequence">The number of the last stored entry, or 0.</param>
/// <param name="Bytes">The size of the stored log.</param>
internal sealed record StoredLog(long TakenSequence, long LastSequence, long Bytes);

/// <summary>
/// Turns the operation log of the decks of workspaces on and keeps it in the store (FR-AGT-054). The actor of an entry is the origin tag of the change, which also names the run
/// and the question in which a person has allowed it (FR-AGT-141).
/// </summary>
/// <remarks>
/// The log of a deck begins anew when the deck is loaded. The numbers of the stored entries go on, so that an entry can be named and a gap be seen; the versions of an entry are
/// those of the deck in the life that it was made in.
/// </remarks>
internal sealed class OperationLogBinding(IWorkspaceStore store, long maxBytes)
{
    private const int BufferSize = 64 * 1024;

    // A batch that says nothing about where it comes from is one of the host itself, as in the change feed.
    private static readonly OperationLogOptions s_options = new() { DefaultActor = OriginScope.System.ToTag() };

    internal static LoadOptions Enable(LoadOptions options)
    {
        return options with { EnableOperationLog = true, OperationLog = s_options };
    }

    internal static CreateOptions Enable(CreateOptions options)
    {
        return options with { EnableOperationLog = true, OperationLog = s_options };
    }

    /// <summary>Stores the entries that are not stored yet. The caller has the lock of the workspace alone.</summary>
    /// <exception cref="AgentHostException">The log could not be read or written. The stored log is as it was, and the entries are stored with the next save.</exception>
    internal async ValueTask SaveAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        Principal principal = workspace.Owner.Principal;
        long taken = workspace.Log?.TakenSequence ?? 0;
        OperationLogEntry[] entries = await workspace.Owner.Session.ReadAsync(
            workspace.Deck!.Handle, deck => deck.OperationLog.Where(entry => entry.Sequence > taken).ToArray(), cancellationToken).ConfigureAwait(false);
        if (entries.Length == 0)
        {
            return;
        }

        StoredLog stored = workspace.Log ??= await ReadAsync(principal, workspace.Id, cancellationToken).ConfigureAwait(false);
        long sequence = stored.LastSequence;
        byte[][] lines = [.. entries.Select(entry => ToLine(entry with { Sequence = ++sequence }))];
        long total = stored.Bytes + lines.Sum(static line => (long)line.Length);

        // The last entry stays, however large it is.
        var trimmer = new Trimmer(Math.Min(total - maxBytes, total - lines[^1].Length));
        bool isStored = await StoreCall.RunAsync(
            () => store.WriteLogAsync(
                principal,
                workspace.Id,
                async (target, token) =>
                {
                    if (stored.Bytes > 0)
                    {
                        await CopyAsync(principal, workspace.Id, target, trimmer, token).ConfigureAwait(false);
                    }

                    foreach (byte[] line in lines)
                    {
                        await target.WriteAsync(trimmer.Trim(line), token).ConfigureAwait(false);
                    }
                },
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (!isStored)
        {
            throw HostErrors.Store("The workspace is not in the store any more.");
        }

        workspace.Log = new StoredLog(entries[^1].Sequence, sequence, total - trimmer.Dropped);
    }

    private static byte[] ToLine(OperationLogEntry entry)
    {
        using var line = new MemoryStream();
        OperationLogJsonl.Write([entry], line);
        return line.ToArray();
    }

    // Finds out where the stored log ends. Only its last line has to be read as an entry.
    private async ValueTask<StoredLog> ReadAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return await StoreCall.RunAsync(
            async () =>
            {
                Stream? log = await store.OpenLogAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
                if (log is null)
                {
                    return new StoredLog(0, 0, 0);
                }

                using var last = new MemoryStream();
                long bytes = 0;
                bool isEnded = true;
                await using (log.ConfigureAwait(false))
                {
                    await ForEachBlockAsync(log, Read, cancellationToken).ConfigureAwait(false);
                }

                if (bytes == 0)
                {
                    return new StoredLog(0, 0, 0);
                }

                last.Position = 0;
                return isEnded ? new StoredLog(0, OperationLogJsonl.Read(last).Single().Sequence, bytes) : throw HostErrors.Store("The log of the changes is damaged.");

                ValueTask Read(ReadOnlyMemory<byte> block)
                {
                    bytes += block.Length;
                    while (!block.IsEmpty)
                    {
                        if (isEnded)
                        {
                            last.SetLength(0);
                        }

                        int end = block.Span.IndexOf((byte)'\n');
                        isEnded = end >= 0;
                        ReadOnlyMemory<byte> part = isEnded ? block[..(end + 1)] : block;
                        last.Write(part.Span);
                        block = block[part.Length..];
                    }

                    return ValueTask.CompletedTask;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask CopyAsync(Principal principal, string workspaceId, Stream target, Trimmer trimmer, CancellationToken cancellationToken)
    {
        Stream log = await store.OpenLogAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false) ?? throw HostErrors.Store("The log of the changes is gone.");
        await using (log.ConfigureAwait(false))
        {
            await ForEachBlockAsync(log, block => target.WriteAsync(trimmer.Trim(block), cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask ForEachBlockAsync(Stream source, Func<ReadOnlyMemory<byte>, ValueTask> use, CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            int count;
            while ((count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await use(buffer.AsMemory(0, count)).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Drops whole lines from the start until enough bytes are gone.</summary>
    /// <param name="excess">How many bytes are too many.</param>
    private sealed class Trimmer(long excess)
    {
        private bool _isInDroppedLine;

        internal long Dropped { get; private set; }

        internal ReadOnlyMemory<byte> Trim(ReadOnlyMemory<byte> block)
        {
            while (!block.IsEmpty && (_isInDroppedLine || Dropped < excess))
            {
                int end = block.Span.IndexOf((byte)'\n');
                int count = end < 0 ? block.Length : end + 1;
                _isInDroppedLine = end < 0;
                Dropped += count;
                block = block[count..];
            }

            return block;
        }
    }
}
