// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;

namespace PowerSharp.Export.Web;

/// <summary>The style sheets and the script of the static pages, written by the team and embedded in the assembly.</summary>
internal static class HtmlAssets
{
    private static readonly Lazy<string> s_slideStyles = new(static () => Read("slide.css"));
    private static readonly Lazy<string> s_pageStyles = new(static () => Read("page.css"));
    private static readonly Lazy<string> s_playerStyles = new(static () => Read("powersharp-html5.css"));
    private static readonly Lazy<string> s_slideShow = new(static () => Read("slideshow.js"));

    /// <summary>Gets the rules of the player.</summary>
    public static string PlayerStyles => s_playerStyles.Value;

    /// <summary>Gets the rules of a slide, which a fragment needs too.</summary>
    public static string SlideStyles => s_slideStyles.Value;

    /// <summary>Gets the rules of a page around its slides.</summary>
    public static string PageStyles => s_pageStyles.Value;

    /// <summary>Gets the script of the slide show.</summary>
    public static string SlideShowScript => s_slideShow.Value;

    /// <summary>Reads an asset with the line ends of Unix.</summary>
    /// <param name="name">Its file name.</param>
    /// <returns>The text.</returns>
    public static string Read(string name)
    {
        using Stream stream = typeof(HtmlAssets).Assembly.GetManifestResourceStream("PowerSharp.Export.Web.Assets." + name)
            ?? throw new InvalidOperationException("The assembly has no asset of this name.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        // The output does not depend on the line ends of a checkout.
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
