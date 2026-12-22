// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.IO;

namespace PowerSharp.Export.Xps;

/// <summary>XPS export of presentations (spec 28 section 3.3, IR-XPS-001).</summary>
/// <remarks>
/// Text, pictures, layers and raster islands are not written by this version: a page that has them fails with
/// <see cref="NotSupportedException"/>. A failed export to a path leaves no file; a stream may hold the first part of a package.
/// </remarks>
#pragma warning disable RS0026 // spec 28 section 3.3: the stream and path overloads both take optional options and a token
public static class XpsExport
{
    /// <summary>Writes a presentation as an XPS package.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">The stream; it need not be seekable and is not closed.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="XpsExportException">The selection has no page (<c>PS2801</c>).</exception>
    /// <exception cref="NotSupportedException">A page uses a construct that cannot be written yet.</exception>
    public static XpsExportResult SaveAsXps(this Presentation presentation, Stream output, XpsExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        CheckStream(output);
        XpsExportOptions effective = options ?? new XpsExportOptions();
        return XpsExportPipeline.Export(presentation, output, effective, effective.Variant, extensionMismatch: false, ct);
    }

    /// <summary>Writes a presentation to a file, through a temporary file that replaces the target only on success.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="path">The target; the extension <c>.oxps</c> selects OpenXPS unless the options set a variant.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    public static XpsExportResult SaveAsXps(this Presentation presentation, string path, XpsExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        XpsExportOptions effective = options ?? new XpsExportOptions();
        effective.Validate();
        string extension = Path.GetExtension(path);
        bool isOpen = string.Equals(extension, ".oxps", StringComparison.OrdinalIgnoreCase);
        XpsVariant variant = isOpen && !effective.IsVariantSet ? XpsVariant.OpenXps : effective.Variant;
        bool mismatch = isOpen
            ? variant != XpsVariant.OpenXps
            : variant == XpsVariant.OpenXps && string.Equals(extension, ".xps", StringComparison.OrdinalIgnoreCase);
        XpsExportResult? result = null;
        AtomicFileWriter.Write(path, stream => result = XpsExportPipeline.Export(presentation, stream, effective, variant, mismatch, ct), ct);
        return result!;
    }

    /// <summary>Writes a presentation to a stream with asynchronous stream calls.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">The stream; nothing is written to it unless the export succeeds.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    public static ValueTask<XpsExportResult> SaveAsXpsAsync(this Presentation presentation, Stream output, XpsExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        CheckStream(output);
        XpsExportOptions effective = options ?? new XpsExportOptions();
        effective.Validate();
        return new ValueTask<XpsExportResult>(ExportBufferedAsync(presentation, output, effective, ct));
    }

    // The package is built in a temporary file, which the system deletes when it is closed, and then copied.
    private static async Task<XpsExportResult> ExportBufferedAsync(Presentation presentation, Stream output, XpsExportOptions options, CancellationToken ct)
    {
        string name = Path.Join(Path.GetTempPath(), "powersharp-" + Path.GetRandomFileName());
        var buffer = new FileStream(name, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        await using (buffer.ConfigureAwait(false))
        {
            XpsExportResult result = await Task.Run(() => XpsExportPipeline.Export(presentation, buffer, options, options.Variant, extensionMismatch: false, ct), ct).ConfigureAwait(false);
            buffer.Position = 0;
            await buffer.CopyToAsync(output, ct).ConfigureAwait(false);
            return result;
        }
    }

    private static void CheckStream(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(output));
        }
    }
}
