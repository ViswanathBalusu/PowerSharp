// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// How an API that adds media from a caller's stream treats that stream (spec 05 section 3.6, FR-DIA-295, FR-DIA-296). It replaces the
/// "keep the stream locked or read it and release it" choice of other libraries.
/// </summary>
/// <remarks>
/// <para>
/// The choice matters because a blob that reads from the caller's stream does so on demand, long after the adding method returned (for
/// example when the presentation is saved). The library never disposes a stream of the caller, whichever value is used.
/// </para>
/// <list type="table">
/// <listheader><term>Value</term><description>What happens to the stream</description></listheader>
/// <item>
/// <term><see cref="CopyAndRelease"/></term>
/// <description>
/// The stream is read from its current position to its end into the blob store before the adding method returns, in memory or in a
/// temporary file as the store's policy says. The caller may dispose or reuse the stream at once. It can be non-seekable.
/// </description>
/// </item>
/// <item>
/// <term><see cref="KeepOpen"/></term>
/// <description>
/// The stream must be seekable (a non-seekable stream is refused with <see cref="System.ArgumentException"/>). The blob reads from it
/// lazily, so the caller keeps it open, unmodified and unused by others until the presentation is disposed; if its length changed
/// when the blob is next read, that read fails with PS0553 instead of delivering mixed content.
/// </description>
/// </item>
/// </list>
/// </remarks>
public enum StreamAccess
{
    /// <summary>
    /// The default. The stream is read fully into the blob store before the adding method returns, and the caller may dispose it
    /// afterwards.
    /// </summary>
    CopyAndRelease = 0,

    /// <summary>
    /// The blob reads lazily from the caller's seekable stream, which must stay open and unchanged until the presentation is disposed.
    /// </summary>
    KeepOpen = 1,
}
