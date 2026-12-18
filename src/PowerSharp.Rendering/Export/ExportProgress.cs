// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Export;

/// <summary>
/// One progress report of an export (spec 27 section 3.3, FR-PDF-432): how many pages are done in a phase of the run.
/// </summary>
/// <remarks>
/// An exporter reports each page once for the <see cref="ScenePhase"/> phase and once for the <see cref="WritePhase"/> phase, and
/// <see cref="FontsPhase"/> and <see cref="FinishPhase"/> once each, so a receiver can show the position in a phase as
/// <see cref="PagesDone"/> of <see cref="PageCount"/>. The phase names are those constants; they are plain strings so that an exporter
/// of another format can report a phase of its own.
/// </remarks>
/// <param name="PagesDone">The number of pages that have completed the phase, from 0 to <paramref name="PageCount"/>.</param>
/// <param name="PageCount">The number of pages the export produces.</param>
/// <param name="Phase">The phase: one of <see cref="ScenePhase"/>, <see cref="WritePhase"/>, <see cref="FontsPhase"/> and <see cref="FinishPhase"/>.</param>
public readonly record struct ExportProgress(int PagesDone, int PageCount, string Phase)
{
    /// <summary>The phase in which the scene of a page is built: <c>scene</c>.</summary>
    public const string ScenePhase = "scene";

    /// <summary>The phase in which a page is written to the output: <c>write</c>.</summary>
    public const string WritePhase = "write";

    /// <summary>The phase in which the fonts of the document are subset and written: <c>fonts</c>.</summary>
    public const string FontsPhase = "fonts";

    /// <summary>The phase in which the end of the document is written: <c>finish</c>.</summary>
    public const string FinishPhase = "finish";
}
