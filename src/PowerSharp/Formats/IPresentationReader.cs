// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Formats;

/// <summary>
/// Reads a presentation from a stream in one or more native document formats (spec 01 section 5, IR-ARC-007).
/// </summary>
/// <remarks>
/// <para>
/// Every reader implements this narrow interface so that the entry points, the conversion layer and tests can drive
/// them uniformly. Readers are listed in a static table of the core assembly; they are never discovered by
/// reflection. Format detection and the choice of reader are done by the caller: a reader receives a resolved
/// format and loads it.
/// </para>
/// <para>
/// A reader holds no state between calls and is safe to call from several threads at the same time. It does not
/// close the stream it is given.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IPresentationReader
{
    /// <summary>
    /// Gets the formats this reader can read, for example <c>Ppt</c>, <c>Pps</c> and <c>Pot</c> for the binary
    /// reader. The list never contains <see cref="DocumentFormat.Unknown"/> and does not change.
    /// </summary>
    IReadOnlyList<DocumentFormat> Formats { get; }

    /// <summary>Reads a presentation from <paramref name="stream"/>.</summary>
    /// <param name="stream">The readable stream that holds the document, positioned at its start. The reader does not close it.</param>
    /// <param name="format">The format of the document: one of <see cref="Formats"/>, never <see cref="DocumentFormat.Unknown"/>.</param>
    /// <param name="options">The load options. The caller has already replaced a missing value by the default options.</param>
    /// <returns>The loaded presentation.</returns>
    /// <exception cref="ArgumentException"><paramref name="format"/> is not one of <see cref="Formats"/>.</exception>
    Presentation Read(Stream stream, DocumentFormat format, LoadOptions options);

    /// <summary>Reads a presentation from <paramref name="stream"/> asynchronously.</summary>
    /// <param name="stream">The readable stream that holds the document, positioned at its start. The reader does not close it.</param>
    /// <param name="format">The format of the document: one of <see cref="Formats"/>, never <see cref="DocumentFormat.Unknown"/>.</param>
    /// <param name="options">The load options. The caller has already replaced a missing value by the default options.</param>
    /// <param name="cancellationToken">A token that cancels the read.</param>
    /// <returns>A task that completes with the loaded presentation.</returns>
    /// <exception cref="ArgumentException"><paramref name="format"/> is not one of <see cref="Formats"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken);
}
