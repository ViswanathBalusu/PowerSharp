// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// Markup that a template writes verbatim through <c>{{{path}}}</c> (spec 30 sections 6.9 and 8, FR-WEB-201): the only value that the safe template
/// engine does not escape. PowerSharp makes it only from markup that it produced itself (the SVG of a slide, the semantic layer, notes); text that
/// comes from a document never becomes trusted HTML.
/// </summary>
/// <remarks>
/// <b>The caller is responsible for the safety of the markup.</b> The engine does not parse, sanitize or check it: a script or an event handler
/// in it runs in the page. Never make a <see cref="TrustedHtml"/> from text that a document, a user or an agent supplied. Anywhere other than
/// <c>{{{path}}}</c> (in <c>{{path}}</c>, an attribute, a URL or a helper) the markup is ordinary text and is escaped by its context.
/// </remarks>
public sealed class TrustedHtml
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="html">The markup, written verbatim. The caller is responsible for its safety.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is <see langword="null"/>.</exception>
    public TrustedHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        Html = html;
    }

    /// <summary>Gets trusted HTML with no markup.</summary>
    public static TrustedHtml Empty { get; } = new(string.Empty);

    /// <summary>Gets the markup.</summary>
    public string Html { get; }

    /// <summary>Returns the markup.</summary>
    /// <returns>The markup.</returns>
    public override string ToString()
    {
        return Html;
    }
}
