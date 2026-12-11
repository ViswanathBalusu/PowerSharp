// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Backends;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A backend for tests that accepts every call and draws nothing: it declares every capability by default, so the planner leaves pages
/// unchanged, and it only counts what it receives (spec 03 section 5, FR-DLS-078, T03.08.07).
/// </summary>
/// <remarks>
/// Use it where a test needs a backend to satisfy an API but does not look at what was drawn, for example to time the planner or to drive
/// a runner. <see cref="RecordingBackend"/> records the calls in full. The class is not thread-safe.
/// </remarks>
public sealed class NullBackend : IDisplayListBackend
{
    /// <summary>Creates a null backend.</summary>
    /// <param name="capabilities">The capabilities to declare, or <see langword="null"/> for <see cref="RecordingBackend.AllCapabilities"/>.</param>
    public NullBackend(BackendCapabilities? capabilities = null)
    {
        Capabilities = capabilities ?? RecordingBackend.AllCapabilities;
    }

    /// <summary>Gets the capabilities that the backend declares.</summary>
    public BackendCapabilities Capabilities { get; }

    /// <summary>Gets the number of documents that were begun.</summary>
    public int DocumentCount { get; private set; }

    /// <summary>Gets the number of documents that were ended.</summary>
    public int EndedDocumentCount { get; private set; }

    /// <summary>Gets the number of pages that were received.</summary>
    public int PageCount { get; private set; }

    /// <summary>Gets the total number of commands of the pages that were received.</summary>
    public long CommandCount { get; private set; }

    /// <inheritdoc />
    public void BeginDocument(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        DocumentCount++;
    }

    /// <inheritdoc />
    public void RenderPage(DisplayList page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        ct.ThrowIfCancellationRequested();
        PageCount++;
        CommandCount += page.CommandCount;
    }

    /// <inheritdoc />
    public void EndDocument()
    {
        EndedDocumentCount++;
    }
}
