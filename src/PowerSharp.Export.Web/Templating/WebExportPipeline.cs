// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The settings of a <see cref="WebExportPipeline"/> (spec 30 section 3.6, FR-WEB-211, FR-WEB-212). The record is immutable; change a copy with a
/// <c>with</c> expression.
/// </summary>
/// <remarks>
/// <see cref="EmbedImages"/>, <see cref="AnimateTransitions"/> and <see cref="AnimateShapes"/> are read by the standard model of T30.13.03 (FR-WEB-212);
/// the pipeline itself does not use them. <see cref="Strict"/> and <see cref="Runtime"/> go beyond the sketch of section 3.6: strict mode is the one
/// of FR-WEB-204, and the runtime options carry the sink for diagnostics (for example <c>PS3002</c> for a URL that the policy drops) and, as in every web
/// exporter, the progress receiver and the clock.
/// </remarks>
public sealed record WebPipelineOptions
{
    private IWebTemplateEngine _engine = SafeTemplateEngine.Instance;

    private WebTemplateLimits _limits = new();

    private ExportRuntimeOptions _runtime = new();

    /// <summary>
    /// Gets the engine that compiles the templates of the pipeline: <see cref="SafeTemplateEngine.Instance"/> by default, or an engine of the caller
    /// (FR-WEB-211). Templates that an agent request supplies always use the safe engine.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public IWebTemplateEngine Engine
    {
        get => _engine;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _engine = value;
        }
    }

    /// <summary>Gets a value indicating whether the standard model embeds images in the pages instead of linking files (FR-WEB-212).</summary>
    public bool EmbedImages { get; init; }

    /// <summary>Gets a value indicating whether the standard model carries the data of slide transitions (FR-WEB-212). The default is <see langword="true"/>.</summary>
    public bool AnimateTransitions { get; init; } = true;

    /// <summary>Gets a value indicating whether the standard model carries the data of shape animations (FR-WEB-212). The default is <see langword="true"/>.</summary>
    public bool AnimateShapes { get; init; } = true;

    /// <summary>Gets the limits of templates and renders (FR-WEB-206). The default is <c>new WebTemplateLimits()</c>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public WebTemplateLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether a path that leads nowhere, an array or an object written as text, a value that is not an array in
    /// <c>{{#each}}</c> and a <c>resource</c> without a bound file fail with <c>PS3014</c> instead of rendering as nothing (FR-WEB-204). The default is <see langword="false"/>.
    /// </summary>
    public bool Strict { get; init; }

    /// <summary>Gets the runtime settings of the export: the diagnostics sink, the progress receiver and the clock. The default is <c>new ExportRuntimeOptions()</c>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ExportRuntimeOptions Runtime
    {
        get => _runtime;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _runtime = value;
        }
    }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A limit is out of range; <see cref="ArgumentException.ParamName"/> names the property of <see cref="WebTemplateLimits"/>.</exception>
    public void Validate()
    {
        Limits.Validate();
    }
}

/// <summary>
/// Takes the files of a web export (spec 30 section 3.6, FR-WEB-200, FR-WEB-210). A sink is called once for each file, in registration order, and calls
/// <see cref="WebOutputFile.WriteAsync"/> to take its bytes; <c>WebOutputSinks.To</c> (T30.13.02) makes a sink that writes to an export output.
/// </summary>
public interface IWebOutputSink
{
    /// <summary>Takes one file.</summary>
    /// <param name="file">The file. Its bytes are produced when the sink calls <see cref="WebOutputFile.WriteAsync"/>.</param>
    /// <param name="ct">The token that cancels the export.</param>
    /// <returns>A task that completes when the sink has taken the file.</returns>
    ValueTask SaveAsync(WebOutputFile file, CancellationToken ct);
}

