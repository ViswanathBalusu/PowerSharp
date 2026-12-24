// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>What happened to one input of a batch (FR-LOW-032).</summary>
/// <param name="InputPath">The path as it was given.</param>
/// <param name="Result">What was written, or <see langword="null"/> when the input failed.</param>
/// <param name="ErrorCode">The code of the error, <c>PS3405</c> when the error has none of its own, or <see langword="null"/> when the input was converted.</param>
/// <param name="ErrorMessage">What went wrong, or <see langword="null"/>.</param>
public sealed record BatchItemResult(string InputPath, ConversionResult? Result, string? ErrorCode, string? ErrorMessage)
{
    /// <summary>Gets a value indicating whether the input was converted.</summary>
    public bool Succeeded => Result is not null;
}

/// <summary>What a batch did.</summary>
/// <param name="Items">One result for each input, in the order of the inputs.</param>
public sealed record BatchConversionResult(IReadOnlyList<BatchItemResult> Items);

/// <content>The conversion of many inputs.</content>
public static partial class Converter
{
    /// <summary>The greatest number of inputs of one batch (spec 34 section 10).</summary>
    public const int MaxBatchInputs = 100_000;

    /// <summary>
    /// Converts many files into a folder, up to <see cref="ConvertOptions.MaxDegreeOfParallelism"/> of them at the same time. An input that fails is told in its result and as <c>PS3405</c>;
    /// the others are converted all the same (FR-LOW-032).
    /// </summary>
    /// <param name="inputPaths">The paths of the files.</param>
    /// <param name="outputDirectory">The folder. An output has the name of its input with the extension of the format; of two inputs with the same name the second fails.</param>
    /// <param name="options">The options, with <see cref="ConvertOptions.Format"/>.</param>
    /// <param name="ct">Cancels the batch. What was converted before stays.</param>
    /// <returns>One result for each input.</returns>
    /// <exception cref="ArgumentException">The options have no format, a path is empty, or there are more than <see cref="MaxBatchInputs"/> inputs.</exception>
    /// <exception cref="OperationCanceledException">The batch was cancelled.</exception>
    public static BatchConversionResult ConvertBatch(IReadOnlyList<string> inputPaths, string outputDirectory, ConvertOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentException.ThrowIfNullOrEmpty(outputDirectory);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (options.Format is not { } format)
        {
            throw new ArgumentException("A batch needs ConvertOptions.Format.", nameof(options));
        }

        if (inputPaths.Count > MaxBatchInputs)
        {
            throw new ArgumentException("A batch has at most 100,000 inputs.", nameof(inputPaths));
        }

        string extension = ExportFormats.GetDefaultExtension(format);
        string[] outputs = new string[inputPaths.Count];
        bool[] taken = new bool[outputs.Length];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < outputs.Length; i++)
        {
            string stem = string.IsNullOrEmpty(inputPaths[i]) ? string.Empty : Path.GetFileNameWithoutExtension(inputPaths[i]);
            if (stem.Length == 0)
            {
                throw new ArgumentException("Every input is the path of a file.", nameof(inputPaths));
            }

            // Decided before anything runs, so that it does not depend on which input is faster.
            taken[i] = !used.Add(stem);
            outputs[i] = Path.Combine(outputDirectory, stem + extension);
        }

        var items = new BatchItemResult[outputs.Length];
        var sinks = new CollectingDiagnosticsSink[outputs.Length];
        _ = Parallel.For(0, outputs.Length, new ParallelOptions { MaxDegreeOfParallelism = options.MaxDegreeOfParallelism, CancellationToken = ct }, i =>
        {
            sinks[i] = new CollectingDiagnosticsSink();

            // The inputs are what runs at the same time, and not the slides of each of them as well.
            ConvertOptions own = options with { MaxDegreeOfParallelism = 1, Diagnostics = options.Diagnostics is null ? null : sinks[i] };
            items[i] = ConvertItem(inputPaths[i], outputs[i], taken[i], own, ct);
            if (!items[i].Succeeded)
            {
                new DiagnosticsReporter(sinks[i]).Report(DiagnosticDescriptors.BatchItemFailed, new DiagnosticLocation(PartName: Path.GetFileName(inputPaths[i])));
            }
        });
        if (options.Diagnostics is { } sink)
        {
            // In the order of the inputs, and one at a time.
            foreach (CollectingDiagnosticsSink collected in sinks)
            {
                foreach (Diagnostic diagnostic in collected.Diagnostics)
                {
                    _ = sink.Report(diagnostic);
                }
            }
        }

        return new BatchConversionResult(items);
    }

    private static BatchItemResult ConvertItem(string input, string output, bool taken, ConvertOptions options, CancellationToken ct)
    {
        if (taken)
        {
            return Failed("Another input of the batch has the same name.", null);
        }

        try
        {
            return new BatchItemResult(input, Convert(input, output, options, ct), null, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (PowerSharpException exception)
        {
            return Failed(exception.Message, exception.Code.ToString());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return Failed(exception.Message, null);
        }

        BatchItemResult Failed(string message, string? code)
        {
            return new BatchItemResult(input, null, code ?? DiagnosticDescriptors.BatchItemFailed.Code.ToString(), message);
        }
    }
}
