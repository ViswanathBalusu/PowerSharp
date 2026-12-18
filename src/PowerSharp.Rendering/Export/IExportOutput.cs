// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// The destination of an export that writes several files, such as SVG resources, HTML, Markdown or XAML (spec 27 section 3.3, FR-PDF-008).
/// Single-stream exports (PDF, XPS, EMF) write to a <see cref="Stream"/> instead.
/// </summary>
/// <remarks>
/// <para>
/// A file is named by a relative path with forward slashes. Every implementation checks the path with <see cref="ExportPathValidator"/> before
/// it does anything else, so a path that is rooted, climbs out with <c>..</c>, or carries a backslash, a colon or a control character never
/// reaches the file system or the archive.
/// </para>
/// <para>
/// A path is written once. Creating a path that already exists fails with <see cref="IOException"/>, except in a
/// <see cref="DirectoryExportOutput"/> that was constructed with <c>overwrite: true</c>. The returned stream is write-only; disposing it ends
/// the file. An output is for one export at a time and is not thread-safe.
/// </para>
/// </remarks>
public interface IExportOutput
{
    /// <summary>Creates a file and returns the stream that takes its content.</summary>
    /// <param name="relativePath">The path of the file below the root of the output, with forward slashes, validated as <see cref="ExportPathValidator"/> says.</param>
    /// <param name="contentType">
    /// The media type of the content, for example <c>image/png</c>. An output may use it to decide how to store the file; it must not be
    /// <see langword="null"/>, and an empty string means that the type is not known.
    /// </param>
    /// <returns>A write-only stream; dispose it to end the file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relativePath"/> breaks the rules of <see cref="ExportPathValidator"/>.</exception>
    /// <exception cref="IOException">The file exists and may not be replaced, or the output refuses the path or cannot write it.</exception>
    Stream CreateFile(string relativePath, string contentType);

    /// <summary>Tells whether a file was created, or exists, at a path.</summary>
    /// <param name="relativePath">The path of the file below the root of the output, with forward slashes.</param>
    /// <returns><see langword="true"/> when something exists at the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relativePath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relativePath"/> breaks the rules of <see cref="ExportPathValidator"/>.</exception>
    bool Exists(string relativePath);
}
