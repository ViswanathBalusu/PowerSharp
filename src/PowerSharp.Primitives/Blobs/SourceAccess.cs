// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// How a presentation holds on to the file or stream that it was loaded from (spec 01 section 6.5, spec 05 section 3.6,
/// FR-ARC-041, FR-DIA-290). <c>LoadOptions.SourceAccess</c> selects it; <see cref="PackageSource"/> carries it out.
/// </summary>
/// <remarks>
/// <para>
/// The value decides when the original is released, which matters because a blob that is a range of the source package
/// (<see cref="BlobBackingKind.PackageRange"/>) reads its bytes from the source on demand, long after the load returned. It replaces
/// the locking behaviour of other libraries: <see cref="KeepOpen"/> is "keep locked", <see cref="CopyToTemp"/> and
/// <see cref="LoadIntoMemory"/> are "load and release".
/// </para>
/// <list type="table">
/// <listheader><term>Value</term><description>Path, seekable stream and non-seekable stream</description></listheader>
/// <item>
/// <term><see cref="KeepOpen"/></term>
/// <description>
/// A path is opened with <see cref="System.IO.FileShare.Read"/> and stays open until the source is disposed; a seekable stream is read
/// lazily and the caller must keep it open, unmodified and unused by others until then (the library never disposes it); a
/// non-seekable stream cannot be read lazily and is spooled like <see cref="CopyToTemp"/> (PS0551).
/// </description>
/// </item>
/// <item>
/// <term><see cref="CopyToTemp"/></term>
/// <description>
/// The content is copied to a temporary file of the blob store (PS0550) and the original is released before the call returns, so the
/// caller may delete the file or dispose the stream at once.
/// </description>
/// </item>
/// <item>
/// <term><see cref="LoadIntoMemory"/></term>
/// <description>
/// The content is read into memory within <see cref="BlobStoreOptions.MaxInMemoryBytes"/> and the original is released before the
/// call returns; content that does not fit fails with <c>ResourceLimitExceededException</c>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public enum SourceAccess
{
    /// <summary>
    /// The default. The file or stream stays open and is read on demand until the presentation is disposed; the original must not be
    /// moved, deleted or modified meanwhile. A non-seekable stream is spooled as for <see cref="CopyToTemp"/>.
    /// </summary>
    KeepOpen = 0,

    /// <summary>
    /// The source is copied to a temporary file at once and the original is released before the call returns. The temporary file is
    /// deleted when the presentation is disposed. It needs <see cref="BlobStoreOptions.AllowTemporaryFiles"/>.
    /// </summary>
    CopyToTemp = 1,

    /// <summary>
    /// The source is read into memory, within <see cref="BlobStoreOptions.MaxInMemoryBytes"/>, and the original is released before the
    /// call returns. The bytes count against the memory budget of the blob store until the presentation is disposed.
    /// </summary>
    LoadIntoMemory = 2,
}