/// <summary>
/// The web templating pipeline (spec 30 section 3.6, section 6.9, FR-WEB-200): the named templates, the storage that all templates share and the files
/// to produce, rendered by an engine and handed to a sink. Built-in HTML exports and custom site layouts use the same pipeline (FR-WEB-207).
/// </summary>
/// <remarks>
/// <para>
/// <b>Flow.</b> Fill <see cref="Templates"/> (each template is compiled when it is added) and <see cref="Global"/>, register files, then call
/// <see cref="SaveAsync"/>. The sink receives each file once, in registration order. A file that comes from a template is rendered when the sink asks
/// for its bytes, into a buffer that holds that one file, and the bytes go to the destination only when the render is complete: a render that fails
/// writes nothing, and at most one file's text is in memory at a time (the limit of one file is <see cref="WebTemplateLimits.MaxOutputBytes"/>).
/// Templates are UTF-8 without a byte order mark and use LF as the line end of the writer.
/// </para>
/// <para>
/// <b>Seam for T30.13.02.</b> The output registry (<c>WebOutput</c>) and the resource binding are added by the next task. Until then the pipeline
/// offers internal members to it: <see cref="AddFile"/>, <see cref="CreateTemplateFile"/> and <see cref="ResourcePathLookup"/>.
/// </para>
/// <para>The pipeline is not thread-safe, and one <see cref="SaveAsync"/> runs at a time.</para>
/// </remarks>
public sealed class WebExportPipeline
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private readonly List<WebOutputFile> _files = [];

    private readonly TemplateRenderLimits _renderLimits;

    /// <summary>Initializes a pipeline.</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="WebPipelineOptions"/>.</param>
    /// <exception cref="ArgumentException">A limit of the options is out of range (<see cref="WebPipelineOptions.Validate"/>).</exception>
    public WebExportPipeline(WebPipelineOptions? options = null)
    {
        WebPipelineOptions effective = options ?? new WebPipelineOptions();
        effective.Validate();
        Options = effective;
        Reporter = new DiagnosticsReporter(effective.Runtime.Diagnostics ?? DiagnosticsSinks.Null);
        _renderLimits = effective.Limits.ToRenderLimits();
        Templates = new WebTemplateSet(effective.Engine, effective.Limits, Reporter);
        Global = new WebStorage();
    }

    /// <summary>Gets the named templates of the pipeline (the input).</summary>
    public WebTemplateSet Templates { get; }

    /// <summary>Gets the storage whose entries every template reads as <c>@global.name</c> (FR-WEB-209).</summary>
    public WebStorage Global { get; }

    /// <summary>Gets the options of the pipeline.</summary>
    internal WebPipelineOptions Options { get; }

    /// <summary>Gets the reporter of the pipeline, which reports compile and render errors and <c>PS3002</c> to the sink of <see cref="ExportRuntimeOptions.Diagnostics"/>.</summary>
    internal DiagnosticsReporter Reporter { get; }

    /// <summary>Gets or sets the lookup of the file bound to a model value (<c>WebOutput.GetResourcePath</c>), which the <c>resource</c> and <c>css</c> helpers use; <see langword="null"/> binds nothing.</summary>
    internal Func<WebValue, string?>? ResourcePathLookup { get; set; }

    /// <summary>Gets the number of registered files.</summary>
    internal int FileCount => _files.Count;

    /// <summary>
    /// Renders every registered file through the engine, one file at a time in registration order, and hands each file to the sink once (FR-WEB-200).
    /// </summary>
    /// <param name="sink">The sink that takes the files.</param>
    /// <param name="ct">The token that cancels the export; it is checked before each file and during each render.</param>
    /// <returns>A task that completes when the sink has taken every file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <see langword="null"/>.</exception>
    /// <exception cref="WebTemplateException">A template fails to render (<c>PS3014</c>) or exceeds a limit (<c>PS3016</c>); the files before it were handed to the sink, the failing one wrote nothing and the later ones are not handed over.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public ValueTask SaveAsync(IWebOutputSink sink, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sink);
        return SaveCoreAsync(sink, ct);
    }

    /// <summary>Registers a file at the end of the registration order. T30.13.02 replaces this with <c>WebOutput</c>, which also rejects duplicate paths.</summary>
    /// <param name="file">The file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
    internal void AddFile(WebOutputFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        _files.Add(file);
    }

    /// <summary>Makes the file that renders a template with a model when it is written (<c>WebOutput.AddTemplate</c>); it does not register the file.</summary>
    /// <param name="path">The relative export path of the file; the <c>resource</c> helper makes URLs relative to it.</param>
    /// <param name="templateKey">The key of the template. It is looked up when the file is written, so the template may be added or replaced until then.</param>
    /// <param name="model">The model of the render.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a relative export path, or the key is empty.</exception>
    internal WebOutputFile CreateTemplateFile(string path, string templateKey, WebValue model)
    {
        ArgumentException.ThrowIfNullOrEmpty(templateKey);
        ArgumentNullException.ThrowIfNull(model);
        ExportPathValidator.Validate(path, nameof(path));
        return new WebOutputFile(path, MediaTypeOf(path), (destination, ct) => WriteTemplateAsync(templateKey, model, path, destination, ct));
    }

    /// <summary>Renders a template to a writer.</summary>
    /// <param name="templateKey">The key of the template.</param>
    /// <param name="model">The model of the render.</param>
    /// <param name="outputPath">The export path of the file that the text is for.</param>
    /// <param name="output">The writer.</param>
    /// <param name="ct">The token that cancels the render.</param>
    /// <param name="local">The local storage of the render, or <see langword="null"/> for an empty one.</param>
    /// <exception cref="WebTemplateException">There is no template with the key (<c>PS3014</c>), the render fails (<c>PS3014</c>) or exceeds a limit (<c>PS3016</c>).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal void RenderTemplate(string templateKey, WebValue model, string outputPath, TextWriter output, CancellationToken ct, WebStorage? local = null)
    {
        ct.ThrowIfCancellationRequested();
        IWebTemplate? template = Templates.Find(templateKey);
        if (template is null)
        {
            WebTemplateException.Throw(Reporter, DiagnosticDescriptors.TemplateRenderError, templateKey, 0, 0, "There is no template with this key.");
        }

        var services = new WebRenderServices(Templates, _renderLimits, Options.Strict, Reporter, outputPath, ResourcePathLookup, ct);
        var context = new WebTemplateContext(model, Global, local ?? new WebStorage(), services);

        // The safe engine counts its own output; any other engine gets a writer that stops it at the output limit.
        TextWriter target = template is SafeWebTemplate ? output : new LimitedTextWriter(output, Options.Limits.MaxOutputBytes, Reporter, templateKey);
        template.Render(context, target);
        ct.ThrowIfCancellationRequested();
    }

    private static string MediaTypeOf(string path)
    {
        return Path.GetExtension(path).ToUpperInvariant() switch
        {
            ".HTML" or ".HTM" => "text/html",
            ".CSS" => "text/css",
            ".JS" or ".MJS" => "text/javascript",
            ".JSON" => "application/json",
            ".SVG" => "image/svg+xml",
            ".XML" => "application/xml",
            ".MD" => "text/markdown",
            _ => "text/plain",
        };
    }

    private async ValueTask SaveCoreAsync(IWebOutputSink sink, CancellationToken ct)
    {
        // The files that are registered when the save starts; a file registered during the save belongs to the next one.
        WebOutputFile[] files = [.. _files];
        foreach (WebOutputFile file in files)
        {
            ct.ThrowIfCancellationRequested();
            await sink.SaveAsync(file, ct).ConfigureAwait(false);
        }
    }

    private async ValueTask WriteTemplateAsync(string templateKey, WebValue model, string path, Stream destination, CancellationToken ct)
    {
        // The text is complete before the destination gets a byte, so a failed render leaves nothing behind.
        using var buffer = new ChunkedBuffer();
        using (var writer = new StreamWriter(buffer, s_utf8, 16 * 1024, leaveOpen: true) { NewLine = "\n" })
        {
            RenderTemplate(templateKey, model, path, writer, ct);
            writer.Flush();
        }

        await buffer.WriteToAsync(destination, ct).ConfigureAwait(false);
    }
}

