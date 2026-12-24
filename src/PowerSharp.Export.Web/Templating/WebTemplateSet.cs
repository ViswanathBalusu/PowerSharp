// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The text of a template that is not a file path (spec 30 section 3.6): a built-in template that ships inside the library or a text that the
/// caller holds. <see cref="WebTemplateSet.AddEmbedded"/> takes it.
/// </summary>
public sealed class WebTemplateSource
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private WebTemplateSource(string text)
    {
        Text = text;
    }

    /// <summary>Gets the text of the template.</summary>
    public string Text { get; }

    /// <summary>Makes a source from a text.</summary>
    /// <param name="text">The text of the template.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static WebTemplateSource FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new WebTemplateSource(text);
    }

    /// <summary>Makes a source from UTF-8 bytes; a leading byte order mark is dropped.</summary>
    /// <param name="utf8">The template as UTF-8.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentException"><paramref name="utf8"/> is not valid UTF-8.</exception>
    public static WebTemplateSource FromUtf8(ReadOnlyMemory<byte> utf8)
    {
        ReadOnlySpan<byte> bytes = utf8.Span;
        if (bytes.StartsWith(Encoding.UTF8.Preamble))
        {
            bytes = bytes[Encoding.UTF8.Preamble.Length..];
        }

        try
        {
            return new WebTemplateSource(s_strictUtf8.GetString(bytes));
        }
        catch (DecoderFallbackException exception)
        {
            throw new ArgumentException("The template is not valid UTF-8.", nameof(utf8), exception);
        }
    }
}

/// <summary>
/// The named templates of a pipeline (spec 30 section 3.6, FR-WEB-203, FR-WEB-207): the input of the export. A template is compiled by the engine
/// of the pipeline when it is added, so a template that does not compile is refused at once, with its key, line and column.
/// </summary>
/// <remarks>
/// <para>
/// <b>Replacing.</b> Adding a template with the key of an earlier one replaces it, which is how a caller replaces a built-in template (FR-WEB-207).
/// If the new text does not compile the old template stays. Partials (<c>{{&gt; name}}</c>) are templates of the same set, found by key when a
/// render reaches them, so a replaced template changes every template that includes it. Only a template compiled by the safe engine can be a
/// partial of a safe template.
/// </para>
/// <para>The set is not thread-safe; fill it before the export.</para>
/// </remarks>
public sealed class WebTemplateSet
{
    private readonly Dictionary<string, IWebTemplate> _templates = new(StringComparer.Ordinal);

    private readonly IWebTemplateEngine _engine;

    private readonly WebTemplateLimits _limits;

    private readonly TemplateParseLimits _parseLimits;

    private readonly DiagnosticsReporter _reporter;

    internal WebTemplateSet(IWebTemplateEngine engine, WebTemplateLimits limits, DiagnosticsReporter reporter)
    {
        _engine = engine;
        _limits = limits;
        _parseLimits = limits.ToParseLimits();
        _reporter = reporter;
    }

    /// <summary>Gets the number of templates.</summary>
    internal int Count => _templates.Count;

    /// <summary>Compiles a template and registers it under a key (FR-WEB-203).</summary>
    /// <param name="key">The key, which names the template in errors and which <c>{{&gt; key}}</c> and the output files use; it must not be empty. Keys are compared ordinally.</param>
    /// <param name="templateText">The text of the template.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="templateText"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty.</exception>
    /// <exception cref="WebTemplateException">The template does not compile (<c>PS3015</c>, with the key, line and column) or is larger than <see cref="WebTemplateLimits.MaxTemplateBytes"/> or nested deeper than <see cref="WebTemplateLimits.MaxNestingDepth"/> (<c>PS3016</c>).</exception>
    public void Add(string key, string templateText)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(templateText);
        _templates[key] = Compile(key, templateText);
    }

    /// <summary>Compiles a template from a source that is not a file path and registers it under a key.</summary>
    /// <param name="key">The key; see <see cref="Add"/>.</param>
    /// <param name="source">The source of the template.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty.</exception>
    /// <exception cref="WebTemplateException">The template does not compile or exceeds a limit; see <see cref="Add"/>.</exception>
    public void AddEmbedded(string key, WebTemplateSource source)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(source);
        _templates[key] = Compile(key, source.Text);
    }

    /// <summary>Tells whether a template is registered under a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when there is a template with the key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public bool Contains(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _templates.ContainsKey(key);
    }

    /// <summary>Finds the compiled template of a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The template, or <see langword="null"/> when there is none.</returns>
    internal IWebTemplate? Find(string key)
    {
        return _templates.GetValueOrDefault(key);
    }

    /// <summary>Registers a template that the safe engine has compiled.</summary>
    /// <param name="key">The key.</param>
    /// <param name="template">The template.</param>
    internal void AddCompiled(string key, IWebTemplate template)
    {
        _templates[key] = template;
    }

    private IWebTemplate Compile(string key, string text)
    {
        int max = _limits.MaxTemplateBytes;

        // A UTF-16 unit is at least one byte of UTF-8 (a surrogate pair is four bytes for two units), so most texts are decided without counting.
        bool tooLong = text.Length > max || (text.Length > max / 3 && Encoding.UTF8.GetByteCount(text) > max);
        if (tooLong)
        {
            WebTemplateException.Throw(
                _reporter,
                DiagnosticDescriptors.TemplateLimitExceeded,
                key,
                1,
                1,
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The template takes more than {max} bytes of UTF-8."));
        }

        if (_engine is SafeTemplateEngine)
        {
            if (!SafeTemplateEngine.TryCompile(key, text, _parseLimits, out SafeTemplate? safe, out TemplateSyntaxError? error))
            {
                WebTemplateException.ThrowCompile(_reporter, error);
            }

            return new SafeWebTemplate(safe);
        }

        IWebTemplate? compiled = _engine.Compile(key, text);
        return compiled ?? throw new InvalidOperationException("The template engine returned no template.");
    }
}
