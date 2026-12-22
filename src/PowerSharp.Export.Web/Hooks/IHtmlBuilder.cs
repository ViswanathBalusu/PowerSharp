// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Web;

/// <summary>
/// Writes markup of a hook into a page (spec 30 section 3.3, FR-WEB-101 to FR-WEB-103). Everything is checked and escaped for its place, so text of a deck can be
/// passed to every method but <see cref="TrustedHtml"/>. A builder works only while its hook runs.
/// </summary>
/// <remarks>Implemented by the library. The names of elements and attributes are lowercase, and attributes come before the content of their element.</remarks>
public interface IHtmlBuilder
{
    /// <summary>Opens an element.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">The name is not valid, or the element could run something or change the page: <c>script</c>, <c>iframe</c>, <c>object</c>, <c>embed</c>, <c>base</c>, <c>form</c>, <c>meta</c>.</exception>
    IHtmlBuilder StartElement(string name);

    /// <summary>
    /// Adds an attribute to the element that was just opened. An address with a scheme that pages do not use is left out with <c>PS3002</c>, and a <c>style</c> that could load
    /// something with <c>PS3003</c>.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="value">Its value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">The name is not valid, is that of an event handler, or is already used.</exception>
    /// <exception cref="InvalidOperationException">No element was just opened.</exception>
    IHtmlBuilder Attribute(string name, string value);

    /// <summary>Adds text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This builder.</returns>
    IHtmlBuilder Text(string text);

    /// <summary>Closes the element that was opened last.</summary>
    /// <returns>This builder.</returns>
    /// <exception cref="InvalidOperationException">The hook has no element open.</exception>
    IHtmlBuilder EndElement();

    /// <summary>
    /// Adds markup as it is. The caller is responsible for its safety: never pass anything that came from a deck or another document. The uses are counted in
    /// <see cref="WebExportResult.TrustedHtmlFragments"/>, and the content security policy of the result does not allow the scripts and styles in it.
    /// </summary>
    /// <param name="html">The markup, with all its elements closed.</param>
    /// <returns>This builder.</returns>
    IHtmlBuilder TrustedHtml(string html);
}
