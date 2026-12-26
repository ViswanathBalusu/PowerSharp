// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.History;
using PowerSharp.Defaults;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.OutOfScope;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.RichText;

namespace PowerSharp;

// The entry points of the presentation (spec 01 section 5, spec 07 section 3.4, IR-ARC-007): Create, Load, LoadAsync,
// Inspect, Save, SaveAsync and disposal (T01.09.02).
//
// Load and Save choose a format, look up its reader or writer in the built-in FormatTable and call it; formats are
// never discovered by reflection. The format of a load is detected from the content (spec 06 FR-PKG-401);
// LoadOptions.Format, or the extension of the path, is a hint that a wrong content overrides with PS0719. The format
// of a save is the extension of the path or the format the caller passes. A format without a reader or writer raises
// UnsupportedFormatException; a format whose reader or writer has not landed yet raises FeatureNotSupportedException.
//
// Every public entry point has an internal overload that takes the FormatTable to use, so that tests route to fake
// readers and writers without mutable static state.
public sealed partial class Presentation : IDisposable, IAsyncDisposable
{
    // The most temporary file names a save to a path tries next to its target before it gives up (spec 05 section 6.8).
    private const int MaxTemporaryFileAttempts = 1000;

    // How often the system may refuse a file before the save gives up.
    private const int MaxRefusals = 8;

    private DeterministicIds? _ids;
    private bool _disposed;

    /// <summary>Initializes an empty presentation with the identifier service <paramref name="ids"/>.</summary>
    /// <param name="ids">The deterministic identifier service of the presentation (spec 07 section 6.10).</param>
    internal Presentation(DeterministicIds ids)
        : this()
    {
        ArgumentNullException.ThrowIfNull(ids);
        _ids = ids.AttachTo(this);
    }

    /// <summary>
    /// Gets the deterministic identifier service of the presentation (spec 07 section 6.10). <c>Create</c> and the format
    /// readers pass it to the constructor; a presentation made without one, such as by a test fake, seeds it from an
    /// empty main part on first use.
    /// </summary>
    internal DeterministicIds Ids => _ids ??= DeterministicIds.ForLoad(null, []).AttachTo(this);

    /// <summary>Gets a value indicating whether the presentation has been disposed.</summary>
    internal bool IsDisposed => _disposed;

    /// <summary>
    /// Creates a new presentation without slides (spec 07 FR-DOM-320): it has the master "PowerSharp" with eleven layouts and the default theme, or the content of
    /// <see cref="CreateOptions.Template"/>. Its identifier seed is
    /// <see cref="CreateOptions.IdSeed"/> when given, otherwise derived from <see cref="CreateOptions.TimeProvider"/>.
    /// </summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The new presentation.</returns>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid (<see cref="CreateOptions.Validate"/>).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The template is damaged or is not a presentation of the PPTX family.</exception>
    public static Presentation Create(CreateOptions? options = null)
    {
        CreateOptions effective = options ?? new CreateOptions();
        effective.Validate();
        Presentation presentation = DefaultTemplate.Create(effective);
        presentation.InitializeProperties(effective);
        presentation.ApplyCommentCreateOptions(effective);
        presentation.TextOptions = effective.Text;
        presentation.UseBuiltInDefaultTextStyle();
        if (effective.EnableHistory)
        {
            presentation.EnableHistory(effective.History);
        }

        if (effective.EnableOperationLog)
        {
            _ = presentation.EnableOperationLog(effective.OperationLog, effective.TimeProvider);
        }

        return presentation;
    }

    // The overloads of Load, Inspect and Save with an optional options parameter are fixed by spec 01 section 5 and spec 07
    // section 3.4. Their first parameters differ in type, so no call is ambiguous; RS0026 guards against adding optional
    // parameters to an existing API, which does not apply to a new one.
#pragma warning disable RS0026

    /// <summary>Loads the presentation stored in the file at <paramref name="path"/>.</summary>
    /// <param name="path">The path of the file. The file is opened for reading.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The loaded presentation.</returns>
    /// <remarks>
    /// With <see cref="SourceAccess.KeepOpen"/>, the default of <see cref="LoadOptions.SourceAccess"/>, a PPTX file stays open until the presentation is disposed, because
    /// parts that the model does not hold are read from it when they are needed; others can read it meanwhile. Saving to the same path with <c>Save</c> is
    /// supported. With <see cref="SourceAccess.CopyToTemp"/> and <see cref="SourceAccess.LoadIntoMemory"/> the file is closed before the method returns.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The content is no presentation format and neither <see cref="LoadOptions.Format"/> nor the extension of <paramref name="path"/>
    /// names one, or no reader is registered for the format.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The reader of the format is not implemented yet.</exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    public static Presentation Load(string path, LoadOptions? options = null)
    {
        return Load(path, options, FormatTable.BuiltIn);
    }

