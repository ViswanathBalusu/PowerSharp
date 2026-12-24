// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text;

namespace PowerSharp.Export.Web.Templating;

/// <summary>The templates of a set with their texts: the built-in ones, which are in the assembly, and those that a caller put in their place (FR-WEB-207). It does not change.</summary>
internal sealed class TemplateTable
{
    private readonly ImmutableDictionary<string, (string Text, IWebTemplate Template)> _templates;

    private TemplateTable(ImmutableDictionary<string, (string Text, IWebTemplate Template)> templates)
    {
        _templates = templates;
    }

    /// <summary>Loads built-in templates.</summary>
    /// <param name="keys">Their keys, first those of whole pages.</param>
    /// <param name="pages">The number of the keys of whole pages. The others are partials.</param>
    public static TemplateTable Load(ImmutableArray<string> keys, int pages)
    {
        ImmutableDictionary<string, (string Text, IWebTemplate Template)>.Builder templates = ImmutableDictionary.CreateBuilder<string, (string Text, IWebTemplate Template)>(StringComparer.Ordinal);
        for (int i = 0; i < keys.Length; i++)
        {
            string text = Read(keys[i]);

            // Every file ends with a line end; in a partial it would be one in the middle of the page.
            text = i < pages ? text : text[..^1];
            templates.Add(keys[i], (text, SafeTemplateEngine.Instance.Compile(keys[i], text)));
        }

        return new TemplateTable(templates.ToImmutable());
    }

    /// <summary>Gets the text of a template.</summary>
    /// <exception cref="ArgumentException">There is no template with this key.</exception>
    public string GetText(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _templates.TryGetValue(key, out (string Text, IWebTemplate Template) entry) ? entry.Text : throw new ArgumentException("There is no template with this key.", nameof(key));
    }

    /// <summary>Makes a table in which one template is replaced or added.</summary>
    /// <exception cref="WebTemplateException">The template does not compile or exceeds a limit.</exception>
    public TemplateTable With(string key, string templateText)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(templateText);
        return new TemplateTable(_templates.SetItem(key, (templateText, SafeTemplateEngine.Instance.Compile(key, templateText))));
    }

    /// <summary>Puts the templates into a pipeline.</summary>
    /// <param name="templates">The templates of the pipeline, whose engine is the safe one.</param>
    public void AddTo(WebTemplateSet templates)
    {
        foreach ((string key, (string _, IWebTemplate template)) in _templates)
        {
            templates.AddCompiled(key, template);
        }
    }

    private static string Read(string key)
    {
        using Stream stream = typeof(TemplateTable).Assembly.GetManifestResourceStream("PowerSharp.Export.Web.Templates." + key + ".pst")
            ?? throw new InvalidOperationException("The assembly has no template of this name.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
