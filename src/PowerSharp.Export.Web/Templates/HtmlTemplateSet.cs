// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The templates of the pages of the static HTML export (spec 30 section 3.6, FR-WEB-207). <see cref="With"/> gives a copy in which one template is
/// replaced; set it as <see cref="HtmlExportOptions.Templates"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pages.</b> <see cref="Document"/>, <see cref="SlideShow"/>, <see cref="Index"/> and <see cref="Slide"/> each write a whole page. They include the
/// others as partials (<c>{{&gt; html-head}}</c>), so a change of one partial shows on every page. A page that is replaced need not include them.
/// </para>
/// <para>
/// <b>The model.</b> Every template reads the same object. Texts: <c>title</c> (of the page), <c>deckTitle</c>, <c>description</c>, <c>language</c>,
/// <c>interfaceLanguage</c> (<c>en</c> when the page is in another language than the words of the templates), <c>generator</c>, <c>bodyClass</c>. The number
/// <c>slideCount</c>. The list <c>slides</c> of all exported slides with <c>title</c>, <c>number</c>, <c>ref</c> and <c>href</c>. The list <c>groups</c> of the
/// slides on this page by section of the deck, with <c>id</c> and <c>name</c> when the deck has sections, and <c>slides</c> with the same members and
/// <c>html</c>, the section element of the slide. On a page of one slide <c>first</c>, <c>previous</c>, <c>next</c> and <c>index</c> are addresses.
/// Markup for <c>{{{ }}}</c>: <c>styles</c>, <c>start</c> and <c>end</c> (what the hooks write), <c>fonts</c> and <c>script</c>.
/// </para>
/// <para>
/// <b>Safety.</b> Values of the deck are escaped for the place where a template writes them. The text of the template is written as it is and is not
/// checked: it is the caller's own markup, never text of a deck or of a user. A style sheet or a script that a template adds is not in
/// <see cref="WebExportResult.ContentSecurityPolicy"/>.
/// </para>
/// <para>A set does not change and can be used by several threads.</para>
/// </remarks>
public sealed class HtmlTemplateSet
{
    /// <summary>The key of the page with all slides (<see cref="HtmlLayout.Document"/>).</summary>
    public const string Document = "html-document";

    /// <summary>The key of the page that shows one slide at a time (<see cref="HtmlLayout.SlideShow"/>).</summary>
    public const string SlideShow = "html-slideshow";

    /// <summary>The key of the page with the table of contents (<see cref="HtmlLayout.SlidePerFile"/>).</summary>
    public const string Index = "html-index";

    /// <summary>The key of the page of one slide (<see cref="HtmlLayout.SlidePerFile"/>).</summary>
    public const string Slide = "html-slide";

    /// <summary>The key of the partial from the document type to the skip link, the first element of the body.</summary>
    public const string Head = "html-head";

    /// <summary>The key of the partial with the title of the deck.</summary>
    public const string Header = "html-header";

    /// <summary>The key of the partial with the list of links to the slides.</summary>
    public const string SlideList = "html-list";

    /// <summary>The key of the partial with the slides of the page in the sections of the deck.</summary>
    public const string Slides = "html-slides";

    /// <summary>The key of the partial with the buttons of the slide show. Its script looks for the classes in it.</summary>
    public const string Controls = "html-controls";

    /// <summary>The key of the partial with the links from the page of a slide to the others.</summary>
    public const string Steps = "html-steps";

    /// <summary>The key of the partial with the fonts and the script, which closes the page.</summary>
    public const string Foot = "html-foot";

    private static readonly ImmutableArray<string> s_keys = [Document, SlideShow, Index, Slide, Head, Header, SlideList, Slides, Controls, Steps, Foot];
    private static readonly Lazy<HtmlTemplateSet> s_default = new(static () => new HtmlTemplateSet(LoadAll()));

    private readonly ImmutableDictionary<string, (string Text, IWebTemplate Template)> _templates;

    private HtmlTemplateSet(ImmutableDictionary<string, (string Text, IWebTemplate Template)> templates)
    {
        _templates = templates;
    }

    /// <summary>Gets the built-in templates.</summary>
    public static HtmlTemplateSet Default => s_default.Value;

    /// <summary>Gets the keys of the built-in templates: the pages, then the partials.</summary>
    public static IReadOnlyList<string> Keys => s_keys;

    /// <summary>Gets the text of a template.</summary>
    /// <param name="key">Its key.</param>
    /// <returns>The text; that of a built-in partial has no line end after its last line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The set has no template with this key.</exception>
    public string GetText(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _templates.TryGetValue(key, out (string Text, IWebTemplate Template) entry) ? entry.Text : throw new ArgumentException("There is no template with this key.", nameof(key));
    }

    /// <summary>Makes a set in which one template is replaced, or that has one more: a partial that other templates include.</summary>
    /// <param name="key">The key of the template, compared ordinally.</param>
    /// <param name="templateText">Its text, in the language of <see cref="SafeTemplateEngine"/>. The caller is responsible for the markup in it.</param>
    /// <returns>The new set; this one stays as it is.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty.</exception>
    /// <exception cref="WebTemplateException">The template does not compile (<c>PS3015</c>) or exceeds a limit (<c>PS3016</c>).</exception>
    public HtmlTemplateSet With(string key, string templateText)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(templateText);
        return new HtmlTemplateSet(_templates.SetItem(key, (templateText, SafeTemplateEngine.Instance.Compile(key, templateText))));
    }

    /// <summary>Puts the templates into a pipeline.</summary>
    /// <param name="templates">The templates of the pipeline, whose engine is the safe one.</param>
    internal void AddTo(WebTemplateSet templates)
    {
        foreach ((string key, (string _, IWebTemplate template)) in _templates)
        {
            templates.AddCompiled(key, template);
        }
    }

    private static ImmutableDictionary<string, (string Text, IWebTemplate Template)> LoadAll()
    {
        ImmutableDictionary<string, (string Text, IWebTemplate Template)>.Builder templates = ImmutableDictionary.CreateBuilder<string, (string Text, IWebTemplate Template)>(StringComparer.Ordinal);
        foreach (string key in s_keys)
        {
            string text = Load(key);
            templates.Add(key, (text, SafeTemplateEngine.Instance.Compile(key, text)));
        }

        return templates.ToImmutable();
    }

    private static string Load(string key)
    {
        using Stream stream = typeof(HtmlTemplateSet).Assembly.GetManifestResourceStream("PowerSharp.Export.Web.Templates." + key + ".pst")
            ?? throw new InvalidOperationException("The assembly has no template of this name.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string text = reader.ReadToEnd().ReplaceLineEndings("\n");

        // Every file ends with a line end; in a partial it would be one in the middle of the page.
        return key is Document or SlideShow or Index or Slide ? text : text[..^1];
    }
}
