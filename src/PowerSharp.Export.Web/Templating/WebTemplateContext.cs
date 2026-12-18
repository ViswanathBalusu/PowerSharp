// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// A template engine (spec 30 section 3.6, FR-WEB-211): it turns the text of a template into an <see cref="IWebTemplate"/>. The built-in engine is
/// <see cref="SafeTemplateEngine.Instance"/>; a caller can put its own into <see cref="WebPipelineOptions.Engine"/>. Templates that an agent request
/// supplies always use the safe engine.
/// </summary>
/// <remarks>
/// A custom engine owns the safety of its output: the contextual escaping, trusted HTML and URL rules of the safe engine apply only to it. The
/// pipeline checks the size of the template text and of each output file against <see cref="WebTemplateLimits"/> for every engine, but the limits
/// on partial depth, loop iterations and render steps are those of the safe engine.
/// </remarks>
public interface IWebTemplateEngine
{
    /// <summary>Compiles a template.</summary>
    /// <param name="key">The key under which the template is registered; it names the template in errors.</param>
    /// <param name="templateText">The text of the template.</param>
    /// <returns>The compiled template, which the pipeline renders any number of times.</returns>
    /// <exception cref="WebTemplateException">The template does not compile (<c>PS3015</c>) or exceeds a limit (<c>PS3016</c>); the exception carries the key, line and column.</exception>
    IWebTemplate Compile(string key, string templateText);
}

/// <summary>A compiled template (spec 30 section 3.6).</summary>
public interface IWebTemplate
{
    /// <summary>Renders the template.</summary>
    /// <param name="context">The model and the storage of the render.</param>
    /// <param name="output">The writer that takes the text of the file.</param>
    /// <exception cref="WebTemplateException">The render fails (<c>PS3014</c>) or exceeds a limit (<c>PS3016</c>).</exception>
    void Render(WebTemplateContext context, TextWriter output);
}

/// <summary>
/// What a template render reads (spec 30 section 3.6, FR-WEB-205, FR-WEB-209): the current model as a <see cref="WebValue"/>, the global storage
/// and the local storage of this render, and the output that holds the files and their bindings. There is no reflection: a template reaches values
/// only through <see cref="WebValue"/> trees and the two storages.
/// </summary>
public sealed class WebTemplateContext
{
    internal WebTemplateContext(WebValue model, WebStorage global, WebStorage local, WebRenderServices services)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(global);
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(services);
        Model = model;
        Global = global;
        Local = local;
        Services = services;
    }

    /// <summary>Gets the current model: the value that <c>this</c> stands for at the top of the template.</summary>
    public WebValue Model { get; }

    /// <summary>Gets the output of the pipeline: its files, and the bindings of model objects to files that the <c>resource</c> helper reads (FR-WEB-208).</summary>
    public WebOutput Output => Services.Output;

    /// <summary>Gets the storage that all renders of the pipeline share (<c>@global.name</c>).</summary>
    public WebStorage Global { get; }

    /// <summary>Gets the storage of this render of this file (<c>@local.name</c>); it is empty when the render starts.</summary>
    public WebStorage Local { get; }

    /// <summary>Gets the token that cancels the export. A custom engine checks it between steps.</summary>
    public CancellationToken CancellationToken => Services.CancellationToken;

    /// <summary>Gets what the renderer needs besides the model and the storage.</summary>
    internal WebRenderServices Services { get; }

    /// <summary>Makes a context for a part of the model; the storages and the settings stay the same.</summary>
    /// <param name="subModel">The model of the part.</param>
    /// <returns>The new context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="subModel"/> is <see langword="null"/>.</exception>
    public WebTemplateContext WithModel(WebValue subModel)
    {
        ArgumentNullException.ThrowIfNull(subModel);
        return new WebTemplateContext(subModel, Global, Local, Services);
    }
}

/// <summary>
/// The settings of one render that the safe engine reads from the context and that are not part of the public context: the templates that partials
/// come from, the limits, strict mode, the reporter, the path of the file being rendered and the output, whose <c>GetResourcePath</c> finds the file
/// bound to a model value (FR-WEB-208).
/// </summary>
internal sealed class WebRenderServices
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="templates">The templates of the pipeline, which <c>{{&gt; name}}</c> finds partials in.</param>
    /// <param name="renderLimits">The limits of the safe engine.</param>
    /// <param name="strict">Whether a miss is an error.</param>
    /// <param name="reporter">The reporter of the export.</param>
    /// <param name="outputPath">The export path of the file being rendered.</param>
    /// <param name="output">The output of the pipeline.</param>
    /// <param name="cancellationToken">The token that cancels the export.</param>
    public WebRenderServices(
        WebTemplateSet templates,
        TemplateRenderLimits renderLimits,
        bool strict,
        DiagnosticsReporter reporter,
        string outputPath,
        WebOutput output,
        CancellationToken cancellationToken)
    {
        Templates = templates;
        RenderLimits = renderLimits;
        Strict = strict;
        Reporter = reporter;
        OutputPath = outputPath;
        Output = output;
        ResourcePath = output.GetResourcePath;
        CancellationToken = cancellationToken;
    }

    /// <summary>Gets the templates of the pipeline.</summary>
    public WebTemplateSet Templates { get; }

    /// <summary>Gets the limits of the safe engine.</summary>
    public TemplateRenderLimits RenderLimits { get; }

    /// <summary>Gets a value indicating whether a miss is an error (<c>PS3014</c>).</summary>
    public bool Strict { get; }

    /// <summary>Gets the reporter of the export.</summary>
    public DiagnosticsReporter Reporter { get; }

    /// <summary>Gets the export path of the file being rendered.</summary>
    public string OutputPath { get; }

    /// <summary>Gets the output of the pipeline.</summary>
    public WebOutput Output { get; }

    /// <summary>Gets the lookup of the file bound to a model value: <see cref="WebOutput.GetResourcePath"/> of <see cref="Output"/>.</summary>
    public Func<WebValue, string?> ResourcePath { get; }

    /// <summary>Gets the token that cancels the export.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>Finds the compiled form of a partial; only templates of the safe engine can be partials of a safe template.</summary>
    /// <param name="key">The partial name, which is the key of a template.</param>
    /// <returns>The template, or <see langword="null"/> when there is none with that key or it was compiled by another engine.</returns>
    public SafeTemplate? FindPartial(string key)
    {
        return (Templates.Find(key) as SafeWebTemplate)?.Template;
    }
}
