// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// Drives a backend through one document: <see cref="IDisplayListBackend.BeginDocument"/>, then every page planned for the
/// backend's capabilities and rendered in order, then <see cref="IDisplayListBackend.EndDocument"/> (spec 03 section 5, FR-DLS-072,
/// T03.08.01).
/// </summary>
/// <remarks>
/// <para>
/// Pages are pulled from the sequence one at a time, so a lazy sequence builds each page only when the runner needs it and a page
/// is not kept after its <see cref="IDisplayListBackend.RenderPage"/> call returns. Cancellation is checked before the document is
/// begun and before every page, so a canceled run stops between pages; the backend itself honours the token between commands.
/// </para>
/// <para>
/// <see cref="IDisplayListBackend.EndDocument"/> is called only after every page rendered successfully. When a page fails or the run is
/// canceled the exception propagates unchanged, <see cref="IDisplayListBackend.EndDocument"/> is not called, and the backend must
/// treat the document as abandoned.
/// </para>
/// </remarks>
public static class BackendRunner
{
    /// <summary>Renders pages to a backend with a document description made from the pages.</summary>
    /// <param name="backend">The backend to drive.</param>
    /// <param name="pages">The pages in page order; the sequence is enumerated once.</param>
    /// <param name="plannerOptions">The planner settings, or <see langword="null"/> for <see cref="PlannerOptions.Default"/>.</param>
    /// <param name="ct">The token that stops the run between pages and is passed to the backend for every page.</param>
    /// <remarks>
    /// The <see cref="DocumentInfo"/> that the backend receives has no metadata; its <see cref="DocumentInfo.PageCountHint"/> is the page
    /// count when the sequence knows it without being enumerated. Use the overload with a <see cref="DocumentInfo"/> to pass more.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="backend"/> or <paramref name="pages"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A page of the sequence is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled before the document began or between two pages.</exception>
    public static void Render(IDisplayListBackend backend, IEnumerable<DisplayList> pages, PlannerOptions? plannerOptions, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pages);
        int? hint = pages.TryGetNonEnumeratedCount(out int count) ? count : null;
        Render(backend, new DocumentInfo(pageCountHint: hint), pages, plannerOptions, ct);
    }

    /// <summary>Renders pages to a backend.</summary>
    /// <param name="backend">The backend to drive.</param>
    /// <param name="info">The description passed to <see cref="IDisplayListBackend.BeginDocument"/>.</param>
    /// <param name="pages">The pages in page order; the sequence is enumerated once.</param>
    /// <param name="plannerOptions">The planner settings, or <see langword="null"/> for <see cref="PlannerOptions.Default"/>.</param>
    /// <param name="ct">The token that stops the run between pages and is passed to the backend for every page.</param>
    /// <exception cref="ArgumentNullException"><paramref name="backend"/>, <paramref name="info"/> or <paramref name="pages"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A page of the sequence is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled before the document began or between two pages.</exception>
    public static void Render(IDisplayListBackend backend, DocumentInfo info, IEnumerable<DisplayList> pages, PlannerOptions? plannerOptions = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(pages);
        PlannerOptions options = plannerOptions ?? PlannerOptions.Default;
        if (options.BackendName is null)
        {
            // The name that tags the fallbacks of the planner (FR-DLS-077).
            options = options with { BackendName = backend.GetType().Name };
        }

        ct.ThrowIfCancellationRequested();
        backend.BeginDocument(info);
        BackendCapabilities capabilities = backend.Capabilities;

        int index = 0;
        foreach (DisplayList page in pages)
        {
            ct.ThrowIfCancellationRequested();
            if (page is null)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Page {index} of the sequence is null."),
                    nameof(pages));
            }

            backend.RenderPage(Plan(page, capabilities, options), ct);
            index++;
        }

        backend.EndDocument();
    }

    // The shared fallback planner (FR-DLS-073): the analysis (T03.08.02) finds what the backend cannot draw, and the rewriter (T03.08.03)
    // applies the plan with the options; a page that the backend can draw as it is reaches it as the same instance.
    private static DisplayList Plan(DisplayList page, BackendCapabilities capabilities, PlannerOptions options)
    {
        return FallbackRewriter.Rewrite(FallbackPlanner.Plan(page, capabilities), options);
    }
}
