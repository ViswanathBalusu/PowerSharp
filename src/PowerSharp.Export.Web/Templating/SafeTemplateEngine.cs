// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The safe template engine (FR-WEB-201, FR-WEB-204, FR-WEB-205, spec 30 sections 6.9 and 8): it compiles a template text with
/// <see cref="TemplateParser"/> and <see cref="HtmlContextAnalyzer"/>, and renders the compiled <see cref="SafeTemplate"/> over a <see cref="WebValue"/>
/// model with every value escaped for the HTML context that the analysis gave it. Templates cannot run code, use reflection or read files.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Instance"/> is the engine that <see cref="WebPipelineOptions.Engine"/> holds by default. A <see cref="WebTemplateSet"/> whose pipeline uses
/// it compiles with the limits of the pipeline through <see cref="TryCompile(string, string, TemplateParseLimits, out SafeTemplate?, out TemplateSyntaxError?)"/>
/// and renders through <see cref="SafeWebTemplate"/>; <see cref="Compile"/> serves a caller that uses the engine alone and compiles with the default limits.
/// </para>
/// <para>The static <c>TryCompile</c> methods return compile errors as results; <see cref="Compile"/> and the render of <see cref="SafeWebTemplate"/> turn them into <see cref="WebTemplateException"/>.</para>
/// </remarks>
public sealed class SafeTemplateEngine : IWebTemplateEngine
{
    private SafeTemplateEngine()
    {
    }

    /// <summary>Gets the safe template engine.</summary>
    public static SafeTemplateEngine Instance { get; } = new();

    /// <summary>Compiles a template with the default limits (FR-WEB-201, FR-WEB-203).</summary>
    /// <param name="key">The template key, which errors carry.</param>
    /// <param name="templateText">The template text.</param>
    /// <returns>The compiled template.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="templateText"/> is <see langword="null"/>.</exception>
    /// <exception cref="WebTemplateException">The template does not compile (<c>PS3015</c>) or exceeds a limit (<c>PS3016</c>).</exception>
    public IWebTemplate Compile(string key, string templateText)
    {
        if (!TryCompile(key, templateText, out SafeTemplate? template, out TemplateSyntaxError? error))
        {
            WebTemplateException.ThrowCompile(null, error);
        }

        return new SafeWebTemplate(template);
    }

    /// <summary>Compiles a template with the default limits.</summary>
    /// <param name="key">The template key, which errors carry.</param>
    /// <param name="text">The template text.</param>
    /// <param name="template">The compiled template, when the result is <see langword="true"/>.</param>
    /// <param name="error">Why the template does not compile (<c>PS3015</c>, or <c>PS3016</c> for a limit), when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template compiles.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    internal static bool TryCompile(string key, string text, [NotNullWhen(true)] out SafeTemplate? template, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        return TryCompile(key, text, TemplateParseLimits.Default, out template, out error);
    }

    /// <summary>Compiles a template.</summary>
    /// <param name="key">The template key, which errors carry.</param>
    /// <param name="text">The template text.</param>
    /// <param name="limits">The limits of the parse.</param>
    /// <param name="template">The compiled template, when the result is <see langword="true"/>.</param>
    /// <param name="error">Why the template does not compile, when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template compiles.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range.</exception>
    internal static bool TryCompile(string key, string text, TemplateParseLimits limits, [NotNullWhen(true)] out SafeTemplate? template, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        template = null;
        if (!TemplateParser.TryParse(key, text, limits, out ParsedTemplate? tree, out error))
        {
            return false;
        }

        if (!HtmlContextAnalyzer.TryAnalyze(tree, out HtmlContextAnalysis? analysis, out error))
        {
            return false;
        }

        template = new SafeTemplate(tree, analysis);
        return true;
    }
}

/// <summary>A compiled template: the parsed tree and the HTML context of each of its values. Immutable and safe to render from several threads.</summary>
internal sealed class SafeTemplate
{
    /// <summary>Initializes a new instance from a tree and its analysis.</summary>
    /// <param name="tree">The parsed template.</param>
    /// <param name="contexts">The analysis of the same tree.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The analysis is of another template.</exception>
    internal SafeTemplate(ParsedTemplate tree, HtmlContextAnalysis contexts)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(contexts);
        if (!string.Equals(tree.Key, contexts.Key, StringComparison.Ordinal))
        {
            throw new ArgumentException("The analysis belongs to another template.", nameof(contexts));
        }

