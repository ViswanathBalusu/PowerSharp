// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using PowerSharp.Conversion.Export;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Conversion;

// Spec 34 section 3.2 fixes the overloads with optional parameters; their required parameters are of unrelated types.
#pragma warning disable RS0026

/// <summary>Converts presentations from one format to another in one call (spec 34 section 4.2).</summary>
/// <remarks>
/// The same input and options give the same bytes, whichever overload is used. Files are written under temporary names and moved to their places when all of them are complete, so
/// a conversion that fails or is cancelled leaves the folder as it was (FR-LOW-033). A loaded presentation is not changed.
/// </remarks>
/// <example>
/// <code>
/// Converter.Convert("deck.pptx", "deck.pdf");
/// </code>
/// </example>
public static partial class Converter
{
    private const string StreamOutput = "stream";

    /// <summary>Converts a file.</summary>
    /// <param name="inputPath">The path of the input. Its content decides its format.</param>
    /// <param name="outputPath">
    /// The path of the output, whose extension is the format unless <see cref="ConvertOptions.Format"/> is set. A format with one file for each slide writes to the folder of the
    /// path, with the names of <see cref="ConvertOptions.NamePattern"/>.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">A path is empty, or an option or a name is not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The selection names a slide that the presentation does not have.</exception>
    /// <exception cref="UnsupportedFormatException">No format is read or written with the extension.</exception>
    /// <exception cref="FeatureNotSupportedException">The format is out of scope, or it cannot hold the presentation and the loss policy of its options is to fail.</exception>
    /// <exception cref="IOException">An output exists and <see cref="ConvertOptions.Overwrite"/> is not set, or a file cannot be read or written.</exception>
    /// <exception cref="InvalidOperationException">No slide is selected that is not hidden.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static ConversionResult Convert(string inputPath, string outputPath, ConvertOptions? options = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(inputPath);
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        options ??= new ConvertOptions();
        return ToFiles(() => Presentation.Load(inputPath, options.Load), owns: true, outputPath, Path.GetFileNameWithoutExtension(inputPath), options, progress: null, ct);
    }

    /// <summary>Converts a stream.</summary>
    /// <param name="input">The input, read from its position. It is not closed.</param>
    /// <param name="output">The output. It is not closed.</param>
    /// <param name="format">The format to write. A format with one file for each slide needs a selection of one slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">An option is not valid, or names another format.</exception>
    /// <exception cref="FeatureNotSupportedException">The format cannot hold the presentation, and the loss policy of its options is to fail.</exception>
    /// <exception cref="InvalidOperationException">No slide is selected that is not hidden, or the format has several files for what is selected.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static ConversionResult Convert(Stream input, Stream output, ExportFormat format, ConvertOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        options ??= new ConvertOptions();
        return ToStream(() => Presentation.Load(input, options.Load), owns: true, output, format, options, progress: null, ct);
    }

    /// <summary>Writes a loaded presentation to a file.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="outputPath">The path of the output; see <see cref="Convert(string, string, ConvertOptions?, CancellationToken)"/>. Its name without the extension is <c>{name}</c> of the name pattern.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    public static ConversionResult Convert(Presentation presentation, string outputPath, ConvertOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        return ToFiles(() => presentation, owns: false, outputPath, Path.GetFileNameWithoutExtension(outputPath), options ?? new ConvertOptions(), progress: null, ct);
    }

    /// <summary>Writes a loaded presentation to a stream.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="output">The output. It is not closed.</param>
    /// <param name="format">The format to write. A format with one file for each slide needs a selection of one slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    public static ConversionResult Convert(Presentation presentation, Stream output, ExportFormat format, ConvertOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        return ToStream(() => presentation, owns: false, output, format, options ?? new ConvertOptions(), progress: null, ct);
    }

    /// <summary>Writes one file for each slide, with names that the caller gives.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="format">A format whose kind is <see cref="ExportFormatKind.PerSlide"/>.</param>
    /// <param name="outputDirectory">The folder of the files. It is made when it does not exist.</param>
    /// <param name="namer">Gives the name of the file of each slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">The format has one file for all slides, or a name is not one of a file in the folder.</exception>
    public static ConversionResult ConvertPerSlide(
        Presentation presentation, ExportFormat format, string outputDirectory, OutputNamer namer, ConvertOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentException.ThrowIfNullOrEmpty(outputDirectory);
        ArgumentNullException.ThrowIfNull(namer);
        if (ExportFormats.GetKind(format) != ExportFormatKind.PerSlide)
        {
            throw new ArgumentException("The format does not write one file for each slide.", nameof(format));
        }

        options = (options ?? new ConvertOptions()) with { Format = format };
        return ToFiles(() => presentation, owns: false, Path.Combine(outputDirectory, "slide" + ExportFormats.GetDefaultExtension(format)), "slide", options, progress: null, ct, namer);
    }

