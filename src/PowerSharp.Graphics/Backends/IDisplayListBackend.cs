// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The contract between display lists and the formats that consume them: the managed rasterizer, the native core, PDF, XPS, SVG, EMF
/// and HTML (spec 03 section 5, FR-DLS-070, FR-DLS-072).
/// </summary>
/// <remarks>
/// <para>
/// A backend sees one document as the call sequence <see cref="BeginDocument"/>, <see cref="RenderPage"/> once per page in page order,
/// <see cref="EndDocument"/>; <see cref="BackendRunner"/> drives it. A backend that is asked to render a page without a started document,
/// or to begin a second document before ending the first, may throw <see cref="System.InvalidOperationException"/>.
/// </para>
/// <para>
/// The pages a backend receives have already been rewritten for its <see cref="Capabilities"/> (spec 03 section 5.2): it never gets a
/// construct whose flag it does not declare, and it implements no fallback itself. A backend must not retain a page after
/// <see cref="RenderPage"/> returns unless it documents a cache (FR-DLS-072).
/// </para>
/// <para>
/// <b>Associated content (FR-DLS-101).</b> A backend that declares <see cref="BackendCapabilities.StructureTags"/> receives the associated
/// content of a structure element with its <c>BeginTag</c> command: the <c>TagId</c> of the command indexes the tag table of the page
/// (<c>page.Resources.Tags</c>), and the <see cref="Tags.StructureTag"/> there lists its <see cref="Tags.StructureTag.AssociatedContent"/>
/// items in order, unchanged. PDF 2.0 writes each item as an associated file of the structure element and HTML inlines MathML; a backend
/// that does not support an item leaves it out without an error. A backend without <see cref="BackendCapabilities.StructureTags"/>
/// ignores associated content: the planner leaves the tags out of its pages (reported as PS0302), so there is none to ignore. The
/// contract is described in docs/rendering/backend-contract.md.
/// </para>
/// </remarks>
public interface IDisplayListBackend
{
    /// <summary>Gets the constructs the backend supports natively.</summary>
    /// <remarks>The value does not change while a document is being rendered.</remarks>
    BackendCapabilities Capabilities { get; }

    /// <summary>Starts a document.</summary>
    /// <param name="info">The title, author, language, page-count hint and structure-tree wish of the document.</param>
    void BeginDocument(DocumentInfo info);

    /// <summary>Renders the next page of the document.</summary>
    /// <param name="page">The page, already rewritten for <see cref="Capabilities"/>.</param>
    /// <param name="ct">The token that asks the backend to stop; it is honoured between commands (FR-DLS-072).</param>
    /// <exception cref="System.OperationCanceledException">The token was canceled.</exception>
    void RenderPage(DisplayList page, CancellationToken ct);

    /// <summary>Finishes the document; it is called only after every page rendered successfully.</summary>
    void EndDocument();
}
