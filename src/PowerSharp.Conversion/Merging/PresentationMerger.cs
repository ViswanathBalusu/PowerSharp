// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Conversion;

/// <summary>Puts the slides of several presentations into one (spec 34 section 4.3).</summary>
/// <remarks>
/// The sources are read in their order and are not changed. The result is based on the first of them, or on the template of <see cref="MergeFormatting.UseTemplate"/>, and has its
/// slide size and document properties; a source with a password as the first one gives a result with the same password. The same sources and options give the same bytes (FR-LOW-046).
/// </remarks>
/// <example>
/// <code>
/// PresentationMerger.Merge(["intro.pptx", "results.pptx"], "report.pptx");
/// </code>
/// </example>
public static class PresentationMerger
{
    /// <summary>The greatest number of sources of one merge (spec 34 section 8.2).</summary>
    public const int MaxMergeSources = 1000;

    // The two overloads of spec 34 section 3.2 have required parameters of unrelated types.
#pragma warning disable RS0026

    /// <summary>Merges presentations into a stream.</summary>
    /// <param name="sources">The sources, in the order of their slides in the result.</param>
    /// <param name="output">The output. It is not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the merge.</param>
    /// <returns>What was merged and written.</returns>
    /// <exception cref="ArgumentException">There is no source or there are more than <see cref="MaxMergeSources"/>, a source or an option is not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A selection names a slide that its source does not have.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static MergeResult Merge(IReadOnlyList<MergeSource> sources, Stream output, MergeOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        options = Check(sources, options);
        ExportFormat format = options.OutputFormat ?? options.Output?.Format ?? ExportFormat.Pptx;
        var merge = new Merger(options, ct);
        ConversionResult written = Converter.ToStream(() => merge.Run(sources), owns: true, output, format, (options.Output ?? new ConvertOptions()) with { Format = format }, progress: null, ct);
        return new MergeResult(merge.Results, written, merge.Warnings);
    }

    /// <summary>Merges files into a file.</summary>
    /// <param name="inputPaths">The paths of the sources, in the order of their slides in the result.</param>
    /// <param name="outputPath">The path of the output, whose extension is the format unless <see cref="MergeOptions.OutputFormat"/> is set; see <see cref="Converter"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the merge.</param>
    /// <returns>What was merged and written.</returns>
    /// <exception cref="ArgumentException">There is no source or there are more than <see cref="MaxMergeSources"/>, a path or an option is not valid.</exception>
    /// <exception cref="IOException">The output exists and may not be replaced, or a file cannot be read or written.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled; there are no outputs.</exception>
    public static MergeResult Merge(IReadOnlyList<string> inputPaths, string outputPath, MergeOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        return Merge([.. inputPaths.Select(static path => new MergeSource(path ?? throw new ArgumentException("A path is null.", nameof(inputPaths))))], outputPath, options, ct);
    }

    /// <summary>Merges presentations into a file.</summary>
    /// <param name="sources">The sources, in the order of their slides in the result.</param>
    /// <param name="outputPath">The path of the output; see <see cref="Merge(IReadOnlyList{string}, string, MergeOptions?, CancellationToken)"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the merge.</param>
    /// <returns>What was merged and written.</returns>
    public static MergeResult Merge(IReadOnlyList<MergeSource> sources, string outputPath, MergeOptions? options = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        options = Check(sources, options);
        var merge = new Merger(options, ct);
        ConvertOptions write = options.Output ?? new ConvertOptions();
        ConversionResult written = Converter.ToFiles(
            () => merge.Run(sources), owns: true, outputPath, Path.GetFileNameWithoutExtension(outputPath), write with { Format = options.OutputFormat ?? write.Format }, progress: null, ct);
        return new MergeResult(merge.Results, written, merge.Warnings);
    }