    /// <summary>Loads the presentation stored in <paramref name="stream"/>.</summary>
    /// <param name="stream">
    /// The readable stream, positioned at the start of the document. It is never closed. With <see cref="SourceAccess.KeepOpen"/>, the default of
    /// <see cref="LoadOptions.SourceAccess"/>, a seekable stream must stay open and unchanged until the presentation is disposed, because parts that the model does not
    /// hold are read from it when they are needed; a stream that cannot seek is copied first (PS0551).
    /// </param>
    /// <param name="options">
    /// The options, or <see langword="null"/> for the defaults. <see cref="LoadOptions.Format"/> is a hint; without it the format is
    /// detected from the content.
    /// </param>
    /// <returns>The loaded presentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The content is no presentation format and no <see cref="LoadOptions.Format"/> is given, or no reader is registered for the format.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The reader of the format is not implemented yet.</exception>
    public static Presentation Load(Stream stream, LoadOptions? options = null)
    {
        return Load(stream, options, FormatTable.BuiltIn);
    }

    /// <summary>Loads the presentation stored in <paramref name="data"/>.</summary>
    /// <param name="data">The bytes of the document. They are read, not copied, when they are backed by an array, and must not change until the presentation is disposed unless <see cref="LoadOptions.SourceAccess"/> asks for a copy.</param>
    /// <param name="options">
    /// The options, or <see langword="null"/> for the defaults. <see cref="LoadOptions.Format"/> is a hint; without it the format is
    /// detected from the content.
    /// </param>
    /// <returns>The loaded presentation.</returns>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The content is no presentation format and no <see cref="LoadOptions.Format"/> is given, or no reader is registered for the format.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The reader of the format is not implemented yet.</exception>
    public static Presentation Load(ReadOnlyMemory<byte> data, LoadOptions? options = null)
    {
        return Load(data, options, FormatTable.BuiltIn);
    }

    /// <summary>Loads the presentation stored in <paramref name="stream"/> asynchronously.</summary>
    /// <param name="stream">
    /// The readable stream, positioned at the start of the document. It is never closed. With <see cref="SourceAccess.KeepOpen"/>, the default of
    /// <see cref="LoadOptions.SourceAccess"/>, a seekable stream must stay open and unchanged until the presentation is disposed, because parts that the model does not
    /// hold are read from it when they are needed; a stream that cannot seek is copied first (PS0551).
    /// </param>
    /// <param name="options">
    /// The options, or <see langword="null"/> for the defaults. <see cref="LoadOptions.Format"/> is a hint; without it the format is
    /// detected from the content.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the load.</param>
    /// <returns>A task that completes with the loaded presentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The content is no presentation format and no <see cref="LoadOptions.Format"/> is given, or no reader is registered for the format.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The reader of the format is not implemented yet.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static ValueTask<Presentation> LoadAsync(Stream stream, LoadOptions? options = null, CancellationToken cancellationToken = default)
    {
        return LoadAsync(stream, options, FormatTable.BuiltIn, cancellationToken);
    }

    /// <summary>
    /// Reports what can be learned about the document in the file at <paramref name="path"/> without loading it (spec 07 FR-DOM-305 to
    /// FR-DOM-309): the format detected from the content, the encryption and protection flags, macro and signature presence, the slide count
    /// and size, and on request the content counts. Slide parts and document properties are not read; see <see cref="PresentationInfo"/>.
    /// </summary>
    /// <param name="path">
    /// The path of the file. The file is opened for reading and closed before the method returns; the operations of the result open it again.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The information about the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">The content is not a presentation format that PowerSharp reads.</exception>
    /// <exception cref="FeatureNotSupportedException">The inspector of the format is not implemented yet.</exception>
    /// <exception cref="CorruptDocumentException">The container of the document is damaged.</exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    public static PresentationInfo Inspect(string path, InspectOptions? options = null)
    {
        return Inspect(path, options, InspectorTable.BuiltIn);
    }

