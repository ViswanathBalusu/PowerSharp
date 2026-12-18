// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The files that a web export produces and the binding of model objects to them (spec 30 section 3.6, FR-WEB-208). A file is registered under a
/// relative export path; the pipeline hands the files to a sink in registration order. A model object that is bound to a file, or a
/// <see cref="WebValue.Resource"/> value, is written by the <c>resource</c> and <c>css</c> helpers of a template as the URL of that file relative to
/// the file that the template writes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paths</b> follow <see cref="ExportPathValidator"/> (FR-PDF-008): relative, with forward slashes, without <c>..</c>, a root, a backslash, a
/// colon, a control character or a reserved device name. Two files must not have the same path. So that an export that works on one platform also
/// unpacks on every other, paths are compared without regard to case (<c>Image.png</c> and <c>image.png</c> are the same path), and a path must not
/// be both a file and the folder of another file (<c>a</c> and <c>a/b</c>). A path that breaks a rule is refused with <see cref="ArgumentException"/>
/// and registers nothing.
/// </para>
/// <para>
/// <b>Content.</b> Template files render when a sink asks for their bytes (see <see cref="WebExportPipeline"/>). The other files hold the memory or the
/// blob source that they were given and read it each time they are written; neither is copied, so the caller must not change the bytes or release
/// the source before the export has been saved. Media types are checked against the kind of file and written in lower case. Image, media and
/// font files must not be empty.
/// </para>
/// <para>The output is not thread-safe, and files are added before <see cref="WebExportPipeline.SaveAsync"/>: a file added during a save belongs to the next one.</para>
/// </remarks>
public sealed class WebOutput
{
    private const int TextChunkChars = 8 * 1024;

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private readonly WebExportPipeline _pipeline;

    private readonly List<WebOutputFile> _files = [];

    private readonly HashSet<WebOutputFile> _registered = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<object, WebOutputFile> _bindings = new(ReferenceEqualityComparer.Instance);

    internal WebOutput(WebExportPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        _pipeline = pipeline;
    }

    /// <summary>Gets the registered files in registration order, which is the order in which the sink receives them. The list is a copy; later registrations do not change it.</summary>
    public IReadOnlyList<WebOutputFile> Files => [.. _files];

    /// <summary>Gets the number of registered files.</summary>
    internal int Count => _files.Count;

