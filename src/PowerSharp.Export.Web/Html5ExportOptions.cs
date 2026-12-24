// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>Options of <see cref="Html5Export"/> (spec 30 section 3.4).</summary>
public sealed record Html5ExportOptions
{
    /// <summary>Gets whether slides come with their transitions.</summary>
    public bool AnimateTransitions { get; init; } = true;

    /// <summary>Gets whether shapes move. Without it each slide shows its last state.</summary>
    public bool AnimateShapes { get; init; } = true;

    /// <summary>Gets whether everything is in one file (<see cref="HtmlResourceMode.Embed"/>) or the page refers to files beside it. A page that is written to a stream has everything in it.</summary>
    public HtmlResourceMode Resources { get; init; } = HtmlResourceMode.Embed;

    /// <summary>Gets what the player does.</summary>
    public Html5PlayerOptions Player { get; init; } = new();

    /// <summary>Gets how the text of the slides is in the page for assistive technology. The player shows it to no one else; <see cref="HtmlSemanticLayer.Visible"/> is for a page without its script.</summary>
    public HtmlSemanticLayer SemanticLayer { get; init; } = HtmlSemanticLayer.VisuallyHidden;

    /// <summary>Gets the slides to write.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets whether the notes and comments are in the page. The player has a panel for them (key S).</summary>
    public HtmlNotesOptions Notes { get; init; } = new();

    /// <summary>Gets the templates of the page.</summary>
    public Html5TemplateSet Templates { get; init; } = Html5TemplateSet.Default;

    /// <summary>Gets the font options.</summary>
    public HtmlFontOptions Fonts { get; init; } = new();

    /// <summary>Gets the options of sounds and videos. <see cref="Resources"/> decides where their files are.</summary>
    public HtmlMediaOptions Media { get; init; } = new();

    /// <summary>Gets the options of pictures.</summary>
    public HtmlImageOptions Images { get; init; } = new();

    /// <summary>Gets the scene options.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets what runs beside the export: diagnostics, progress and limits.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A value is not allowed.</exception>
    public void Validate()
    {
        WebOptionsValidation.RequireDefined(Resources, nameof(Resources));
        WebOptionsValidation.RequireNotNull(Player, nameof(Player));
        WebOptionsValidation.RequireNotNull(Media, nameof(Media));
        WebOptionsValidation.RequireNotNull(Templates, nameof(Templates));
        ToHtml().Validate();
    }

    /// <summary>Gets the options of the static export that writes the slides.</summary>
    internal HtmlExportOptions ToHtml()
    {
        return new HtmlExportOptions
        {
            Layout = HtmlLayout.Document,
            SemanticLayer = SemanticLayer,
            ShowSlideTitles = false,
            Pages = Pages,
            Notes = Notes,
            Fonts = Fonts,
            Media = Media with { Files = Resources },
            Images = Images,
            Rendering = Rendering,
            Runtime = Runtime,
        };
    }
}

/// <summary>What the player of an HTML5 page does (spec 30 section 6.15).</summary>
public sealed record Html5PlayerOptions
{
    /// <summary>Gets whether there are buttons.</summary>
    public bool Controls { get; init; } = true;

    /// <summary>Gets whether keys move the show while the focus is in it.</summary>
    public bool Keyboard { get; init; } = true;

    /// <summary>Gets whether the address of the page has the place in the show, so that it can be linked to.</summary>
    public bool HashNavigation { get; init; } = true;

    /// <summary>Gets whether the show starts by itself and goes on after the time that each slide has for that.</summary>
    public bool AutoPlay { get; init; }

    /// <summary>Gets whether the first slide comes after the last.</summary>
    public bool Loop { get; init; }

    /// <summary>Gets whether a viewer whose system asks for less motion sees no transitions and no movement.</summary>
    public bool RespectReducedMotion { get; init; } = true;

    /// <summary>Gets whether the script is a file beside the page, for sites that allow no script in a page.</summary>
    public bool ExternalScript { get; init; }
}