    /// <summary>
    /// Reports what can be learned about the document in <paramref name="stream"/> without loading it (spec 07 FR-DOM-305 to FR-DOM-309); see
    /// <see cref="Inspect(string, InspectOptions?)"/>.
    /// </summary>
    /// <param name="stream">
    /// The readable stream, positioned at the start of the document. It is not closed. A seekable stream at position 0 is read again by the
    /// operations of the result, so keep it open and unchanged while you use them; any other stream is copied into memory, within
    /// <c>MaxInputBytes</c>, and released when the method returns.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The information about the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">The content is not a presentation format that PowerSharp reads.</exception>
    /// <exception cref="FeatureNotSupportedException">The inspector of the format is not implemented yet.</exception>
    /// <exception cref="CorruptDocumentException">The container of the document is damaged.</exception>
    /// <exception cref="ResourceLimitExceededException">A stream that had to be copied is larger than <c>MaxInputBytes</c>.</exception>
    public static PresentationInfo Inspect(Stream stream, InspectOptions? options = null)
    {
        return Inspect(stream, options, InspectorTable.BuiltIn);
    }

    /// <summary>
    /// Writes a copy of the document in <paramref name="input"/> to <paramref name="output"/> in which only the document properties differ (spec 07
    /// FR-DOM-307): it reads the properties, calls <paramref name="edit"/> once with them, and writes the copy with the edited properties, without
    /// building the model. Every other part of the document is copied as it is; a property part that the edit makes necessary is added with its
    /// content-type and relationship entries.
    /// </summary>
    /// <param name="input">
    /// The readable stream, positioned at the start of the document. It is not closed. A seekable stream is read again, so keep it unchanged until
    /// the method returns; any other stream is copied into memory, within <c>MaxInputBytes</c>, and released when the method returns.
    /// </param>
    /// <param name="output">
    /// The writable stream that receives the copy at its current position. It is not closed. When the method throws it may hold a partial copy,
    /// which the caller discards. It must not be <paramref name="input"/>.
    /// </param>
    /// <param name="edit">The edit, which changes the properties it is given. It is called exactly once, before anything is written.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="input"/>, <paramref name="output"/> or <paramref name="edit"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="input"/> cannot be read, <paramref name="output"/> cannot be written or is <paramref name="input"/>, or
    /// <paramref name="options"/> is invalid.
    /// </exception>
    /// <exception cref="UnsupportedFormatException">
    /// The content is not a presentation format that PowerSharp reads, no updater is registered for the format, the encryption scheme is not
    /// supported (PS3207), or the document is rights managed (PS3206).
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The updater, the inspector or the decryptor of the format is not implemented yet.</exception>
    /// <exception cref="EncryptedDocumentException">The document is encrypted and no password was given in <paramref name="options"/> (FR-DOM-308).</exception>
    /// <exception cref="InvalidPasswordException">The document is encrypted and every password that was given was rejected.</exception>
    /// <exception cref="CorruptDocumentException">The container of the document is damaged.</exception>
    /// <exception cref="ResourceLimitExceededException">A stream that had to be copied is larger than <c>MaxInputBytes</c>.</exception>
    /// <remarks>
    /// A document that has digital signatures is updated, and the copy no longer validates: <c>PS0722</c> is reported (spec 07 section 8.3).
    /// </remarks>
    public static void UpdateProperties(Stream input, Stream output, Action<DocumentProperties> edit, UpdatePropertiesOptions? options = null)
    {
        UpdateProperties(input, output, edit, options, InspectorTable.BuiltIn, PropertyUpdaterTable.BuiltIn);
    }

    /// <summary>
    /// Saves the presentation to the file at <paramref name="path"/> in the format its extension names (spec 21
    /// FR-PPTX-003). The document is written to a temporary file in the same directory that replaces the target only
    /// when it is complete, so a failed save leaves the target unchanged (spec 05 section 6.8); the attributes and
    /// permissions of a replaced file are not kept.
    /// </summary>
    /// <param name="path">The path of the file to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The extension of <paramref name="path"/> names no native format, or no writer is registered for the format.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The writer of the format is not implemented yet, or the presentation would lose its encryption (<see cref="PowerSharp.Security.SecuritySettings"/>); nothing was written.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public void Save(string path, SaveOptions? options = null)
    {
        Save(path, options, FormatTable.BuiltIn);
    }