        Tree = tree;
        Contexts = contexts;
    }

    /// <summary>Gets the template key.</summary>
    public string Key => Tree.Key;

    /// <summary>Gets the parsed template.</summary>
    public ParsedTemplate Tree { get; }

    /// <summary>Gets the HTML context of every value of the template.</summary>
    public HtmlContextAnalysis Contexts { get; }

    /// <summary>
    /// Renders the template to a writer. On failure the writer holds the output up to the failing tag and the caller discards it; nothing is written
    /// past the output limit.
    /// </summary>
    /// <param name="input">The model and the settings of the render.</param>
    /// <param name="output">The writer.</param>
    /// <param name="error">Why the render failed (<c>PS3014</c>, or <c>PS3016</c> for a limit), when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template rendered completely.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range.</exception>
    /// <exception cref="OperationCanceledException">The cancellation token of the input was cancelled.</exception>
    public bool TryRender(TemplateRenderInput input, TextWriter output, [NotNullWhen(false)] out TemplateRenderError? error)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        input.Limits.Validate();
        var renderer = new TemplateRenderer(input, output);
        return renderer.Run(this, out error);
    }

    /// <summary>Renders the template to a text.</summary>
    /// <param name="input">The model and the settings of the render.</param>
    /// <param name="text">The output, when the result is <see langword="true"/>.</param>
    /// <param name="error">Why the render failed, when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template rendered completely.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range.</exception>
    /// <exception cref="OperationCanceledException">The cancellation token of the input was cancelled.</exception>
    public bool TryRender(TemplateRenderInput input, [NotNullWhen(true)] out string? text, [NotNullWhen(false)] out TemplateRenderError? error)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        if (!TryRender(input, writer, out error))
        {
            text = null;
            return false;
        }

        text = writer.ToString();
        return true;
    }
}

/// <summary>
/// The <see cref="IWebTemplate"/> of a template that the safe engine compiled: it renders the <see cref="SafeTemplate"/> with what the
/// <see cref="WebTemplateContext"/> and its pipeline supply (model, storage, partials of the same <see cref="WebTemplateSet"/>, limits, strict mode,
/// reporter) and turns a failed render into a <see cref="WebTemplateException"/>.
/// </summary>
internal sealed class SafeWebTemplate : IWebTemplate
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="template">The compiled template.</param>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    public SafeWebTemplate(SafeTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        Template = template;
    }

    /// <summary>Gets the compiled template.</summary>
    public SafeTemplate Template { get; }

    /// <summary>Renders the template.</summary>
    /// <param name="context">The context made by the pipeline.</param>
    /// <param name="output">The writer.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="WebTemplateException">The render fails (<c>PS3014</c>) or exceeds a limit (<c>PS3016</c>).</exception>
    /// <exception cref="OperationCanceledException">The export was cancelled.</exception>
    public void Render(WebTemplateContext context, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);
        WebRenderServices services = context.Services;
        var input = new TemplateRenderInput(context.Model)
        {
            Global = context.Global.Entries,
            Local = context.Local.Entries,
            Partials = services.FindPartial,
            ResourcePath = services.ResourcePath,
            OutputPath = services.OutputPath,
            Strict = services.Strict,
            Limits = services.RenderLimits,
            Reporter = services.Reporter,
            CancellationToken = services.CancellationToken,
        };

        if (!Template.TryRender(input, output, out TemplateRenderError? error))
        {
            WebTemplateException.ThrowRender(services.Reporter, error);
        }
    }
}

/// <summary>
/// What a render reads besides the template: the model, the storage, the partials, the resource bindings and the limits. <see cref="SafeWebTemplate"/>
/// makes it from the <see cref="WebTemplateContext"/> of the pipeline (T30.13).
/// </summary>
internal sealed class TemplateRenderInput
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="model">The model; <c>this</c> at the top of the template.</param>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>.</exception>
    public TemplateRenderInput(WebValue model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
    }

    /// <summary>Gets the model.</summary>
    public WebValue Model { get; }

    /// <summary>Gets the global storage that <c>@global.name</c> reads (FR-WEB-209), or <see langword="null"/> for none.</summary>
    public IReadOnlyDictionary<string, WebValue>? Global { get; init; }

    /// <summary>Gets the local storage that <c>@local.name</c> reads (FR-WEB-209), or <see langword="null"/> for none.</summary>
    public IReadOnlyDictionary<string, WebValue>? Local { get; init; }

    /// <summary>Gets the lookup of the partials by name; <see langword="null"/>, or a <see langword="null"/> result, when there is none of that name.</summary>
    public Func<string, SafeTemplate?>? Partials { get; init; }

    /// <summary>
    /// Gets the lookup of the file bound to a model value (<c>WebOutput.GetResourcePath</c>, FR-WEB-208): the export path of the file, with forward
    /// slashes, or <see langword="null"/> when no file is bound to the value. The <c>resource</c> helper and the <c>css</c> helper use it.
    /// </summary>
    public Func<WebValue, string?>? ResourcePath { get; init; }

    /// <summary>Gets the export path of the file being rendered, which resource URLs are made relative to; empty for a file at the root.</summary>
    public string OutputPath { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether a miss is an error (<c>PS3014</c>) instead of rendering as nothing (FR-WEB-204).</summary>
    public bool Strict { get; init; }

    /// <summary>Gets the limits of the render.</summary>
    public TemplateRenderLimits Limits { get; init; } = TemplateRenderLimits.Default;

    /// <summary>Gets the reporter of <c>PS3002</c> for URLs that the URL policy drops, or <see langword="null"/> to report nothing.</summary>
    public DiagnosticsReporter? Reporter { get; init; }

    /// <summary>Gets the token that cancels the render.</summary>
    public CancellationToken CancellationToken { get; init; }
}