#pragma warning restore RS0026

    /// <summary>Merges presentations without writing the result.</summary>
    /// <param name="sources">The sources, in the order of their slides in the result.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults; those of the output are not used.</param>
    /// <param name="ct">The token that cancels the merge.</param>
    /// <returns>A new presentation, which the caller disposes. It can keep the file or stream of the first source open until then.</returns>
    /// <exception cref="ArgumentException">There is no source or there are more than <see cref="MaxMergeSources"/>, a source or an option is not valid.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static Presentation MergeToPresentation(IReadOnlyList<MergeSource> sources, MergeOptions? options = null, CancellationToken ct = default)
    {
        return new Merger(Check(sources, options), ct).Run(sources);
    }

    private static MergeOptions Check(IReadOnlyList<MergeSource> sources, MergeOptions? options)
    {
        ArgumentNullException.ThrowIfNull(sources);
        options ??= new MergeOptions();
        options.Validate();
        if (sources.Count is 0 or > MaxMergeSources)
        {
            throw new ArgumentException(FormattableString.Invariant($"A merge has from 1 to {MaxMergeSources} sources."), nameof(sources));
        }

        foreach (MergeSource source in sources)
        {
            ArgumentNullException.ThrowIfNull(source, nameof(sources));
            source.Validate();
        }

        return options;
    }

    // One merge: spec 34 section 6.3.
    private sealed class Merger(MergeOptions options, CancellationToken ct)
    {
        private readonly CollectingDiagnosticsSink _warnings = new();
        private readonly List<MergeSourceResult> _results = [];

        // The first slide and the name of each section of the result, when the sections of the sources are made again.
        private readonly List<(string Name, Slide First)> _sections = [];
        private readonly List<Slide?> _firstOfSource = [];
        private bool _hasSections;
        private bool _endsWithoutSection;
        private int _baseSections;

        public IReadOnlyList<MergeSourceResult> Results => _results;

        public IReadOnlyList<Diagnostic> Warnings => _warnings.Diagnostics;

        public Presentation Run(IReadOnlyList<MergeSource> sources)
        {
            Presentation? result = null;
            try
            {
                int next = 0;
                if (options.Formatting == MergeFormatting.UseTemplate)
                {
                    result = Presentation.Load(options.TemplatePath!, options.Load);
                    RemoveSlides(result, []);
                    result.Sections.Clear();
                }
                else
                {
                    result = Open(sources[0], mayChange: true, out _);
                    TakeBase(result, sources[0]);
                    next = 1;
                }

                for (int i = next; i < sources.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    Append(result, sources[i], i);
                }

                MakeSections(result);
                if (options.Output?.Diagnostics is { } sink)
                {
                    foreach (Diagnostic warning in _warnings.Diagnostics)
                    {
                        _ = sink.Report(warning);
                    }
                }

                return result;
            }
            catch
            {
                result?.Dispose();
                throw;
            }
        }

        // The first source stays what it is, without what the options leave out.
        private void TakeBase(Presentation result, MergeSource source)
        {
            RemoveSlides(result, Select(result, source));
            foreach (Slide slide in result.Slides)
            {
                if (!options.IncludeNotes)
                {
                    slide.RemoveNotes();
                }

                if (!options.IncludeComments)
                {
                    foreach (Comment comment in slide.Comments.ToArray())
                    {
                        comment.Remove();
                    }
                }
            }

            SlideLayout[] layouts = [.. result.Slides.Select(static slide => slide.Layout).OfType<SlideLayout>().Distinct()];
            _results.Add(new MergeSourceResult(source.NameOf(0), result.Slides.Count, layouts.Select(static layout => layout.Master).Distinct().Count(), 0, layouts.Length, 0, IsScaled: false));
            _firstOfSource.Add(result.Slides.Count == 0 ? null : result.Slides[0]);
            NoteSections(result, [.. result.Slides], [.. result.Slides]);
            _baseSections = _sections.Count;
        }

        private void Append(Presentation result, MergeSource source, int index)
        {
            string name = source.NameOf(index);
            Presentation from = Open(source, mayChange: false, out bool owned);
            try
            {
                bool scale = MergeScaler.IsNeeded(from, result.SlideSize, options.Scaling);
                if (scale)
                {
                    if (!owned)
                    {
                        from = MergeScaler.Copy(from, ct);
                        owned = true;
                    }

                    MergeScaler.Scale(from, result.SlideSize, options.Scaling, name, _warnings);
                }

                Slide[] slides = [.. Select(from, source).Select(position => from.Slides[position - 1])];
                ImportResult imported = result.Importer.ImportSlides(from, slides, result.Slides.Count, new CloneOptions
                {
                    Layout = options.Formatting == MergeFormatting.KeepSourceFormatting ? ImportLayoutPolicy.KeepSourceFormatting : ImportLayoutPolicy.MatchDestination,
                    IncludeNotes = options.IncludeNotes,
                    IncludeComments = options.IncludeComments,
                });
                foreach (Diagnostic warning in imported.Warnings)
                {
                    _ = _warnings.Report(warning);
                }

                _results.Add(new MergeSourceResult(
                    name, imported.Slides.Count, imported.ReusedMasters.Count, imported.CopiedMasters.Count, imported.ReusedLayouts.Count, imported.CopiedLayouts.Count, scale && slides.Length > 0));
                _firstOfSource.Add(imported.Slides.Count == 0 ? null : imported.Slides[0]);
                NoteSections(from, slides, imported.Slides);
            }
            finally
            {
                if (owned)
                {
                    from.Dispose();
                }
            }
        }

        // Opens a source. A loaded presentation is copied when the merge will change it.
        private Presentation Open(MergeSource source, bool mayChange, out bool owned)
        {
            owned = true;
            if (source.Presentation is { } loaded)
            {
                owned = mayChange;
                return mayChange ? MergeScaler.Copy(loaded, ct) : loaded;
            }

            LoadOptions load = options.Load ?? new LoadOptions();
            if (source.Password is { } password)
            {
                load = load with { Password = password };
            }

            return source.Path is { } path ? Presentation.Load(path, load) : Presentation.Load(source.Stream!, load);
        }

        private static IReadOnlyList<int> Select(Presentation presentation, MergeSource source)
        {
            return (source.Slides ?? SlideSelection.All).Resolve(presentation.Slides.Count);
        }

        private static void RemoveSlides(Presentation presentation, IReadOnlyList<int> keep)
        {
            var kept = new HashSet<int>(keep);
            for (int position = presentation.Slides.Count; position > 0; position--)
            {
                if (!kept.Contains(position))
                {
                    presentation.Slides.RemoveAt(position - 1);
                }
            }
        }

        // Remembers where the sections of a source begin among its copies.
        private void NoteSections(Presentation source, Slide[] slides, IReadOnlyList<Slide> copies)
        {
            if (copies.Count == 0)
            {
                return;
            }

            if (source.SectionsOrNull is not { Count: > 0 } sections)
            {
                // The slides of neighbours without sections stay together.
                if (!_endsWithoutSection)
                {
                    _sections.Add((SectionCollection.DefaultSectionName, copies[0]));
                    _endsWithoutSection = true;
                }

                return;
            }

            _endsWithoutSection = false;
            _hasSections = true;
            foreach (Section section in sections)
            {
                for (int i = 0; i < slides.Length; i++)
                {
                    if (ReferenceEquals(slides[i].Section, section))
                    {
                        _sections.Add((section.Name, copies[i]));
                        break;
                    }
                }
            }
        }

        private void MakeSections(Presentation result)
        {
            if (options.SectionPerSource)
            {
                result.Sections.Clear();
                for (int i = 0; i < _results.Count; i++)
                {
                    if (_firstOfSource[i] is { } first)
                    {
                        _ = result.Sections.Add(_results[i].Name, first);
                    }
                }

                // A source without slides has its place too.
                for (int i = 0; i < _results.Count; i++)
                {
                    if (_firstOfSource[i] is null)
                    {
                        _ = result.Sections.AddEmpty(_results[i].Name, i);
                    }
                }
            }
            else if (_hasSections)
            {
                // The sections of the first source are still there; the slides of the others joined the last of them.
                foreach ((string name, Slide first) in result.Sections.Count == 0 ? _sections : _sections.Skip(_baseSections))
                {
                    _ = result.Sections.Add(name, first);
                }
            }
        }
    }
}