    /// <summary>Saves the presentation to <paramref name="stream"/> in <paramref name="format"/>.</summary>
    /// <param name="stream">The writable stream that receives the document. It is not closed.</param>
    /// <param name="format">The native format to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be written, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// <paramref name="format"/> is <see cref="DocumentFormat.Unknown"/>, or no writer is registered for it.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The writer of the format is not implemented yet, or the presentation would lose its encryption (<see cref="PowerSharp.Security.SecuritySettings"/>); nothing was written.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public void Save(Stream stream, DocumentFormat format, SaveOptions? options = null)
    {
        Save(stream, format, options, FormatTable.BuiltIn);
    }

#pragma warning restore RS0026

    /// <summary>Saves the presentation to <paramref name="stream"/> in <paramref name="format"/> asynchronously.</summary>
    /// <param name="stream">The writable stream that receives the document. It is not closed.</param>
    /// <param name="format">The native format to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the save.</param>
    /// <returns>A task that completes when the document has been written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be written, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// <paramref name="format"/> is <see cref="DocumentFormat.Unknown"/>, or no writer is registered for it.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The writer of the format is not implemented yet, or the presentation would lose its encryption (<see cref="PowerSharp.Security.SecuritySettings"/>); nothing was written.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public ValueTask SaveAsync(Stream stream, DocumentFormat format, SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        return SaveAsync(stream, format, options, FormatTable.BuiltIn, cancellationToken);
    }

    /// <summary>
    /// Releases the resources of the presentation: the source it was loaded from and its temporary files (spec 01
    /// section 6.5). Calling it more than once does nothing. A disposed presentation can no longer be saved.
    /// </summary>
    public void Dispose()
    {
        // The source package and the file under it go before the blob store, which can hold the copy that the package is read from (spec 01 section 6.5).
        _disposed = true;
        _vbaProjectReader?.Dispose();
        _releaseDetachedVbaProjects();

        _security?.Release();
        DisposeSource();
        DisposeBlobs();
    }

    /// <summary>Releases the resources of the presentation asynchronously; see <see cref="Dispose"/>.</summary>
    /// <returns>A task that completes when the resources have been released.</returns>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Loads the file at <paramref name="path"/> with the readers of <paramref name="formats"/>.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The readers to route to.</param>
    /// <returns>The loaded presentation.</returns>
    internal static Presentation Load(string path, LoadOptions? options, FormatTable formats)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(formats);
        LoadOptions effective = Resolve(options);
        return OperationTelemetry.Load(() => LoadFile(path, effective, formats));
    }

    private static Presentation LoadFile(string path, LoadOptions effective, FormatTable formats)
    {
        var stream = SourceFileStream.Open(path);
        Presentation presentation;
        try
        {
            DocumentFormat extension = FormatTable.FromExtension(path);
            DocumentFormat? hint = effective.Format ?? (extension == DocumentFormat.Unknown ? null : extension);
            DetectionResult detection = FormatDetector.Detect(stream);
            DocumentFormat format = ResolveFormat(hint, detection, effective) ?? FormatFromPath(path, "load");
            presentation = formats.GetReader(format).Read(stream, format, effective);
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        presentation.AdoptSourceStream(stream);
        return WithHistory(presentation, effective);
    }

    /// <summary>Loads <paramref name="stream"/> with the readers of <paramref name="formats"/>.</summary>
    /// <param name="stream">The readable stream.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The readers to route to.</param>
    /// <returns>The loaded presentation.</returns>
    internal static Presentation Load(Stream stream, LoadOptions? options, FormatTable formats)
    {
        RequireReadable(stream);
        ArgumentNullException.ThrowIfNull(formats);
        LoadOptions effective = Resolve(options);
        return OperationTelemetry.Load(() => LoadStream(stream, effective, formats));
    }

    private static Presentation LoadStream(Stream stream, LoadOptions effective, FormatTable formats)
    {
        DetectionResult detection = FormatDetector.Detect(stream);
        Stream source = detection.Replay ?? stream;
        DocumentFormat format = ResolveFormat(effective.Format, detection, effective) ?? ThrowUnrecognized(detection, effective);
        Presentation presentation = formats.GetReader(format).Read(source, format, effective);

        // The replay of a stream that cannot seek returns its buffer; the caller's stream stays open. Its content was copied by the reader.
        detection.Replay?.Dispose();
        return WithHistory(presentation, effective);
    }

    /// <summary>Loads <paramref name="data"/> with the readers of <paramref name="formats"/>.</summary>
    /// <param name="data">The bytes of the document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The readers to route to.</param>
    /// <returns>The loaded presentation.</returns>
    internal static Presentation Load(ReadOnlyMemory<byte> data, LoadOptions? options, FormatTable formats)
    {
        // The stream is not disposed: a loaded presentation can read from it later, and it holds nothing but a reference to the bytes.
        MemoryStream stream = MemoryMarshal.TryGetArray(data, out ArraySegment<byte> segment) && segment.Array is not null
            ? new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(data.ToArray(), writable: false);
        return Load(stream, options, formats);
    }

    /// <summary>Loads <paramref name="stream"/> asynchronously with the readers of <paramref name="formats"/>.</summary>
    /// <param name="stream">The readable stream.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The readers to route to.</param>
    /// <param name="cancellationToken">A token that cancels the load.</param>
    /// <returns>A task that completes with the loaded presentation.</returns>
    internal static ValueTask<Presentation> LoadAsync(Stream stream, LoadOptions? options, FormatTable formats, CancellationToken cancellationToken)
    {
        RequireReadable(stream);
        ArgumentNullException.ThrowIfNull(formats);
        LoadOptions effective = Resolve(options);
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<Presentation>(cancellationToken);
        }

        return OperationTelemetry.LoadAsync(() => LoadStreamAsync(stream, effective, formats, cancellationToken));
    }

    private static ValueTask<Presentation> LoadStreamAsync(Stream stream, LoadOptions effective, FormatTable formats, CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            return LoadUnseekableAsync(stream, effective, formats, cancellationToken);
        }

        DetectionResult detection = FormatDetector.Detect(stream);
        DocumentFormat format = ResolveFormat(effective.Format, detection, effective) ?? ThrowUnrecognized(detection, effective);
        ValueTask<Presentation> read = formats.GetReader(format).ReadAsync(stream, format, effective, cancellationToken);
        return NeedsNothingAfterRead(effective) ? read : ReadWithHistoryAsync(read, effective);
    }

    private static bool NeedsNothingAfterRead(LoadOptions options)
    {
        return !options.EnableHistory && !options.EnableOperationLog && options.DefaultTextLanguage is null && ReferenceEquals(options.Text, TextOptions.Default)
            && ReferenceEquals(options.Fonts, FontOptions.Default) && ReferenceEquals(options.TimeProvider, TimeProvider.System);
    }

    // A stream that cannot seek may refuse synchronous reads, so the prefix that detection looks at is read asynchronously and replayed.
    private static async ValueTask<Presentation> LoadUnseekableAsync(Stream stream, LoadOptions options, FormatTable formats, CancellationToken cancellationToken)
    {
        byte[] head = new byte[FormatDetector.MaxPrefixBytes];
        int length = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        DetectionResult detection = FormatDetector.Detect(head.AsSpan(0, length));
        DocumentFormat format = ResolveFormat(options.Format, detection, options) ?? ThrowUnrecognized(detection, options);
        var replay = new PrefixedStream(head.AsMemory(0, length), stream);
        await using (replay.ConfigureAwait(false))
        {
            Presentation presentation = await formats.GetReader(format).ReadAsync(replay, format, options, cancellationToken).ConfigureAwait(false);
            return WithHistory(presentation, options);
        }
    }

    // History and the operation log start when the load is complete, so that the work of the reader is not part of them (spec 38 section 6.5, spec 40 FR-ENH-260).
    private static Presentation WithHistory(Presentation presentation, LoadOptions options)
    {
        presentation.TimeProvider = options.TimeProvider;
        presentation.LoadedFonts = options.Fonts;
        presentation.TextOptions = options.DefaultTextLanguage is { } language ? options.Text with { DefaultLanguage = language } : options.Text;
        if (options.EnableHistory)
        {
            presentation.EnableHistory(options.History);
        }

        if (options.EnableOperationLog)
        {
            EmbeddedOperationLogPart.Restore(presentation, presentation.EnableOperationLog(options.OperationLog, options.TimeProvider));
        }

        return presentation;
    }

    private static async ValueTask<Presentation> ReadWithHistoryAsync(ValueTask<Presentation> read, LoadOptions options)
    {
        Presentation presentation = await read.ConfigureAwait(false);
        return WithHistory(presentation, options);
    }

    /// <summary>Saves the presentation to the file at <paramref name="path"/> with the writers of <paramref name="formats"/>.</summary>
    /// <param name="path">The path of the file to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The writers to route to.</param>
    internal void Save(string path, SaveOptions? options, FormatTable formats)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(formats);
        RequireWholeDocument();
        SaveOptions effective = Resolve(options);
        DocumentFormat format = FormatFromPath(path, "save");
        IPresentationWriter writer = formats.GetWriter(format);
        RequireEncryption(writer, format, effective);
        RequireSigning(writer, format, effective);
        OperationTelemetry.Save(this, format, () => SaveFile(path, writer, format, effective));
    }

    // Returns the size of the file.
    private long SaveFile(string path, IPresentationWriter writer, DocumentFormat format, SaveOptions effective)
    {
        FitText(effective, CancellationToken.None);
        RefreshModelPosters(CancellationToken.None);
        EmbedFonts(format, effective, CancellationToken.None);
        ReportPreservedContentDroppedBy(format, effective);
        ReportSignaturesDroppedBy(writer, effective);

        string target = Path.GetFullPath(path);
        FileStream file = CreateTemporaryFor(target);
        string temporary = file.Name;
        try
        {
            long length;
            using (FileStream stream = file)
            {
                writer.Write(this, stream, format, effective);
                stream.Flush(flushToDisk: true);
                length = stream.Length;
            }

            ReleaseSourceFile(target);
            MoveOver(temporary, target);
            return length;
        }
        catch
        {
            DeleteQuietly(temporary);
            throw;
        }
    }

    /// <summary>Saves the presentation to <paramref name="stream"/> with the writers of <paramref name="formats"/>.</summary>
    /// <param name="stream">The writable stream.</param>
    /// <param name="format">The native format to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The writers to route to.</param>
    internal void Save(Stream stream, DocumentFormat format, SaveOptions? options, FormatTable formats)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireWritable(stream);
        RequireWholeDocument();
        ArgumentNullException.ThrowIfNull(formats);
        SaveOptions effective = Resolve(options);
        IPresentationWriter writer = formats.GetWriter(format);
        RequireEncryption(writer, format, effective);
        RequireSigning(writer, format, effective);
        OperationTelemetry.Save(this, format, () =>
        {
            FitText(effective, CancellationToken.None);
            RefreshModelPosters(CancellationToken.None);
            EmbedFonts(format, effective, CancellationToken.None);
            ReportPreservedContentDroppedBy(format, effective);
            ReportSignaturesDroppedBy(writer, effective);
            var written = new WrittenBytes(stream);
            writer.Write(this, written.Stream, format, effective);
            return written.Count;
        });
    }

    /// <summary>Saves the presentation to <paramref name="stream"/> asynchronously with the writers of <paramref name="formats"/>.</summary>
    /// <param name="stream">The writable stream.</param>
    /// <param name="format">The native format to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="formats">The writers to route to.</param>
    /// <param name="cancellationToken">A token that cancels the save.</param>
    /// <param name="isCopyInMemory">
    /// Whether the library itself loads the document again from memory as a copy of this presentation. The caller then records in the copy that it was encrypted to OpenPGP recipients.
    /// </param>
    /// <returns>A task that completes when the document has been written.</returns>
    internal ValueTask SaveAsync(Stream stream, DocumentFormat format, SaveOptions? options, FormatTable formats, CancellationToken cancellationToken, bool isCopyInMemory = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireWritable(stream);
        RequireWholeDocument();
        ArgumentNullException.ThrowIfNull(formats);
        SaveOptions effective = Resolve(options);
        IPresentationWriter writer = formats.GetWriter(format);
        RequireEncryption(writer, format, effective, isCopyInMemory);
        RequireSigning(writer, format, effective);
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        var written = new WrittenBytes(stream);
        return OperationTelemetry.SaveAsync(
            this,
            format,
            () =>
            {
                FitText(effective, cancellationToken);
                RefreshModelPosters(cancellationToken);
                EmbedFonts(format, effective, cancellationToken);
                ReportPreservedContentDroppedBy(format, effective);
                ReportSignaturesDroppedBy(writer, effective);
                return writer.WriteAsync(this, written.Stream, format, effective, cancellationToken);
            },
            written);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the load left the content of the pages out (<see cref="LoadScope.PropertiesOnly"/>). Such a presentation is not
    /// saved, because the file it would write has empty slides.
    /// </summary>
    internal bool IsPartialLoad { get; set; }

    private void RequireWholeDocument()
    {
        if (IsPartialLoad)
        {
            throw new InvalidOperationException("A presentation that was loaded with LoadScope.PropertiesOnly has no slide content and cannot be saved; load it in full, or change the properties of the file with Presentation.UpdateProperties.");
        }
    }

    /// <summary>
    /// Creates the temporary file that a save to <paramref name="target"/> writes first: the target name with a counter,
    /// in the target's directory, the first that does not exist (spec 05 section 6.8; not random, constraint C8). The creation itself decides
    /// whether a name is free, so two saves to one target at the same time never have the same file.
    /// </summary>
    /// <param name="target">The full path of the target.</param>
    /// <returns>The open file; its <see cref="FileStream.Name"/> is the path.</returns>
    /// <exception cref="IOException">Every candidate name is taken.</exception>
    internal static FileStream CreateTemporaryFor(string target)
    {
        int refusals = 0;
        for (int counter = 1; counter <= MaxTemporaryFileAttempts; counter++)
        {
            string candidate = target + FormattableString.Invariant($".~{counter}.tmp");
            try
            {
                return new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException exception) when (IsNameTaken(exception) || File.Exists(candidate))
            {
                // Another save has the name, or had it a moment ago: the next number.
            }
            catch (UnauthorizedAccessException) when (++refusals < MaxRefusals)
            {
                // Windows refuses the name of a file that is being deleted until the last handle is closed.
            }
        }

        throw new IOException(FormattableString.Invariant($"No free temporary file name was found next to '{target}' after {MaxTemporaryFileAttempts} attempts."));
    }

    // Windows refuses to replace a file for a moment while another save replaces it, or while a virus scanner reads it. The waits add up to a quarter of a second.
    private static void MoveOver(string temporary, string target)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, target, overwrite: true);
                return;
            }
            catch (Exception exception) when (attempt < MaxRefusals && IsRefusedForNow(exception, target))
            {
                Thread.Sleep(1 << attempt);
            }
        }
    }

    // ERROR_SHARING_VIOLATION of Windows is an IOException, and ERROR_ACCESS_DENIED an UnauthorizedAccessException, as it is for a file that is write-protected or a folder.
    private static bool IsRefusedForNow(Exception exception, string target)
    {
        return exception is IOException { HResult: unchecked((int)0x80070020) }
            || (exception is UnauthorizedAccessException && File.Exists(target) && !File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly));
    }

    // ERROR_FILE_EXISTS and ERROR_ALREADY_EXISTS of Windows, EEXIST of Unix. The error itself has to say it, because the owner of the name can have moved its file by now.
    private static bool IsNameTaken(IOException exception)
    {
        return exception.HResult is unchecked((int)0x80070050) or unchecked((int)0x800700B7) or 17;
    }

    /// <summary>Inspects the file at <paramref name="path"/> with the inspectors of <paramref name="inspectors"/> (T07.15.04).</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="inspectors">The inspectors to route to.</param>
    /// <returns>The information about the document.</returns>
    internal static PresentationInfo Inspect(string path, InspectOptions? options, InspectorTable inspectors)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(inspectors);
        InspectOptions effective = options ?? new InspectOptions();
        effective.Validate();
        return PresentationInspection.Inspect(InspectionSource.ForFile(path), effective, inspectors);
    }

    /// <summary>Inspects <paramref name="stream"/> with the inspectors of <paramref name="inspectors"/> (T07.15.04).</summary>
    /// <param name="stream">The readable stream.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="inspectors">The inspectors to route to.</param>
    /// <returns>The information about the document.</returns>
    internal static PresentationInfo Inspect(Stream stream, InspectOptions? options, InspectorTable inspectors)
    {
        RequireReadable(stream);
        ArgumentNullException.ThrowIfNull(inspectors);
        InspectOptions effective = options ?? new InspectOptions();
        effective.Validate();
        return PresentationInspection.Inspect(InspectionSource.ForStream(stream), effective, inspectors);
    }

    /// <summary>Updates the properties of <paramref name="input"/> with the inspectors and updaters of the given tables (T07.15.05).</summary>
    /// <param name="input">The readable stream.</param>
    /// <param name="output">The writable stream.</param>
    /// <param name="edit">The edit.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="inspectors">The inspectors to route to.</param>
    /// <param name="updaters">The updaters to route to.</param>
    internal static void UpdateProperties(
        Stream input,
        Stream output,
        Action<DocumentProperties> edit,
        UpdatePropertiesOptions? options,
        InspectorTable inspectors,
        PropertyUpdaterTable updaters)
    {
        RequireReadable(input);
        RequireWritable(output);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(inspectors);
        ArgumentNullException.ThrowIfNull(updaters);
        if (ReferenceEquals(input, output))
        {
            throw new ArgumentException("The output must be another stream than the input.", nameof(output));
        }

        UpdatePropertiesOptions effective = options ?? new UpdatePropertiesOptions();
        effective.Validate();
        PropertyUpdater.Update(InspectionSource.ForStream(input), output, edit, effective, inspectors, updaters);
    }

    private static LoadOptions Resolve(LoadOptions? options)
    {
        LoadOptions effective = options ?? new LoadOptions();
        effective.Validate();
        return effective;
    }

    private static SaveOptions Resolve(SaveOptions? options)
    {
        SaveOptions effective = options ?? new SaveOptions();
        effective.Validate();
        return effective;
    }

    private static DocumentFormat FormatFromPath(string path, string operation)
    {
        DocumentFormat format = FormatTable.FromExtension(path);
        if (format == DocumentFormat.Unknown)
        {
            // FR-CMP-002, FR-CMP-011: a path that asks for an out-of-scope format (the .swf extension) fails with the alternatives of the register.
            if (operation == "save"
                && OutOfScopeRegister.TryFind(Path.GetExtension(path).TrimStart('.'), out OutOfScopeItem? refused)
                && refused.Kind == OutOfScopeKind.Format)
            {
                throw new UnsupportedFormatException(
                    refused.ExceptionCode(FormatErrorCodes.Write),
                    refused.RefusalMessage(FormattableString.Invariant($"Cannot save '{Path.GetFileName(path)}': {refused.Name} is out of scope ({refused.Reason})")));
            }

            throw new UnsupportedFormatException(
                operation == "save" ? FormatErrorCodes.Write : FormatErrorCodes.Read,
                FormattableString.Invariant(
                $"Cannot {operation} '{Path.GetFileName(path)}': its extension names no presentation format PowerSharp knows (.pptx, .pptm, .ppsx, .ppsm, .potx, .potm, .xml, .ppt, .pps, .pot, .odp, .otp, .fodp)."));
        }

        return format;
    }

    // The format a load reads the content as, or null when neither the content nor the hint names one. The content wins over the hint with
    // PS0719, except within one reader's family, where the reader checks the variant itself (spec 21, PS2118).
    private static DocumentFormat? ResolveFormat(DocumentFormat? hint, DetectionResult detection, LoadOptions options)
    {
        DocumentFormat? detected = FormatHint.FromDetected(detection.Format);
        if (detected == DocumentFormat.Ppt95)
        {
            // Detection sees only that there is no Current User stream. The PPT reader tells a damaged PowerPoint 97-2003 file, which it can recover (FR-PPT-026), from one of
            // PowerPoint 95, which it refuses with PS2218 (FR-PPT-381).
            detected = DocumentFormat.Ppt;
            hint = hint == DocumentFormat.Ppt95 ? null : hint;
        }

        if (detected is not { } actual || actual == DocumentFormat.Unknown)
        {
            // An encrypted container does not say what it holds: the container names the family.
            return hint ?? detection.Format switch
            {
                DetectedFormat.EncryptedOoxml => DocumentFormat.Pptx,
                DetectedFormat.EncryptedPpt => DocumentFormat.Ppt,
                _ => null,
            };
        }

        return hint is { } expected && (PptxVariants.IsPptxFamily(expected) && PptxVariants.IsPptxFamily(actual))
            ? expected
            : FormatHint.Resolve(hint, actual, options.Diagnostics.CreateReporter());
    }

    [DoesNotReturn]
    private static DocumentFormat ThrowUnrecognized(DetectionResult detection, LoadOptions options)
    {
        string content = detection.Format == DetectedFormat.Unknown ? "detection recognized no format" : "it is " + detection.Format.ToString();
        string message = "Cannot load the content: it is not a presentation format that PowerSharp reads (" + content + "). Set LoadOptions.Format when the format is known.";
        var exception = new UnsupportedFormatException(FormatErrorCodes.Read, message);
        options.Diagnostics.CreateReporter().ReportAndThrow(
            new Diagnostic { Code = FormatErrorCodes.Read, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = message },
            exception);
        throw exception;
    }

    private static void RequireReadable(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }
    }

    private static void RequireWritable(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream must be writable.", nameof(stream));
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Cleanup never throws (spec 05 section 6.7); the original exception is the one that matters.
        }
        catch (UnauthorizedAccessException)
        {
            // As above.
        }
    }
}