/// <summary>The limits of one render (FR-WEB-206; the public <c>WebTemplateLimits</c> of T30.12.04 supplies them).</summary>
/// <param name="MaxPartialDepth">The deepest nesting of partials (16).</param>
/// <param name="MaxOutputBytes">The most UTF-8 bytes of output (256 MiB).</param>
/// <param name="MaxIterations">The most <c>{{#each}}</c> iterations of the render, partials included (10,000,000).</param>
/// <param name="MaxSteps">The most tags and texts that the render visits (100,000,000), which bounds partials that render nothing but many partials.</param>
internal readonly record struct TemplateRenderLimits(
    int MaxPartialDepth = TemplateRenderLimits.DefaultMaxPartialDepth,
    long MaxOutputBytes = TemplateRenderLimits.DefaultMaxOutputBytes,
    long MaxIterations = TemplateRenderLimits.DefaultMaxIterations,
    long MaxSteps = TemplateRenderLimits.DefaultMaxSteps)
{
    /// <summary>The default partial depth (FR-WEB-206).</summary>
    public const int DefaultMaxPartialDepth = 16;

    /// <summary>The default output limit: 256 MiB (FR-WEB-206).</summary>
    public const long DefaultMaxOutputBytes = 256L * 1024 * 1024;

    /// <summary>The default iteration limit (FR-WEB-206).</summary>
    public const long DefaultMaxIterations = 10_000_000;

    /// <summary>The default step limit.</summary>
    public const long DefaultMaxSteps = 100_000_000;

    /// <summary>Gets the default limits.</summary>
    public static TemplateRenderLimits Default => new(DefaultMaxPartialDepth, DefaultMaxOutputBytes, DefaultMaxIterations, DefaultMaxSteps);

    /// <summary>Checks that every limit is positive (the partial depth may be 0, which forbids partials).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range.</exception>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(MaxPartialDepth, nameof(MaxPartialDepth));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxOutputBytes, 1, nameof(MaxOutputBytes));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxIterations, 1, nameof(MaxIterations));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxSteps, 1, nameof(MaxSteps));
    }
}

/// <summary>
/// Why a render failed: the key of the template (or partial) whose tag failed, the line and column of the tag and a message; <c>PS3014</c>
/// (a value that <c>{{{path}}}</c> does not accept, a missing partial, a strict-mode miss), or <c>PS3016</c> when a limit is exceeded. The message
/// quotes paths and names of the template, never model values.
/// </summary>
internal sealed class TemplateRenderError
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The template key.</param>
    /// <param name="position">The tag that failed.</param>
    /// <param name="message">What went wrong.</param>
    /// <param name="isLimitExceeded"><see langword="true"/> for <c>PS3016</c>.</param>
    public TemplateRenderError(string key, TemplatePosition position, string message, bool isLimitExceeded = false)
    {
        Key = key;
        Position = position;
        Message = message;
        IsLimitExceeded = isLimitExceeded;
    }

    /// <summary>Gets the key of the template whose tag failed.</summary>
    public string Key { get; }

    /// <summary>Gets where the tag that failed starts.</summary>
    public TemplatePosition Position { get; }

    /// <summary>Gets the one-based line of the tag.</summary>
    public int Line => Position.Line;

    /// <summary>Gets the one-based column of the tag.</summary>
    public int Column => Position.Column;

    /// <summary>Gets what went wrong.</summary>
    public string Message { get; }

    /// <summary>Gets a value indicating whether a limit is exceeded (<c>PS3016</c>) rather than a value or a partial missing (<c>PS3014</c>).</summary>
    public bool IsLimitExceeded { get; }

    /// <summary>Gets the descriptor of the diagnostic: <c>PS3014</c>, or <c>PS3016</c> for a limit.</summary>
    public DiagnosticDescriptor Descriptor => IsLimitExceeded ? DiagnosticDescriptors.TemplateLimitExceeded : DiagnosticDescriptors.TemplateRenderError;

    /// <summary>Writes the error as <c>PS3014: template 'key', line 3, column 7: message</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Descriptor.Code}: template '{Key}', line {Line}, column {Column}: {Message}");
    }
}

