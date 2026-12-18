// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>
/// An entry of the project's compound file that chapter 33 does not map, kept as it was read so that the writer can re-emit it
/// verbatim with its name (FR-VBA-005, SR-VBA-009).
/// </summary>
/// <remarks>
/// <see cref="Entry"/> is the entry of the opened compound file: a stream reads its bytes lazily from the project source, and a
/// storage keeps its whole subtree with the class identifier, state bits and times of every entry. It is valid until the
/// <see cref="VbaProjectStorage"/> that holds it is disposed.
/// </remarks>
/// <param name="ParentPath">The storage that holds the entry: empty for the root storage, <c>VBA</c> for the <c>VBA</c> storage.</param>
/// <param name="Entry">The preserved stream or storage.</param>
internal sealed record VbaPreservedEntry(string ParentPath, CfbEntry Entry)
{
    /// <summary>Gets the path of the entry from the root, with <c>/</c> between the names.</summary>
    internal string Path => ParentPath.Length == 0 ? Entry.Name : ParentPath + "/" + Entry.Name;
}

/// <summary>
/// The opened compound file of a VBA project and what the reader found in it, before the <c>dir</c> stream, the module streams and
/// the <c>PROJECT</c> streams are parsed by the later stories of S33.01 (FR-VBA-004, FR-VBA-005).
/// </summary>
/// <remarks>
/// <para>
/// The layout is that of [MS-OVBA] 2.2: a root storage with the <c>VBA</c> storage (the <c>dir</c> stream, the <c>_VBA_PROJECT</c>
/// stream and one stream per module, plus the <c>__SRP_n</c> performance-cache streams of the host), and the <c>PROJECT</c> and
/// <c>PROJECTwm</c> streams beside it. Everything else is unmapped and preserved in <see cref="PreservedEntries"/>: the
/// designer storages of <c>UserForm</c> modules, the <c>PROJECTlk</c> lock stream, the digital-signature streams
/// (<c>\u0005DigitalSignature</c>, <c>\u0005DigitalSignatureEx</c> and <c>\u0005DigitalSignatureExt</c>), host streams and
/// any storage inside <c>VBA</c>.
/// </para>
/// <para>
/// The streams inside <c>VBA</c> other than <c>dir</c> and <c>_VBA_PROJECT</c> are listed in <see cref="VbaStorageStreams"/> and are
/// not yet classified: only the <c>dir</c> stream names the module streams, so T33.01.04 claims the module streams from this list
/// and preserves the rest. Nothing here reads stream content.
/// </para>
/// <para>
/// The storage owns the compound file and the stream it was opened from; <see cref="Dispose"/> ends their use, after which the
/// entries can no longer be read.
/// </para>
/// </remarks>
internal sealed class VbaProjectStorage : IDisposable
{
    /// <summary>The name of the storage that holds the <c>dir</c>, <c>_VBA_PROJECT</c> and module streams.</summary>
    internal const string VbaStorageName = "VBA";

    /// <summary>The name of the compressed project-information stream inside <c>VBA</c>.</summary>
    internal const string DirStreamName = "dir";

    /// <summary>The name of the version-header and performance-cache stream inside <c>VBA</c>.</summary>
    internal const string VbaProjectStreamName = "_VBA_PROJECT";

    /// <summary>The name of the text stream that describes modules and protection at the root.</summary>
    internal const string ProjectStreamName = "PROJECT";

    /// <summary>The name of the module name map stream at the root.</summary>
    internal const string ProjectWmStreamName = "PROJECTwm";

    private readonly Stream _source;

    internal VbaProjectStorage(
        CompoundFile file,
        Stream source,
        CfbStorage vbaStorage,
        CfbStreamEntry dirStream,
        CfbStreamEntry? vbaProjectStream,
        CfbStreamEntry? projectStream,
        CfbStreamEntry? projectWmStream,
        IReadOnlyList<CfbStreamEntry> vbaStorageStreams,
        IReadOnlyList<VbaPreservedEntry> preservedEntries)
    {
        File = file;
        _source = source;
        VbaStorage = vbaStorage;
        DirStream = dirStream;
        VbaProjectStream = vbaProjectStream;
        ProjectStream = projectStream;
        ProjectWmStream = projectWmStream;
        VbaStorageStreams = vbaStorageStreams;
        PreservedEntries = preservedEntries;
    }

    /// <summary>Gets the opened compound file.</summary>
    internal CompoundFile File { get; }

    /// <summary>Gets the <c>VBA</c> storage.</summary>
    internal CfbStorage VbaStorage { get; }

    /// <summary>Gets the <c>VBA/dir</c> stream, the compressed project information.</summary>
    internal CfbStreamEntry DirStream { get; }

    /// <summary>Gets the <c>VBA/_VBA_PROJECT</c> stream, or <see langword="null"/> when the project has none.</summary>
    internal CfbStreamEntry? VbaProjectStream { get; }

    /// <summary>Gets the <c>PROJECT</c> stream, or <see langword="null"/> when the project has none.</summary>
    internal CfbStreamEntry? ProjectStream { get; }

    /// <summary>Gets the <c>PROJECTwm</c> stream, or <see langword="null"/> when the project has none.</summary>
    internal CfbStreamEntry? ProjectWmStream { get; }

    /// <summary>Gets the streams of the <c>VBA</c> storage other than <c>dir</c> and <c>_VBA_PROJECT</c>: the module streams and the host's cache streams, in name order.</summary>
    internal IReadOnlyList<CfbStreamEntry> VbaStorageStreams { get; }

    /// <summary>Gets the entries that chapter 33 does not map, in the order of their storage's entries: the root's first, then those of <c>VBA</c>.</summary>
    internal IReadOnlyList<VbaPreservedEntry> PreservedEntries { get; }

    /// <summary>
    /// Reads the bytes of the whole compound file as they were stored, for the verbatim copy of an unchanged project (FR-VBA-086). The
    /// compound file reads from absolute positions, so the position of the stream is restored afterwards.
    /// </summary>
    /// <param name="scope">The operation scope, for the limit on the size of a project and for cancellation.</param>
    /// <returns>A new array with the bytes.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The file is larger than <see cref="VbaProjectLoader.MaxProjectBytes"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The storage was disposed.</exception>
    internal byte[] ReadAllBytes(OperationScope scope)
    {
        scope.Cancellation.ThrowIfCancellationRequested();
        long length = _source.Length;
        if (length > VbaProjectLoader.MaxProjectBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(VbaProjectLoader.ProjectBytesLimitName), VbaProjectLoader.MaxProjectBytes, length);
        }

        long position = _source.Position;
        try
        {
            _source.Position = 0;
            byte[] bytes = new byte[(int)length];
            _source.ReadExactly(bytes);
            return bytes;
        }
        finally
        {
            _source.Position = position;
        }
    }

    /// <summary>Ends the use of the compound file and of the stream it was read from.</summary>
    public void Dispose()
    {
        File.Dispose();
        _source.Dispose();
    }
}
