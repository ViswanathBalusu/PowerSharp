// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The extension point through which a model area reports the external targets it holds (spec 05 section 4.12, FR-DIA-244): the
/// area that owns linked pictures, linked media, linked OLE objects or the external workbook of a chart implements it and
/// registers one instance with <c>Presentation.RegisterExternalResourceSource</c>, and <see cref="Presentation.GetExternalResources"/>
/// aggregates what the registered sources report.
/// </summary>
/// <remarks>
/// <para>
/// A source reads the model and nothing else: it opens no file or stream, requests nothing from an <c>IResourceResolver</c> and
/// starts no work, so the inventory is cheap and never fetches. It lists its items in a deterministic order (model order, not
/// hash order) and lists only external targets, never embedded parts or hyperlinks.
/// </para>
/// <para>
/// An instance may be registered with several presentations, so it keeps no state of one presentation; the presentation to read
/// is the argument. A source is called on the thread that calls <see cref="Presentation.GetExternalResources"/>.
/// </para>
/// <para>
/// The sources that register in this version: none. The areas that must register one when their model lands are pictures with
/// linked images (chapter 14), media with linked audio and video and OLE objects with linked payloads
/// (chapter 15) and charts with external workbooks (chapter 16).
/// </para>
/// </remarks>
internal interface IExternalResourceSource
{
    /// <summary>Lists the external targets of <paramref name="presentation"/> that this source knows, in a deterministic order.</summary>
    /// <param name="presentation">The presentation to read; never <see langword="null"/>.</param>
    /// <returns>The items, possibly none; never <see langword="null"/>. Enumeration happens once, before the call returns to the caller of the inventory.</returns>
    IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation);
}