/// <summary>
/// One render of a compiled template (spec 30 section 6.9). The walk uses an explicit stack of frames, so neither nested sections nor partials
/// recurse; JSON is written without recursion too.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paths.</b> <c>name.name</c> walks object members from the current value (names start with a letter, so arrays have no members); <c>this</c> is the current
/// value; <c>../</c> starts from the value outside the innermost <c>#each</c> or <c>#with</c> (<c>#if</c> and <c>^</c> do not change the value);
/// <c>@index</c>, <c>@first</c> and <c>@last</c> read the innermost <c>#each</c>; <c>@global.name</c> and <c>@local.name</c> read the storage. A
/// path that leads nowhere is a miss: it renders as nothing and is falsy, or fails with <c>PS3014</c> in strict mode. In strict mode an array or
/// an object where text is written, and a value that is not an array in <c>#each</c>, fail too.
/// </para>
/// <para>
/// <b>Sections.</b> <c>#if</c> renders its body when the value is truthy and its <c>{{else}}</c> part otherwise; <c>^</c> renders when the value is
/// falsy or missing; <c>#with</c> renders with the value as the current value when it is truthy; <c>#each</c> renders once per item of an array.
/// A partial renders where it stands, with the same current value and the same enclosing sections.
/// </para>
/// <para>
/// <b>Escaping.</b> Text and the text of <c>title</c> and <c>textarea</c> escape <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c>; attribute values escape
/// <c>"</c> as well, and <c>'</c> in single-quoted values. A value that starts a URL attribute passes the URL policy (dropped with <c>PS3002</c>
/// otherwise); every URL value is percent-encoded, and in <c>srcset</c> and <c>imagesrcset</c> commas are too, so the value stays one URL.
/// <c>{{{path}}}</c> writes only trusted HTML.
/// </para>
/// <para>
/// <b>Helpers.</b> <c>url</c> passes the value through the URL policy and percent-encodes it. <c>resource</c> writes the relative URL of the file
/// bound to the value. <c>json</c> writes the value as JSON with <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029 as <c>\u</c> escapes,
/// so it cannot close a script or open a comment there (a missing value is <c>null</c>). <c>css</c> writes a value bound to a file as
/// <c>url("...")</c>, a number as a CSS number, and any other scalar as a quoted CSS string in which every character that could end the string, the
/// declaration or the element is a hexadecimal escape; because the analysis does not look inside CSS, a string can still stand where CSS reads it as
/// a URL (<c>url(</c>, <c>@import</c>, <c>image-set(</c>), so a string that the URL policy would refuse as a resource URL is dropped with <c>PS3002</c>.
/// Every helper's result is then escaped for the context of the tag.
/// </para>
/// </remarks>
internal sealed class TemplateRenderer
{
    private readonly TemplateRenderInput _input;

    private readonly TemplateRenderLimits _limits;

    private readonly TextWriter _output;

    private readonly StringBuilder _scratch = new();

    private long _bytes;

    private long _iterations;

    private long _steps;

    private TemplateRenderError? _error;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="input">The input of the render.</param>
    /// <param name="output">The writer.</param>
    public TemplateRenderer(TemplateRenderInput input, TextWriter output)
    {
        _input = input;
        _limits = input.Limits;
        _output = output;
    }

    /// <summary>Renders a template.</summary>
    /// <param name="root">The template.</param>
    /// <param name="error">The error, when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template rendered completely.</returns>
    public bool Run(SafeTemplate root, [NotNullWhen(false)] out TemplateRenderError? error)
    {
        bool ok = Walk(root);
        error = ok ? null : _error!; // every failing path sets the error
        return ok;
    }

    private static bool IsSrcset(HtmlValueContext context)
    {
        return context.AttributeName is "srcset" or "imagesrcset";
    }

    private static UrlUse UseOf(HtmlValueContext context)
    {
        if (context.Kind != HtmlValueContextKind.UrlAttributeValue || context.AttributeName is null)
        {
            return UrlUse.Link;
        }

        return IsSrcset(context) ? UrlUse.Resource : UrlPolicy.UseOfAttribute(context.AttributeName);
    }