/// <summary>
/// A write-only stream that keeps its bytes in chunks below the large-object size, so a big file needs no doubling of one array and no limit of
/// 2 GiB.
/// </summary>
internal sealed class ChunkedBuffer : Stream
{
    private const int ChunkSize = 80 * 1024;

    private readonly List<byte[]> _chunks = [];

    private int _lastUsed;

    private long _length;

    /// <inheritdoc />
    public override bool CanRead => false;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => _length;

    /// <inheritdoc />
    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(new ReadOnlySpan<byte>(buffer, offset, count));
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            if (_chunks.Count == 0 || _lastUsed == ChunkSize)
            {
                _chunks.Add(new byte[ChunkSize]);
                _lastUsed = 0;
            }

            int count = Math.Min(buffer.Length, ChunkSize - _lastUsed);
            buffer[..count].CopyTo(_chunks[^1].AsSpan(_lastUsed));
            _lastUsed += count;
            _length += count;
            buffer = buffer[count..];
        }
    }

    /// <summary>Writes the bytes to a stream, one chunk at a time.</summary>
    /// <param name="destination">The stream.</param>
    /// <param name="ct">The token that cancels the write between chunks.</param>
    /// <returns>A task that completes when every byte is written.</returns>
    public async ValueTask WriteToAsync(Stream destination, CancellationToken ct)
    {
        for (int i = 0; i < _chunks.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            int used = i == _chunks.Count - 1 ? _lastUsed : ChunkSize;
            await destination.WriteAsync(_chunks[i].AsMemory(0, used), ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Forwards text to a writer and fails with <c>PS3016</c> when more than a number of UTF-8 bytes have been written (FR-WEB-206). The pipeline puts it
/// in front of the writer of an engine that does not count its own output.
/// </summary>
internal sealed class LimitedTextWriter : TextWriter
{
    private readonly TextWriter _inner;

    private readonly long _maxBytes;

    private readonly DiagnosticsReporter _reporter;

    private readonly string _templateKey;

    private long _bytes;

    private bool _pendingHighSurrogate;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The writer that takes the text; it is not disposed.</param>
    /// <param name="maxBytes">The most UTF-8 bytes that may be written.</param>
    /// <param name="reporter">The reporter of <c>PS3016</c>.</param>
    /// <param name="templateKey">The key of the template that writes, for the error.</param>
    public LimitedTextWriter(TextWriter inner, long maxBytes, DiagnosticsReporter reporter, string templateKey)
        : base(CultureInfo.InvariantCulture)
    {
        _inner = inner;
        _maxBytes = maxBytes;
        _reporter = reporter;
        _templateKey = templateKey;

        // The same line end as the writer of the output, whatever the platform.
        NewLine = "\n";
    }

    /// <inheritdoc />
    public override Encoding Encoding => Encoding.UTF8;

    /// <inheritdoc />
    public override void Write(char value)
    {
        Count([value]);
        _inner.Write(value);
    }

    /// <inheritdoc />
    public override void Write(char[] buffer, int index, int count)
    {
        Count(new ReadOnlySpan<char>(buffer, index, count));
        _inner.Write(buffer, index, count);
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<char> buffer)
    {
        Count(buffer);
        _inner.Write(buffer);
    }

    /// <inheritdoc />
    public override void Write(string? value)
    {
        if (value is null)
        {
            return;
        }

        Count(value);
        _inner.Write(value);
    }

    /// <inheritdoc />
    public override void Flush()
    {
        _inner.Flush();
    }

    // Counts the UTF-8 bytes of a text before it is written. A surrogate pair split between two writes is four bytes, not two of three.
    private void Count(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        long add = 0;
        if (_pendingHighSurrogate)
        {
            _pendingHighSurrogate = false;
            if (char.IsLowSurrogate(text[0]))
            {
                add += 4;
                text = text[1..];
            }
            else
            {
                add += 3;
            }
        }

        if (!text.IsEmpty && char.IsHighSurrogate(text[^1]))
        {
            _pendingHighSurrogate = true;
            text = text[..^1];
        }

        add += Encoding.UTF8.GetByteCount(text);
        _bytes += add;
        if (_bytes > _maxBytes)
        {
            WebTemplateException.Throw(
                _reporter,
                DiagnosticDescriptors.TemplateLimitExceeded,
                _templateKey,
                0,
                0,
                string.Create(CultureInfo.InvariantCulture, $"The output exceeds the limit of {_maxBytes} bytes of UTF-8."));
        }
    }
}
