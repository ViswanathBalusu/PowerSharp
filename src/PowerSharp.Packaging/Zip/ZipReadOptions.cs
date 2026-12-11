// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// When the reader rebuilds the entry list of an archive from its local file headers instead of reading the central directory (FR-PKG-082;
/// spec 06 sections 4.4 and 6.4). It is public so that <see cref="ZipPackageReader.Open(System.IO.Stream, PowerSharp.Primitives.Operations.OperationScope, ZipRecoveryMode)"/>
/// can offer recovery to the readers of other formats and to tests that cannot see internals (FR-TST-010).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ZipRecoveryMode
{
    /// <summary>
    /// Never: an archive whose end records or central directory are missing, cut off or inconsistent is rejected with
    /// <see cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException"/> and PS0610 (FR-PKG-030).
    /// </summary>
    Off,

    /// <summary>
    /// Only when reading the central directory failed with PS0610 (the default): the entry list is rebuilt from the local headers and PS0615 is
    /// reported. When the scan finds no entry either, the original PS0610 failure stands. Failures that are not damage of the structure, such as a
    /// split archive (PS0605) or an exceeded limit (PS0511), are never recovered.
    /// </summary>
    OnFailure,

    /// <summary>
    /// Always: the central directory is not read, and the entry list is rebuilt from the local headers whatever the archive looks like, with
    /// PS0615. When the scan finds no entry, the central directory is read as it is under <see cref="Off"/>.
    /// </summary>
    Always,
}

/// <summary>
/// The options of <see cref="ZipDirectory.Scan"/> (FR-PKG-010, FR-PKG-082; spec 06 section 3.2).
/// </summary>
internal sealed record ZipReadOptions
{
    /// <summary>Gets what the reader does with the CRC-32 of an entry that is read to its end; the default reports a mismatch (PS0606) and delivers the data.</summary>
    public CrcVerification VerifyCrc { get; init; } = CrcVerification.Report;

    /// <summary>Gets when the entry list is rebuilt from the local headers; the default is <see cref="ZipRecoveryMode.OnFailure"/>.</summary>
    public ZipRecoveryMode Recovery { get; init; } = ZipRecoveryMode.OnFailure;
}