    // Percent-encodes a URL (HtmlEscaper.AppendUrl) without the attribute escaping of '&'. Encoding an encoded URL again changes nothing.
    private static string EncodeUrl(string url)
    {
        if (url.Length == 0)
        {
            return url;
        }

        var sb = new StringBuilder(url.Length + 8);
        HtmlEscaper.AppendUrl(sb, url);
        return sb.Replace("&amp;", "&").ToString();
    }

    private static string KindName(WebValue value)
    {
        return value.Kind switch
        {
            WebValueKind.Null => "null",
            WebValueKind.Text => "text",
            WebValueKind.Number => "number",
            WebValueKind.Boolean => "Boolean",
            WebValueKind.Array => "array",
            WebValueKind.Object => "object",
            WebValueKind.TrustedHtml => "trusted HTML",
            WebValueKind.Resource => "output file",
            _ => "JSON text",
        };
    }

    private static bool TryStep(WebValue current, string name, out WebValue next)
    {
        if (current.Kind == WebValueKind.Object)
        {
            return current.TryGetMember(name, out next);
        }

        next = WebValue.Null;
        return false;
    }

    private static bool Lookup(IReadOnlyDictionary<string, WebValue>? storage, string name, out WebValue value)
    {
        if (storage is not null && storage.TryGetValue(name, out WebValue? found) && found is not null)
        {
            value = found;
            return true;
        }

        value = WebValue.Null;
        return false;
    }

    private bool Fail(SafeTemplate template, TemplatePosition at, string message, bool isLimitExceeded = false)
    {
        _error ??= new TemplateRenderError(template.Key, at, message, isLimitExceeded);
        return false;
    }

    private bool Miss(SafeTemplate template, TemplatePosition tag, TemplatePath path)
    {
        return Fail(template, tag, "Strict mode: the path '" + path + "' leads to no value.");
    }

    // ------------------------------------------------------------------ the walk

