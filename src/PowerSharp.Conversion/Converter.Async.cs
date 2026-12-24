// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Conversion;

public static partial class Converter
{
    // Spec 34 section 3.2 fixes the optional parameters; the required ones are of unrelated types.
#pragma warning disable RS0026

    /// <summary>Converts a stream without holding the calling thread (FR-LOW-029).</summary>
    /// <param name="input">The input, read from its position. It is not closed.</param>
    /// <param name="output">The output. It is not closed. Nothing is written to it before the conversion is complete.</param>
    /// <param name="format">The format to write. A format with one file for each slide needs a selection of one slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="progress">Receives the progress, page by page, on the thread that converts; or <see langword="null"/>.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled; nothing was written to <paramref name="output"/>.</exception>
    public static async ValueTask<ConversionResult> ConvertAsync(
        Stream input, Stream output, ExportFormat format, ConvertOptions? options = null, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ConvertOptions used = options ?? new ConvertOptions();
        Presentation presentation = await Presentation.LoadAsync(input, used.Load, ct).ConfigureAwait(false);
        await using (presentation.ConfigureAwait(false))
        {
            using var memory = new MemoryStream();
            ConversionResult result = await RunAsync(() => ToStream(() => presentation, owns: false, memory, format, used, progress, ct), ct).ConfigureAwait(false);
            memory.Position = 0;
            await memory.CopyToAsync(output, ct).ConfigureAwait(false);
            return result;
        }
    }

    /// <summary>Converts a file without holding the calling thread (FR-LOW-029).</summary>
    /// <param name="inputPath">The path of the input.</param>
    /// <param name="outputPath">The path of the output; see <see cref="Convert(string, string, ConvertOptions?, CancellationToken)"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="progress">Receives the progress, page by page, on the thread that converts; or <see langword="null"/>.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled; there are no outputs.</exception>
    public static async ValueTask<ConversionResult> ConvertAsync(
        string inputPath, string outputPath, ConvertOptions? options = null, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(inputPath);
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        ConvertOptions used = options ?? new ConvertOptions();
        return await RunAsync(
            () => ToFiles(() => Presentation.Load(inputPath, used.Load), owns: true, outputPath, Path.GetFileNameWithoutExtension(inputPath), used, progress, ct), ct).ConfigureAwait(false);
    }

#pragma warning restore RS0026

    // The exporters compute; where the platform has no threads, or the host forbids them, they run on the thread of the caller.
    private static Task<ConversionResult> RunAsync(Func<ConversionResult> convert, CancellationToken ct)
    {
        return ParallelismPolicy.IsParallelismSupported ? Task.Run(convert, ct) : Task.FromResult(convert());
    }
}
