// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Lint.Writing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Importing;

/// <summary>
/// The lint rules PSL3101 to PSL3106 (spec 31 section 12.5): what an import left that another way of importing does better. They look only at slides and shapes with the tags of
/// <see cref="ProvenanceTags"/>. An import that has to be repeated needs the file, which the deck does not hold, so such a finding names the page and suggests no operation.
/// </summary>
internal static class ImportLintRules
{
    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new ManyShapesRule(), new UnknownCharactersRule(), new FragmentedTextRule(), new PictureWithoutTextRule(), new ChartWithoutWorkbookRule(), new SubstitutedFontRule()]);

    /// <summary>Gets where a slide came from when it is a page of a PDF file.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The provenance, or <see langword="null"/>.</returns>
    internal static ImportProvenance? PdfPageOf(Slide slide)
    {
        // CustomData makes the data of a slide that has none, and a check changes nothing.
        return slide.ExistingCustomData is { } data && ProvenanceTags.TryRead(data, out ImportProvenance? provenance) && provenance.Kind == ImportSourceKind.Pdf ? provenance : null;
    }

    /// <summary>Tells whether an import made a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="kind">The kind of the source.</param>
    /// <returns><see langword="true"/> when its tags say so.</returns>
    internal static bool IsFrom(Shape shape, ImportSourceKind kind)
    {
        return shape.ExistingCustomData is { } data && ProvenanceTags.TryRead(data, out ImportProvenance? provenance) && provenance.Kind == kind;
    }

    /// <summary>Names the page of a slide in a message.</summary>
    /// <param name="page">Where the slide came from, or <see langword="null"/>.</param>
    /// <returns>The words, with a space in front, or nothing.</returns>
    internal static string PageText(ImportProvenance? page)
    {
        return page?.Page is { } number ? FormattableString.Invariant($" It is page {number} of the PDF file.") : string.Empty;
    }
}

// PSL3101: a page that became more shapes than anybody edits.
internal sealed class ManyShapesRule : ILintRule
{
    private const string MaxShapes = "maxShapes";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3101",
        LintRuleTarget.Slide,
        [new LintThreshold(MaxShapes, 500, 1, 1_000_000, "The most shapes of an imported slide without a finding.")]);

    public void Check(LintContext context)
    {
        if (ImportLintRules.PdfPageOf(context.Slide) is not { } page)
        {
            return;
        }

        int shapes = ContentRules.Shapes(context.Slide).Count();
        if (shapes > context.GetThreshold(MaxShapes))
        {
            context.Report(ElementRef.Of(context.Slide), "It holds {shapes}." + ImportLintRules.PageText(page), [new LintValue("shapes", shapes)]);
        }
    }
}

// PSL3102: letters that the file did not name.
internal sealed class UnknownCharactersRule : ILintRule
{
    private const string MinCharacters = "minCharacters";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3102",
        LintRuleTarget.Slide,
        [new LintThreshold(MinCharacters, 1, 1, 1_000_000, "The number of unknown characters of a text that is a finding.")]);

    public void Check(LintContext context)
    {
        ImportProvenance? page = ImportLintRules.PdfPageOf(context.Slide);
        foreach ((Shape shape, TextBody body) in TextRules.Bodies(context))
        {
            int characters = body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Sum(static run => Count(run.Text));
            if (characters >= context.GetThreshold(MinCharacters) && (page is not null || ImportLintRules.IsFrom(shape, ImportSourceKind.Pdf)))
            {
                context.Report(ElementRef.Of(body), "There are {characters}." + ImportLintRules.PageText(page), [new LintValue("characters", characters)]);
            }
        }
    }

    // U+FFFD and the private use area of the first plane, then the private planes 15 and 16, whose high surrogates begin at U+DB80.
    private static int Count(string text)
    {
        return text.Count(static c => c is '\uFFFD' or (>= '\uE000' and <= '\uF8FF') or (>= '\uDB80' and <= '\uDBFF'));
    }
}

// PSL3103: lines of one text that are boxes of their own.
internal sealed class FragmentedTextRule : ILintRule
{
    private const string MinBoxes = "minBoxes";

    // In font sizes: how far the edges of two lines may differ, how far apart lines of one text begin, and how high a box with one line is.
    private const double EdgeTolerance = 0.3;
    private const double LeastPitch = 0.8;
    private const double MostPitch = 2;
    private const double MostHeight = 2.5;