    private bool Walk(SafeTemplate root)
    {
        var stack = new Stack<Frame>();
        stack.Push(new Frame(root.Tree.Nodes, new Scope(_input.Model, null, -1, 0), root, 0));
        while (stack.Count > 0)
        {
            Frame frame = stack.Peek();
            if (frame.Next >= frame.Nodes.Length)
            {
                if (frame.Items is not null && frame.Scope.Index + 1 < frame.Items.ItemCount)
                {
                    // The next item of an #each.
                    int index = frame.Scope.Index + 1;
                    if (!CountIteration(frame.Template, frame.Section!.Position))
                    {
                        return false;
                    }

                    frame.Scope = new Scope(frame.Items.ItemAt(index), frame.Outer, index, frame.Items.ItemCount);
                    frame.Next = 0;
                    continue;
                }

                _ = stack.Pop();
                continue;
            }

            TemplateNode node = frame.Nodes[frame.Next++];
            _steps++;
            if (_steps > _limits.MaxSteps)
            {
                return Fail(
                    frame.Template,
                    node.Position,
                    string.Create(CultureInfo.InvariantCulture, $"The render visits more than {_limits.MaxSteps} tags and texts; partials or sections multiply the work too much."),
                    isLimitExceeded: true);
            }

            if ((_steps & 0xFFF) == 0)
            {
                _input.CancellationToken.ThrowIfCancellationRequested();
            }

            bool ok = node switch
            {
                TextNode text => Write(text.Text, frame.Template, text.Position),
                ValueNode value => RenderValue(value, frame),
                SectionNode section => EnterSection(section, frame, stack),
                PartialNode partial => EnterPartial(partial, frame, stack),
                _ => true, // a comment renders nothing
            };

            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private bool CountIteration(SafeTemplate template, TemplatePosition at)
    {
        _iterations++;
        if (_iterations > _limits.MaxIterations)
        {
            return Fail(
                template,
                at,
                string.Create(CultureInfo.InvariantCulture, $"The render runs more than {_limits.MaxIterations} '{{{{#each}}}}' iterations."),
                isLimitExceeded: true);
        }

        return true;
    }

    private bool EnterSection(SectionNode section, Frame frame, Stack<Frame> stack)
    {
        bool found = TryResolve(section.Path, frame.Scope, out WebValue value);
        if (!found && _input.Strict)
        {
            return Miss(frame.Template, section.Position, section.Path);
        }

        bool truthy = found && value.IsTruthy;
        switch (section.SectionKind)
        {
            case TemplateSectionKind.If:
                Push(stack, truthy ? section.Body : section.HasElse ? section.ElseBody : [], frame.Scope, frame);
                return true;
            case TemplateSectionKind.Inverted:
                Push(stack, truthy ? [] : section.Body, frame.Scope, frame);
                return true;
            case TemplateSectionKind.With:
                if (truthy)
                {
                    Push(stack, section.Body, new Scope(value, frame.Scope, -1, 0), frame);
                }

                return true;
            default:
                if (value.Kind != WebValueKind.Array)
                {
                    return !(found && _input.Strict && value.Kind != WebValueKind.Null)
                        || Fail(frame.Template, section.Position, "Strict mode: '{{#each " + section.Path + "}}' needs an array but the value is a " + KindName(value) + ".");
                }

                if (value.ItemCount == 0 || section.Body.IsEmpty)
                {
                    return true;
                }

                if (!CountIteration(frame.Template, section.Position))
                {
                    return false;
                }

                stack.Push(new Frame(section.Body, new Scope(value.ItemAt(0), frame.Scope, 0, value.ItemCount), frame.Template, frame.PartialDepth)
                {
                    Items = value,
                    Outer = frame.Scope,
                    Section = section,
                });
                return true;
        }
    }

    private static void Push(Stack<Frame> stack, ImmutableArray<TemplateNode> nodes, Scope scope, Frame from)
    {
        if (!nodes.IsDefaultOrEmpty)
        {
            stack.Push(new Frame(nodes, scope, from.Template, from.PartialDepth));
        }
    }

    private bool EnterPartial(PartialNode partial, Frame frame, Stack<Frame> stack)
    {
        SafeTemplate? template = _input.Partials?.Invoke(partial.Name);
        if (template is null)
        {
            return Fail(frame.Template, partial.Position, "There is no partial named '" + partial.Name + "'.");
        }

        if (frame.PartialDepth >= _limits.MaxPartialDepth)
        {
            return Fail(
                frame.Template,
                partial.Position,
                string.Create(CultureInfo.InvariantCulture, $"Partials are nested deeper than the limit of {_limits.MaxPartialDepth} levels."),
                isLimitExceeded: true);
        }

        if (!template.Tree.Nodes.IsEmpty)
        {
            stack.Push(new Frame(template.Tree.Nodes, frame.Scope, template, frame.PartialDepth + 1));
        }

        return true;
    }

    // ------------------------------------------------------------------ paths

    private bool TryResolve(TemplatePath path, Scope scope, out WebValue value)
    {
        value = WebValue.Null;
        WebValue current;
        switch (path.Root)
        {
            case TemplatePathRoot.Current:
                current = scope.Value;
                break;
            case TemplatePathRoot.Parent:
                if (scope.Parent is null)
                {
                    return false;
                }

                current = scope.Parent.Value;
                break;
            case TemplatePathRoot.Global:
                return Lookup(_input.Global, path.Segments[0], out value);
            case TemplatePathRoot.Local:
                return Lookup(_input.Local, path.Segments[0], out value);
            default:
                Scope? each = scope;
                while (each is not null && each.Index < 0)
                {
                    each = each.Parent;
                }

                if (each is null)
                {
                    return false;
                }

                value = path.Root switch
                {
                    TemplatePathRoot.Index => WebValue.From(each.Index),
                    TemplatePathRoot.First => WebValue.From(each.Index == 0),
                    _ => WebValue.From(each.Index == each.Count - 1),
                };
                return true;
        }

        foreach (string name in path.Segments)
        {
            if (!TryStep(current, name, out current))
            {
                return false;
            }
        }

        value = current;
        return true;
    }

    // ------------------------------------------------------------------ values

    private bool RenderValue(ValueNode node, Frame frame)
    {
        SafeTemplate template = frame.Template;
        if (!template.Contexts.TryGetContext(node, out HtmlValueContext context))
        {
            return Fail(template, node.Position, "The value has no HTML context; the template was not analyzed.");
        }

        bool found = TryResolve(node.Path, frame.Scope, out WebValue value);
        if (!found && _input.Strict)
        {
            return Miss(template, node.Position, node.Path);
        }

        if (node.IsRaw)
        {
            if (value.Kind == WebValueKind.Null)
            {
                return true;
            }

            if (!value.TryGetTrustedHtml(out TrustedHtml html))
            {
                return Fail(template, node.Position, "'{{{" + node.Path + "}}}' writes only trusted HTML, but the value is a " + KindName(value) + "; use '{{" + node.Path + "}}' to write it escaped.");
            }

            return Write(html.Html, template, node.Position);
        }

        string? payload;
        switch (node.Helper)
        {
            case TemplateHelper.Json:
                if (!TryJson(found ? value : null, template, node.Position, out payload))
                {
                    return false;
                }

                break;
            case TemplateHelper.Css:
                if (!TryCss(value, template, node, out payload))
                {
                    return false;
                }

                break;
            case TemplateHelper.Resource:
                if (!TryResource(value, found, template, node, out payload))
                {
                    return false;
                }

                break;
            default:
                if (!TryScalar(value, template, node, out payload))
                {
                    return false;
                }

                if (node.Helper == TemplateHelper.Url)
                {
                    payload = EncodeUrl(UrlPolicy.Filter(payload, UseOf(context), _input.Reporter) ?? string.Empty);
                }

                break;
        }

        _scratch.Clear();
        Escape(payload, node.Helper, context);
        string escaped = _scratch.ToString();
        return Write(escaped, template, node.Position);
    }

    // Escapes a value (after its helper) for its context into the scratch builder.
    private void Escape(string payload, TemplateHelper helper, HtmlValueContext context)
    {
        switch (context.Kind)
        {
            case HtmlValueContextKind.Text or HtmlValueContextKind.EscapableRawText:
                HtmlEscaper.AppendText(_scratch, payload);
                break;
            case HtmlValueContextKind.AttributeValue or HtmlValueContextKind.StyleAttributeValue:
                HtmlEscaper.AppendAttribute(_scratch, payload);
                EscapeQuote(context.Quote);
                break;
            case HtmlValueContextKind.UrlAttributeValue:
                string url = payload;
                if (helper == TemplateHelper.None && context.UrlPosition == UrlValuePosition.Start)
                {
                    url = UrlPolicy.Filter(url, UseOf(context), _input.Reporter) ?? string.Empty;
                }

                url = EncodeUrl(url);
                if (IsSrcset(context))
                {
                    url = url.Replace(",", "%2C", StringComparison.Ordinal);
                }

                HtmlEscaper.AppendAttribute(_scratch, url);
                EscapeQuote(context.Quote);
                break;
            case HtmlValueContextKind.ScriptJson:
                // The analysis admits only the json helper here; anything else would be written as a JSON string.
                _scratch.Append(helper == TemplateHelper.Json ? payload : HtmlEscaper.JsonString(payload));
                break;
            default:
                // A <style> body: the analysis admits only the css helper, whose output holds no '<'.
                _scratch.Append(helper == TemplateHelper.Css ? payload : HtmlEscaper.CssString(payload));
                break;
        }
    }

    // In a single-quoted attribute value the quote must not end the value; HtmlEscaper escapes only the double quote.
    private void EscapeQuote(char quote)
    {
        if (quote == '\'')
        {
            _ = _scratch.Replace("'", "&#39;");
        }
    }

    // The text form of a value; an array or an object has none and writes nothing (an error in strict mode).
    private bool TryScalar(WebValue value, SafeTemplate template, ValueNode node, out string text)
    {
        string? scalar = value.ScalarText();
        if (scalar is not null)
        {
            text = scalar;
            return true;
        }

        text = string.Empty;
        return !_input.Strict
            || Fail(template, node.Position, "Strict mode: the value at '" + node.Path + "' is an " + KindName(value) + ", which has no text form; use the json helper or a section.");
    }

    private bool TryResource(WebValue value, bool found, SafeTemplate template, ValueNode node, out string url)
    {
        url = string.Empty;
        if (!found)
        {
            return true;
        }

        string? path = _input.ResourcePath?.Invoke(value);
        if (path is null)
        {
            return !_input.Strict || Fail(template, node.Position, "Strict mode: no file is bound to the value at '" + node.Path + "'.");
        }

        url = EncodeUrl(WebResourceRegistry.RelativeUrl(_input.OutputPath, path));
        return true;
    }

    private bool TryCss(WebValue value, SafeTemplate template, ValueNode node, out string css)
    {
        css = string.Empty;
        if (value.Kind == WebValueKind.Null)
        {
            return true;
        }

        string? path = _input.ResourcePath?.Invoke(value);
        if (path is not null)
        {
            // The encoded URL holds no quote, backslash, white space or '<': all of them are percent-encoded.
            css = "url(\"" + EncodeUrl(WebResourceRegistry.RelativeUrl(_input.OutputPath, path)) + "\")";
            return true;
        }

        if (value.TryGetNumber(out double number))
        {
            css = WebValue.FormatNumber(number);
            return true;
        }

        if (!TryScalar(value, template, node, out string text))
        {
            return false;
        }

        if (value.ScalarText() is null)
        {
            return true;
        }

        UrlCheck check = UrlPolicy.Check(text, UrlUse.Resource);
        if (check.Verdict is UrlVerdict.ForbiddenScheme or UrlVerdict.ForbiddenData)
        {
            _ = UrlPolicy.Filter(text, UrlUse.Resource, _input.Reporter);
            return true;
        }

        css = HtmlEscaper.CssString(text);
        return true;
    }

    // Writes a value as JSON without recursion. A missing value is null. The text is built only up to the bytes left in the output.
    private bool TryJson(WebValue? value, SafeTemplate template, TemplatePosition at, out string json)
    {
        json = "null";
        if (value is null)
        {
            return true;
        }

        long budget = _limits.MaxOutputBytes - _bytes;
        var sb = new StringBuilder();
        var stack = new Stack<(WebValue Container, int Next)>();
        AppendJsonValue(sb, value, stack);
        while (stack.Count > 0)
        {
            if (sb.Length > budget)
            {
                return OutputLimit(template, at);
            }

            (WebValue container, int next) = stack.Pop();
            bool isArray = container.Kind == WebValueKind.Array;
            int count = isArray ? container.ItemCount : container.MemberCount;
            if (next >= count)
            {
                sb.Append(isArray ? ']' : '}');
                continue;
            }

            stack.Push((container, next + 1));
            if (next > 0)
            {
                sb.Append(',');
            }

            if (isArray)
            {
                AppendJsonValue(sb, container.ItemAt(next), stack);
            }
            else
            {
                KeyValuePair<string, WebValue> member = container.MemberAt(next);
                HtmlEscaper.AppendJsonString(sb, member.Key);
                sb.Append(':');
                AppendJsonValue(sb, member.Value, stack);
            }
        }

        if (sb.Length > budget)
        {
            return OutputLimit(template, at);
        }

        json = sb.ToString();
        return true;
    }

    private void AppendJsonValue(StringBuilder sb, WebValue value, Stack<(WebValue Container, int Next)> stack)
    {
        switch (value.Kind)
        {
            case WebValueKind.Null:
                sb.Append("null");
                break;
            case WebValueKind.Number or WebValueKind.Boolean:
                sb.Append(value.ScalarText());
                break;
            case WebValueKind.Json:
                sb.Append(value.HardenedJson);
                break;
            case WebValueKind.Resource:
                // The URL of the file relative to the file being rendered, or null for a file that is not registered in the output.
                string? path = _input.ResourcePath?.Invoke(value);
                if (path is null)
                {
                    sb.Append("null");
                }
                else
                {
                    HtmlEscaper.AppendJsonString(sb, EncodeUrl(WebResourceRegistry.RelativeUrl(_input.OutputPath, path)));
                }

                break;
            case WebValueKind.Array:
                sb.Append('[');
                stack.Push((value, 0));
                break;
            case WebValueKind.Object:
                sb.Append('{');
                stack.Push((value, 0));
                break;
            default:
                // Text and trusted HTML are JSON strings.
                HtmlEscaper.AppendJsonString(sb, value.ScalarText());
                break;
        }
    }

    // ------------------------------------------------------------------ output

    private bool Write(string text, SafeTemplate template, TemplatePosition at)
    {
        if (text.Length == 0)
        {
            return true;
        }

        // A UTF-16 unit is at least one byte of UTF-8, so a text longer than the bytes left is over the limit without counting.
        long left = _limits.MaxOutputBytes - _bytes;
        if (text.Length > left)
        {
            return OutputLimit(template, at);
        }

        long size = Encoding.UTF8.GetByteCount(text);
        if (size > left)
        {
            return OutputLimit(template, at);
        }

        _bytes += size;
        _output.Write(text);
        return true;
    }

    private bool OutputLimit(SafeTemplate template, TemplatePosition at)
    {
        return Fail(
            template,
            at,
            string.Create(CultureInfo.InvariantCulture, $"The output exceeds the limit of {_limits.MaxOutputBytes} bytes of UTF-8."),
            isLimitExceeded: true);
    }

    // The current value of a part of the template, the scope outside it, and for an #each item its position.
    private sealed class Scope
    {
        public Scope(WebValue value, Scope? parent, int index, int count)
        {
            Value = value;
            Parent = parent;
            Index = index;
            Count = count;
        }

        public WebValue Value { get; }

        public Scope? Parent { get; }

        // The position of the item in its #each, or -1 when the scope is not an #each item.
        public int Index { get; }

        public int Count { get; }
    }

    // A list of nodes being rendered. For an #each body it also holds the array, the scope around the #each and the section.
    private sealed class Frame
    {
        public Frame(ImmutableArray<TemplateNode> nodes, Scope scope, SafeTemplate template, int partialDepth)
        {
            Nodes = nodes;
            Scope = scope;
            Template = template;
            PartialDepth = partialDepth;
        }

        public ImmutableArray<TemplateNode> Nodes { get; }

        public int Next { get; set; }

        public Scope Scope { get; set; }

        public SafeTemplate Template { get; }

        public int PartialDepth { get; }

        public WebValue? Items { get; init; }

        public Scope? Outer { get; init; }

        public SectionNode? Section { get; init; }
    }
}
