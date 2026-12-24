// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The templates of the page of the HTML5 export (spec 30 section 3.6, FR-WEB-207). <see cref="With"/> gives a copy in which one template is replaced; set it as
/// <see cref="Html5ExportOptions.Templates"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The page.</b> <see cref="Page"/> writes it and includes the others as partials (<c>{{&gt; html5-head}}</c>). A page that is replaced need not include them.
/// The player needs the elements with the classes <c>ps-show</c>, <c>ps-stage</c> and <c>ps-status</c>, the slides in the stage and the data with the ID
/// <c>ps-timeline</c>. The panel (<c>ps-panel</c>) and the buttons (<c>ps-bar</c>) can be left out as a whole.
/// </para>
/// <para>
/// <b>The model.</b> Every template reads the same object. Texts: <c>title</c> of the deck, <c>description</c>, <c>language</c>, <c>interfaceLanguage</c>
/// (<c>en</c> when the page is in another language than the words of the templates), <c>generator</c>. The number <c>slideCount</c>. The Booleans <c>controls</c> and
/// <c>panel</c>: whether there are buttons, and a panel for notes and comments. The list <c>slides</c> with <c>title</c>, <c>number</c>, <c>ref</c>, <c>href</c> and
/// <c>html</c>, the section element of the slide. The JSON value <c>timeline</c>, the data of the player. Markup for <c>{{{ }}}</c>: <c>policy</c> (the
/// content security policy, which counts for what comes after it), <c>lastState</c> (the look of the slides without the script), <c>styles</c>, <c>start</c> and
/// <c>end</c> (what the hooks write), <c>fonts</c> and <c>script</c>, the player.
/// </para>
/// <para>
/// <b>Safety.</b> Values of the deck are escaped for the place where a template writes them. The text of the template is written as it is and is not checked: it is the
/// caller's own markup, never text of a deck or of a user. The policy does not allow a style sheet or a script that a template adds, so browsers do not use it.
/// </para>
/// <para>A set does not change and can be used by several threads.</para>
/// </remarks>
public sealed class Html5TemplateSet
{
    /// <summary>The key of the page.</summary>
    public const string Page = "html5-page";

    /// <summary>The key of the partial from the document type to the skip link, the first element of the body.</summary>
    public const string Head = "html5-head";

    /// <summary>The key of the partial with the title of the deck.</summary>
    public const string Header = "html5-header";

    /// <summary>The key of the partial with the slides.</summary>
    public const string Stage = "html5-stage";

    /// <summary>The key of the partial for notes and comments.</summary>
    public const string Panel = "html5-panel";

    /// <summary>The key of the partial with the buttons.</summary>
    public const string Controls = "html5-controls";

    /// <summary>The key of the partial with the fonts, the data of the player and the player, which closes the page.</summary>
    public const string Foot = "html5-foot";

    private static readonly ImmutableArray<string> s_keys = [Page, Head, Header, Stage, Panel, Controls, Foot];
    private static readonly Lazy<Html5TemplateSet> s_default = new(static () => new Html5TemplateSet(TemplateTable.Load(s_keys, pages: 1)));

    private readonly TemplateTable _templates;

    private Html5TemplateSet(TemplateTable templates)
    {
        _templates = templates;
    }

    /// <summary>Gets the built-in templates.</summary>
    public static Html5TemplateSet Default => s_default.Value;

    /// <summary>Gets the keys of the built-in templates: the page, then the partials.</summary>
    public static IReadOnlyList<string> Keys => s_keys;

    /// <summary>Gets the text of a template.</summary>
    /// <param name="key">Its key.</param>
    /// <returns>The text; that of a built-in partial has no line end after its last line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The set has no template with this key.</exception>
    public string GetText(string key)
    {
        return _templates.GetText(key);
    }

    /// <summary>Makes a set in which one template is replaced, or that has one more: a partial that other templates include.</summary>
    /// <param name="key">The key of the template, compared ordinally.</param>
    /// <param name="templateText">Its text, in the language of <see cref="SafeTemplateEngine"/>. The caller is responsible for the markup in it.</param>
    /// <returns>The new set; this one stays as it is.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty.</exception>
    /// <exception cref="WebTemplateException">The template does not compile (<c>PS3015</c>) or exceeds a limit (<c>PS3016</c>).</exception>
    public Html5TemplateSet With(string key, string templateText)
    {
        return new Html5TemplateSet(_templates.With(key, templateText));
    }

    /// <summary>Puts the templates into a pipeline.</summary>
    /// <param name="templates">The templates of the pipeline, whose engine is the safe one.</param>
    internal void AddTo(WebTemplateSet templates)
    {
        _templates.AddTo(templates);
    }
}