    /// <summary>Tells whether a file is registered at a path.</summary>
    /// <param name="path">The path; a path that breaks the rules of <see cref="ExportPathValidator"/> is never registered, so the result is <see langword="false"/>. Case is ignored.</param>
    /// <returns><see langword="true"/> when a file has this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool Contains(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _paths.Contains(path);
    }

    /// <summary>
    /// Registers a file that renders a template with a model when it is written. The template is looked up when the file is written, so it may be added or
    /// replaced until then; a key that no template has fails the save with <c>PS3014</c>.
    /// </summary>
    /// <param name="path">The relative export path of the file; the media type follows its extension.</param>
    /// <param name="templateKey">The key of the template.</param>
    /// <param name="model">The model of the render; <c>this</c> at the top of the template.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, or the key is empty.</exception>
    public WebOutputFile AddTemplate(string path, string templateKey, WebValue model)
    {
        return Register(_pipeline.CreateTemplateFile(path, templateKey, model));
    }

    /// <summary>Registers an image file whose bytes are in memory.</summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="image">The bytes of the image; not copied, and not to be changed before the export is saved. They must not be empty.</param>
    /// <param name="mediaType">The media type of the image, <c>image/</c> followed by a subtype, for example <c>image/png</c>.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="mediaType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, the media type is not an image type, or the image is empty.</exception>
    public WebOutputFile AddImage(string path, ReadOnlyMemory<byte> image, string mediaType)
    {
        return AddBytes(path, image, NormalizeMediaType(mediaType, nameof(mediaType), IsImageType, "an image type (image/*)"), nameof(image));
    }

    /// <summary>Registers an image file that is read from a blob source when it is written.</summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="image">The source of the bytes; it must stay readable until the export is saved. It must not be empty.</param>
    /// <param name="mediaType">The media type of the image, <c>image/</c> followed by a subtype.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, the media type is not an image type, or the image is empty.</exception>
    public WebOutputFile AddImage(string path, IBlobSource image, string mediaType)
    {
        return AddBlob(path, image, NormalizeMediaType(mediaType, nameof(mediaType), IsImageType, "an image type (image/*)"), nameof(image));
    }

    /// <summary>Registers a media file (video, audio or a WebVTT caption track) whose bytes are in memory.</summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="media">The bytes of the media; not copied, and not to be changed before the export is saved. They must not be empty.</param>
    /// <param name="mediaType">The media type: <c>video/*</c>, <c>audio/*</c> or <c>text/vtt</c>.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="mediaType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, the media type is not a media type, or the media is empty.</exception>
    public WebOutputFile AddMedia(string path, ReadOnlyMemory<byte> media, string mediaType)
    {
        return AddBytes(path, media, NormalizeMediaType(mediaType, nameof(mediaType), IsMediaType, "video/*, audio/* or text/vtt"), nameof(media));
    }

    /// <summary>Registers a media file (video, audio or a WebVTT caption track) that is read from a blob source when it is written, so a large file is never held in memory by the export.</summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="media">The source of the bytes; it must stay readable until the export is saved. It must not be empty.</param>
    /// <param name="mediaType">The media type: <c>video/*</c>, <c>audio/*</c> or <c>text/vtt</c>.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, the media type is not a media type, or the media is empty.</exception>
    public WebOutputFile AddMedia(string path, IBlobSource media, string mediaType)
    {
        return AddBlob(path, media, NormalizeMediaType(mediaType, nameof(mediaType), IsMediaType, "video/*, audio/* or text/vtt"), nameof(media));
    }

    /// <summary>Registers a font file whose bytes are in memory (for example a subset that an exporter built).</summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="font">The bytes of the font file; not copied, and not to be changed before the export is saved. They must not be empty.</param>
    /// <param name="mediaType">The media type: <c>font/*</c>, <c>application/font-woff</c> or <c>application/vnd.ms-fontobject</c>.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="mediaType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, the media type is not a font type, or the font is empty.</exception>
    public WebOutputFile AddFont(string path, ReadOnlyMemory<byte> font, string mediaType)
    {
        return AddBytes(path, font, NormalizeMediaType(mediaType, nameof(mediaType), IsFontType, "a font type (font/*, application/font-woff or application/vnd.ms-fontobject)"), nameof(font));
    }

    /// <summary>
    /// Registers the font program of a face as it is, in the container that the face holds: <c>font/ttf</c> for TrueType outlines, <c>font/otf</c> for CFF
    /// and CFF2 outlines and <c>font/woff2</c> for a face that already is WOFF 2.0. The conversion to WOFF or WOFF2 (<c>HtmlFontEmbedding</c>) is done by the
    /// font embedding of the HTML exports, which registers the converted bytes with <see cref="AddFont(string, ReadOnlyMemory{byte}, string)"/>.
    /// </summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="font">The face; its program bytes are written without a copy.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken.</exception>
    public WebOutputFile AddFont(string path, IFontFaceRef font)
    {
        ArgumentNullException.ThrowIfNull(font);
        FontProgram program = font.Program;
        string mediaType = program.Format switch
        {
            FontProgramFormat.TrueType => "font/ttf",
            FontProgramFormat.Woff2 => "font/woff2",
            _ => "font/otf",
        };

        return AddBytes(path, program.Bytes, mediaType, nameof(font));
    }

    /// <summary>Registers a text file that is written as UTF-8 without a byte order mark; the line ends are those of the text.</summary>
    /// <param name="path">The relative export path of the file.</param>
    /// <param name="text">The text. A lone surrogate is written as U+FFFD. Its UTF-8 form must not exceed <see cref="WebTemplateLimits.MaxOutputBytes"/>.</param>
    /// <param name="mediaType">The media type of the text, <c>type/subtype</c> without parameters, for example <c>text/css</c>.</param>
    /// <returns>The registered file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path breaks the rules of <see cref="ExportPathValidator"/> or is taken, the media type is malformed, or the text is longer than the limit.</exception>
    public WebOutputFile AddText(string path, string text, string mediaType)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(text);
        string normalized = NormalizeMediaType(mediaType, nameof(mediaType), static _ => true, string.Empty);
        if (Encoding.UTF8.GetByteCount(text) > _pipeline.Options.Limits.MaxOutputBytes)
        {
            throw new ArgumentException("The text is longer than WebTemplateLimits.MaxOutputBytes in UTF-8.", nameof(text));
        }

        return Register(new WebOutputFile(path, normalized, (destination, ct) => WriteTextAsync(text, destination, ct)));
    }

    /// <summary>
    /// Binds a model object to a registered file, so that <c>{{resource name}}</c> and <c>{{css name}}</c> write the URL of the file where the object is
    /// the value. The object is identified by reference. Binding the same object to the same file again does nothing.
    /// </summary>
    /// <param name="file">A file registered in this output.</param>
    /// <param name="modelObject">
    /// The object: a <see cref="WebValue"/> of the model that was made for this purpose (a text, number, array, object, trusted HTML or JSON value), or any
    /// other object with an identity of its own that a custom engine passes to <see cref="GetResourcePath"/>. Not a string, not a value type, and not
    /// <see cref="WebValue.Null"/>, <see cref="WebValue.True"/> or <see cref="WebValue.False"/>, which every model shares.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The file is not registered in this output; the object has no identity of its own, is a resource value (which already stands for its file) or is bound to another file.</exception>
    public void BindResource(WebOutputFile file, object modelObject)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(modelObject);
        if (!_registered.Contains(file))
        {
            throw new ArgumentException("The file is not registered in this output.", nameof(file));
        }

        if (modelObject is WebValue value)
        {
            if (value.Kind is WebValueKind.Null or WebValueKind.Boolean)
            {
                throw new ArgumentException("WebValue.Null, True and False are shared by every model, so binding one would bind them all; bind a value of your own.", nameof(modelObject));
            }

            if (value.Kind == WebValueKind.Resource)
            {
                throw new ArgumentException("A resource value already stands for its file.", nameof(modelObject));
            }
        }
        else if (modelObject is string || modelObject.GetType().IsValueType)
        {
            throw new ArgumentException("A string or a value type has no identity of its own, so it cannot be bound; use a WebValue.", nameof(modelObject));
        }

        if (_bindings.TryGetValue(modelObject, out WebOutputFile? bound))
        {
            if (!ReferenceEquals(bound, file))
            {
                throw new ArgumentException("The object is bound to another file.", nameof(modelObject));
            }

            return;
        }

        _bindings.Add(modelObject, file);
    }

    /// <summary>Gets the path of the file that stands for an object.</summary>
    /// <param name="modelObject">An object that <see cref="BindResource"/> bound, or a <see cref="WebValue.Resource"/> value.</param>
    /// <returns>The export path of the file, with forward slashes; <see langword="null"/> when no file is bound to the object, or when a resource value stands for a file that is not registered in this output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelObject"/> is <see langword="null"/>.</exception>
    public string? GetResourcePath(object modelObject)
    {
        ArgumentNullException.ThrowIfNull(modelObject);
        if (modelObject is WebValue { Kind: WebValueKind.Resource } resource)
        {
            return resource.TryGetResource(out WebOutputFile? own) && _registered.Contains(own) ? own.Path : null;
        }

        return _bindings.TryGetValue(modelObject, out WebOutputFile? file) ? file.Path : null;
    }

    /// <summary>Registers a file at the end of the registration order after checking that its path is free.</summary>
    /// <param name="file">The file.</param>
    /// <returns><paramref name="file"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path of the file is taken.</exception>
    internal WebOutputFile Register(WebOutputFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string path = file.Path;
        ThrowIfTaken(path);
        _ = _paths.Add(path);
        for (int slash = path.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = path.IndexOf('/', slash + 1))
        {
            _ = _folders.Add(path[..slash]);
        }

        _files.Add(file);
        _ = _registered.Add(file);
        return file;
    }

    /// <summary>Gets the files that are registered now, in registration order.</summary>
    /// <returns>A new array.</returns>
    internal WebOutputFile[] Snapshot()
    {
        return [.. _files];
    }

    // A path is taken when a file has it, when it is the folder of a file, or when a folder of the path is a file.
    private void ThrowIfTaken(string path)
    {
        if (_paths.Contains(path))
        {
            throw new ArgumentException("A file with this path is already registered (paths are compared without regard to case).", nameof(path));
        }

        if (_folders.Contains(path))
        {
            throw new ArgumentException("The path is the folder of other registered files, so it cannot be a file.", nameof(path));
        }

        for (int slash = path.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = path.IndexOf('/', slash + 1))
        {
            if (_paths.Contains(path[..slash]))
            {
                throw new ArgumentException("A folder of the path is a registered file.", nameof(path));
            }
        }
    }

    private static bool IsImageType(string mediaType)
    {
        return mediaType.StartsWith("image/", StringComparison.Ordinal);
    }

    private static bool IsMediaType(string mediaType)
    {
        return mediaType.StartsWith("video/", StringComparison.Ordinal)
            || mediaType.StartsWith("audio/", StringComparison.Ordinal)
            || mediaType == "text/vtt";
    }

    private static bool IsFontType(string mediaType)
    {
        return mediaType.StartsWith("font/", StringComparison.Ordinal)
            || mediaType is "application/font-woff" or "application/vnd.ms-fontobject";
    }

    // A media type is "type/subtype" with two tokens (RFC 6838 restricted names) and no parameters; it is written in lower case.
    private static string NormalizeMediaType(string mediaType, string paramName, Func<string, bool> accepts, string expected)
    {
        ArgumentNullException.ThrowIfNull(mediaType, paramName);
        int slash = mediaType.IndexOf('/', StringComparison.Ordinal);
        if (slash <= 0 || mediaType.IndexOf('/', slash + 1) >= 0 || !IsToken(mediaType.AsSpan(0, slash)) || !IsToken(mediaType.AsSpan(slash + 1)))
        {
            throw new ArgumentException("The media type is not of the form type/subtype without parameters.", paramName);
        }

        string normalized = mediaType.ToLowerInvariant();
        if (!accepts(normalized))
        {
            throw new ArgumentException("The media type is not " + expected + ".", paramName);
        }

        return normalized;
    }

    private static bool IsToken(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || text.Length > 127 || !char.IsAsciiLetterOrDigit(text[0]))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('!' or '#' or '$' or '&' or '-' or '^' or '_' or '.' or '+'))
            {
                return false;
            }
        }

        return true;
    }

    private static async ValueTask WriteTextAsync(string text, Stream destination, CancellationToken ct)
    {
        // The writer keeps the state of its encoder, so a surrogate pair may be split between two chunks.
        using var writer = new StreamWriter(destination, s_utf8, 16 * 1024, leaveOpen: true);
        for (int offset = 0; offset < text.Length; offset += TextChunkChars)
        {
            ct.ThrowIfCancellationRequested();
            await writer.WriteAsync(text.AsMemory(offset, Math.Min(TextChunkChars, text.Length - offset)), ct).ConfigureAwait(false);
        }

        await writer.FlushAsync(ct).ConfigureAwait(false);
    }

    private static async ValueTask CopyBlobAsync(IBlobSource source, Stream destination, CancellationToken ct)
    {
        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            await destination.WriteAsync(memory, ct).ConfigureAwait(false);
            return;
        }

        Stream input = source.OpenRead();
        await using (input.ConfigureAwait(false))
        {
            await input.CopyToAsync(destination, ct).ConfigureAwait(false);
        }
    }

    private WebOutputFile AddBytes(string path, ReadOnlyMemory<byte> content, string mediaType, string contentParameter)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (content.IsEmpty)
        {
            throw new ArgumentException("The file has no content.", contentParameter);
        }

        return Register(new WebOutputFile(path, mediaType, (destination, ct) => destination.WriteAsync(content, ct)));
    }

    private WebOutputFile AddBlob(string path, IBlobSource source, string mediaType, string contentParameter)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(source, contentParameter);
        if (source.Length == 0)
        {
            throw new ArgumentException("The file has no content.", contentParameter);
        }

        return Register(new WebOutputFile(path, mediaType, (destination, ct) => CopyBlobAsync(source, destination, ct)));
    }
}