    private static readonly RunPropertiesComparer s_comparer = RunPropertiesComparer.Ignoring(RunNormalizationOptions.Default.IgnoredProperties);

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3103",
        LintRuleTarget.Slide,
        [new LintThreshold(MinBoxes, 3, 2, 1_000, "The number of text boxes in a row that is a finding.")]);

    public void Check(LintContext context)
    {
        bool isPage = ImportLintRules.PdfPageOf(context.Slide) is not null;
        List<Line> lines = [];
        foreach (Shape shape in ContentRules.Shapes(context.Slide))
        {
            if (shape is AutoShape { IsTextBox: true, TextBody: { } body } box && LineOf(box, body) is { } line && (isPage || ImportLintRules.IsFrom(box, ImportSourceKind.Pdf)))
            {
                lines.Add(line);
            }
        }

        List<List<Line>> columns = [];
        foreach (Line line in lines.OrderBy(static line => line.Top).ThenBy(static line => line.Left))
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            // The columns that got a line last are the likely ones.
            List<Line>? column = columns.FindLast(column => Follows(column[^1], line));
            if (column is null)
            {
                columns.Add(column = []);
            }

            column.Add(line);
        }

        foreach (List<Line> column in columns)
        {
            if (column.Count >= context.GetThreshold(MinBoxes))
            {
                string[] targets = [.. column.Take(MergeTextBoxesOperations.MaxTargets).Select(static line => ElementRef.Of(line.Box).ToString())];
                context.Report(ElementRef.Of(column[0].Box), "There are {boxes}.", [new LintValue("boxes", column.Count)], [new MergeTextBoxesOperation { Targets = targets }]);
            }
        }
    }

    private static Line? LineOf(AutoShape box, TextBody body)
    {
        ShapeFrame frame = box.GetEffectiveFrame().Value;
        if (frame.Rotation != default || body.Paragraphs is not [var paragraph] || paragraph.Items.Count == 0 || paragraph.Items.Any(static item => item is not Run))
        {
            return null;
        }

        Run first = paragraph.Runs.First();
        if (paragraph.Runs.Any(run => !s_comparer.Equals(first.Properties, run.Properties)))
        {
            return null;
        }

        double size = first.GetEffective().Size.ToPoints();
        double height = frame.Height.ToPoints();
        return height > size * MostHeight ? null : new Line(box, first.Properties, size, frame.X.ToPoints(), frame.Y.ToPoints(), frame.Width.ToPoints());
    }

    private static bool Follows(Line above, Line line)
    {
        double pitch = (line.Top - above.Top) / above.Size;
        double tolerance = EdgeTolerance * above.Size;
        return pitch is >= LeastPitch and <= MostPitch
            && ReferenceEquals(above.Box.Parent, line.Box.Parent)
            && (Math.Abs(line.Left - above.Left) <= tolerance
                || Math.Abs(line.Left + line.Width - above.Left - above.Width) <= tolerance
                || Math.Abs(line.Left + (line.Width / 2) - above.Left - (above.Width / 2)) <= tolerance)
            && s_comparer.Equals(above.Look, line.Look);
    }

    private sealed record Line(AutoShape Box, RunProperties Look, double Size, double Left, double Top, double Width);
}

// PSL3104: a page that is only a picture, such as a scan.
internal sealed class PictureWithoutTextRule : ILintRule
{
    // The part of the slide that a picture of the page covers at least, as for the pages that PdfPageInfo calls images only.
    private const double LeastCover = 0.5;

    public LintRuleDescriptor Descriptor { get; } = new("PSL3104", LintRuleTarget.Slide, []);

    public void Check(LintContext context)
    {
        if (ImportLintRules.PdfPageOf(context.Slide) is not { } page || TextRules.Bodies(context).Any(static item => !string.IsNullOrWhiteSpace(item.Body.GetPlainText())))
        {
            return;
        }

        SlideSize slide = context.Presentation.SlideSize;
        double least = LeastCover * slide.Width.ToPoints() * slide.Height.ToPoints();
        foreach (Shape shape in ContentRules.Shapes(context.Slide))
        {
            if (shape is PictureFrame && ImportLintRules.IsFrom(shape, ImportSourceKind.Pdf) && shape.GetEffectiveFrame().Value is var frame && frame.Width.ToPoints() * frame.Height.ToPoints() >= least)
            {
                context.Report(ElementRef.Of(shape), "Nobody can search or copy its text." + ImportLintRules.PageText(page));
                return;
            }
        }
    }
}

// PSL3105: a chart whose numbers nobody can edit.
internal sealed class ChartWithoutWorkbookRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL3105", LintRuleTarget.Slide, []);

    public void Check(LintContext context)
    {
        foreach (Shape shape in ContentRules.Shapes(context.Slide))
        {
            if (shape is ChartFrame { Chart.Data.HasWorkbook: false } && ImportLintRules.IsFrom(shape, ImportSourceKind.Workbook))
            {
                context.Report(ElementRef.Of(shape), "Import it again with embedWorkbook full.");
            }
        }
    }
}

// PSL3106: text in a font that only stands for that of the file.
internal sealed class SubstitutedFontRule : ILintRule
{
    private const string BodyFont = "+mn-lt";

    public LintRuleDescriptor Descriptor { get; } = new("PSL3106", LintRuleTarget.Slide, []);

    public void Check(LintContext context)
    {
        if (ImportLintRules.PdfPageOf(context.Slide) is null)
        {
            return;
        }

        HashSet<string> families = ProvenanceTags.ReadSubstitutedFonts(context.Slide.ExistingCustomData!);
        if (families.Count == 0)
        {
            return;
        }

        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            // The importer writes the family as the Latin font of each run.
            if (body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties.Latin?.Typeface).FirstOrDefault(typeface => typeface is not null && families.Contains(typeface)) is { } font)
            {
                var reference = ElementRef.Of(body);
                context.Report(reference, "The text shows {font} in its place.", [new LintValue("font", font)], [new FormatTextOperation { Target = reference.ToString(), Format = new RunFormatJson { Font = BodyFont } }]);
            }
        }
    }
}