#pragma warning restore RS0026

    internal static ConversionResult ToFiles(
        Func<Presentation> load, bool owns, string outputPath, string baseName, ConvertOptions options, IProgress<ProgressInfo>? progress, CancellationToken ct, OutputNamer? namer = null)
    {
        long started = Stopwatch.GetTimestamp();
        options.Validate();
        ExportFormat format = options.Format ?? ExportFormats.FromExtension(Path.GetExtension(outputPath));
        string fullPath = Path.GetFullPath(outputPath);
        string fileName = Path.GetFileName(fullPath);
        bool perSlide = ExportFormats.GetKind(format) == ExportFormatKind.PerSlide;
        if (fileName.Length == 0)
        {
            throw new ArgumentException("The path of the output has no file name.", nameof(outputPath));
        }

        using var files = new AtomicOutputSet(Path.GetDirectoryName(fullPath)!, options.Overwrite);
        if (!perSlide && format != ExportFormat.Xaml)
        {
            files.ThrowIfTaken(fileName);
        }

        ct.ThrowIfCancellationRequested();
        Presentation presentation = load();
        try
        {
            IReadOnlyList<int> positions = FormatDispatch.Select(presentation, format, options);
            Dictionary<int, string>? names = perSlide ? NamesOf(presentation, format, positions, baseName, options, namer, files) : null;
            var sink = new CollectingDiagnosticsSink();
            IDiagnosticsSink all = options.Diagnostics is { } also ? DiagnosticsSinks.Composite(sink, also) : sink;
            options.ReportIgnored(format, all);
            var target = new DispatchTarget(files, fileName, all)
            {
                NameOf = names is null ? null : (_, position) => names[position],
                Progress = progress,
            };
            DispatchResult result = FormatDispatch.Write(presentation, format, positions, target, options, ct);
            ct.ThrowIfCancellationRequested();
            files.Commit();
            return new ConversionResult(files.Targets, result.PageCount, Stopwatch.GetElapsedTime(started), sink.Summarize());
        }
        finally
        {
            if (owns)
            {
                presentation.Dispose();
            }
        }
    }

    // All names come before the first slide is drawn, so that a name that cannot be used or is taken costs no time (FR-LOW-025).
    internal static Dictionary<int, string> NamesOf(
        Presentation presentation, ExportFormat format, IReadOnlyList<int> positions, string baseName, ConvertOptions options, OutputNamer? namer, AtomicOutputSet files)
    {
        var names = new Dictionary<int, string>(positions.Count);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string extension = ExportFormats.GetDefaultExtension(format)[1..];
        foreach (int position in positions)
        {
            var context = new SlideOutputContext(presentation.Slides[position - 1], position - 1, position, format, baseName, extension);
            string name = OutputNaming.NameOf(context, options.NamePattern, namer);
            if (!used.Add(name))
            {
                throw new ArgumentException("Two slides have the same output name; use {number}, {index} or {id} in the name pattern.", nameof(options));
            }

            files.ThrowIfTaken(name);
            names.Add(position, name);
        }

        return names;
    }

    internal static ConversionResult ToStream(
        Func<Presentation> load, bool owns, Stream output, ExportFormat format, ConvertOptions options, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        long started = Stopwatch.GetTimestamp();
        options.Validate();
        if (options.Format is { } other && other != format)
        {
            throw new ArgumentException("The options name another format than the call.", nameof(options));
        }

        ct.ThrowIfCancellationRequested();
        Presentation presentation = load();
        try
        {
            IReadOnlyList<int> positions = FormatDispatch.Select(presentation, format, options);
            if (positions.Count > 1 && ExportFormats.GetKind(format) == ExportFormatKind.PerSlide)
            {
                throw new InvalidOperationException("The format writes one file for each slide, and a stream takes one: select one slide, or give a path.");
            }

            var sink = new CollectingDiagnosticsSink();
            IDiagnosticsSink all = options.Diagnostics is { } also ? DiagnosticsSinks.Composite(sink, also) : sink;
            options.ReportIgnored(format, all);
            var target = new DispatchTarget(new SingleOutput(output), "output" + ExportFormats.GetDefaultExtension(format), all) { Progress = progress };
            DispatchResult result = FormatDispatch.Write(presentation, format, positions, target, options, ct);
            return new ConversionResult([StreamOutput], result.PageCount, Stopwatch.GetElapsedTime(started), sink.Summarize());
        }
        finally
        {
            if (owns)
            {
                presentation.Dispose();
            }
        }
    }

    /// <summary>A format writes several files, and there is place for one.</summary>
    internal sealed class SeveralFilesException() : InvalidOperationException("The format writes several files for what is selected, and there is place for one: give a path.");

    /// <summary>An output of one file, which goes to a stream that stays open.</summary>
    internal sealed class SingleOutput(Stream stream) : IExportOutput
    {
        private bool _used;

        public Stream CreateFile(string relativePath, string contentType)
        {
            if (_used)
            {
                throw new SeveralFilesException();
            }

            _used = true;
            return new LimitedStream(stream);
        }

        public bool Exists(string relativePath)
        {
            return false;
        }
    }
}
