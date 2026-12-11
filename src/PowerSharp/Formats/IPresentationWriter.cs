// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Formats;

/// <summary>
/// Writes a presentation to a stream in one or more native document formats (spec 01 section 5, IR-ARC-007).
/// </summary>
/// <remarks>
/// <para>
/// Every writer implements this narrow interface so that the entry points, the conversion layer and tests can drive
/// them uniformly. Writers are listed in a static table of the core assembly; they are never discovered by
/// reflection. The caller has already chosen the format, for example from the file extension.
/// </para>
/// <para>
/// A writer holds no state between calls and does not change the presentation: saving leaves
/// <see cref="Presentation.Version"/> as it was. It does not close the stream it is given.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IPresentationWriter
{
    /// <summary>
    /// Gets the formats this writer can write, for example <c>Ppt</c>, <c>Pps</c> and <c>Pot</c> for the binary
    /// writer. The list never contains <see cref="DocumentFormat.Unknown"/> and does not change.
    /// </summary>
    IReadOnlyList<DocumentFormat> Formats { get; }

    /// <summary>Writes <paramref name="presentation"/> to <paramref name="stream"/>.</summary>
    /// <param name="presentation">The presentation to write.</param>
    /// <param name="stream">The writable stream that receives the document. The writer does not close it.</param>
    /// <param name="format">The format to write: one of <see cref="Formats"/>, never <see cref="DocumentFormat.Unknown"/>.</param>
    /// <param name="options">The save options. The caller has already replaced a missing value by the default options.</param>
    /// <exception cref="ArgumentException"><paramref name="format"/> is not one of <see cref="Formats"/>.</exception>
    void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options);

    /// <summary>Writes <paramref name="presentation"/> to <paramref name="stream"/> asynchronously.</summary>
    /// <param name="presentation">The presentation to write.</param>
    /// <param name="stream">The writable stream that receives the document. The writer does not close it.</param>
    /// <param name="format">The format to write: one of <see cref="Formats"/>, never <see cref="DocumentFormat.Unknown"/>.</param>
    /// <param name="options">The save options. The caller has already replaced a missing value by the default options.</param>
    /// <param name="cancellationToken">A token that cancels the write.</param>
    /// <returns>A task that completes when the document has been written.</returns>
    /// <exception cref="ArgumentException"><paramref name="format"/> is not one of <see cref="Formats"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken);
}
