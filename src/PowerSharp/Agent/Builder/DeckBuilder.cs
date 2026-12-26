// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>Turns an outline into a finished deck without a model (spec 38 section 9, FR-AIX-070).</summary>
/// <remarks>
/// <para>
/// The template is copied and its slides are left out; it is never changed. A template with a password gives a deck that is saved with it too, until <c>Security.RemovePassword</c> is called. Every slide gets the layout that suits it best (<see cref="LayoutScore"/>), its content goes
/// into the placeholders, and placeholders that stay empty are removed. A slide with more pieces than any layout holds, or with too much text for the readable
/// size, continues on slides titled "&lt;title&gt; (cont.)". The notes stay with the first one.
/// </para>
/// <para>
/// The changes run as one batch of the operation engine, so a build gives a whole deck or none. The same outline, template, options and fonts give the same deck;
/// saved with the same clock (<c>SaveOptions.TimeProvider</c>) it has the same bytes. The creation date is not set.
/// </para>
/// <para>Chart content becomes a chart, in the chart placeholder of the layout when it has one (FR-AIX-184). Data that the chart type cannot show is shown as a table, with a warning.</para>
/// </remarks>
/// <example>
/// <code>
/// DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(json));
/// result.Presentation?.Save("deck.pptx");
/// </code>
/// </example>
public static class DeckBuilder
{
    /// <summary>Builds a deck.</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the build.</param>
    /// <returns>The deck and the report. A picture, template or theme that cannot be found, and content that does not fit when the policy ends with an error, are errors of the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outline"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static DeckBuildResult Build(DeckOutline outline, BuildOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(outline);
        options ??= new BuildOptions();
        cancellationToken.ThrowIfCancellationRequested();
        Presentation? template = options.Template ?? (outline.Template is { } name ? options.ResolveTemplate?.Invoke(name) : null);
        if (template is null && outline.Template is { } unknown)
        {
            return Failed(BuildProblems.Create(PsaCodes.ValueOutOfRange, "/template", "The template '" + unknown + "' was not found.", "Give BuildOptions.Template, or a ResolveTemplate that knows the name."));
        }

        if (CheckTheme(outline) is { } problem)
        {
            return Failed(problem);
        }

        Presentation presentation = Start(outline, template, cancellationToken);
        bool built = false;
        try
        {
            var session = new BuildSession(outline, options, presentation, template, cancellationToken);
            BuildProgress? progress = options.Progress is { } sink
                ? new BuildProgress(sink, outline.Slides.Count + outline.Sections.Sum(static section => section.Slides.Count))
                : null;
            ApplyResult result = new OperationEngine(BuilderOperationModule.Registry).Apply(
                presentation,
                session.Operations(),
                ApplyOptions.Default with { ReturnDiff = false, Lint = false, Layout = options.Layout, Progress = progress, TimeProvider = options.TimeProvider },
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (session.Errors.Count > 0 || !result.Succeeded)
            {
                return Failed([.. session.Errors.Count > 0 ? session.Errors : result.Errors]);
            }

            progress?.BeginLint();
            var report = new BuildReport { Slides = session.Reports, Warnings = session.Warnings, Lint = options.Linter.Lint(presentation, null, cancellationToken) };
            progress?.Complete();
            built = true;
            return new DeckBuildResult(presentation, report);
        }
        finally
        {
            if (!built)
            {
                presentation.Dispose();
            }
        }
    }

    /// <summary>
    /// Builds an outline into a deck that is there already: its slides and sections make room for those of the outline, and its masters and layouts serve as the template. It is
    /// one batch of the engine, so it is made as a whole or not at all, and it can be undone.
    /// </summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="outline">The outline. Its template is not looked at.</param>
    /// <param name="options">How to build. The template of it is not looked at.</param>
    /// <param name="apply">The version guard and the actor.</param>
    /// <param name="cancellationToken">Cancels the build, which leaves the deck as it was.</param>
    /// <returns>The report, and the result of the batch, or <see langword="null"/> when the outline cannot be built.</returns>
    internal static (BuildReport Report, ApplyResult? Result) Rebuild(
        Presentation presentation, DeckOutline outline, BuildOptions options, ApplyOptions apply, CancellationToken cancellationToken)
    {
        if (CheckTheme(outline) is { } problem)
        {
            return (new BuildReport { Errors = [problem] }, null);
        }

        var session = new BuildSession(outline, options, presentation, presentation, cancellationToken, isRebuild: true);
        ApplyResult result = new OperationEngine(BuilderOperationModule.Registry).Apply(
            presentation,
            session.Operations(),
            apply with { DryRun = false, Atomic = true, ReturnDiff = false, Lint = false, Layout = options.Layout, TimeProvider = options.TimeProvider },
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result.Succeeded
            ? (new BuildReport { Slides = session.Reports, Warnings = session.Warnings, Lint = options.Linter.Lint(presentation, null, cancellationToken) }, result)
            : (new BuildReport { Errors = [.. session.Errors.Count > 0 ? session.Errors : result.Errors] }, result);
    }

    private static OpError? CheckTheme(DeckOutline outline)
    {
        return outline.Theme is { } theme && !BuiltInThemes.Names.Contains(theme, StringComparer.Ordinal)
            ? BuildProblems.Create(PsaCodes.ValueOutOfRange, "/theme", "There is no built-in theme '" + theme + "'.", "Use one of: " + string.Join(", ", BuiltInThemes.Names) + ".")
            : null;
    }

    private static DeckBuildResult Failed(params OpError[] errors)
    {
        return new DeckBuildResult(null, new BuildReport { Errors = errors });
    }

    // The IDs of the deck follow from the outline.
    private static Presentation Start(DeckOutline outline, Presentation? template, CancellationToken cancellationToken)
    {
        var create = new CreateOptions { IdSeed = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(outline.ToJson())).AsSpan(0, 16)) };
        Presentation presentation;
        if (template is null)
        {
            presentation = Presentation.Create(create);
        }
        else
        {
            using var copy = new MemoryStream();
            template.WritePlainPackage(copy, DocumentFormat.Pptx, null, cancellationToken);
            copy.Position = 0;
            presentation = Presentation.Create(create with { Template = copy });

            // The new deck has content of the template, so it is no less protected.
            presentation.Security.TakeProtectionOf(template.ExistingSecurity);
        }

        presentation.Properties.Core.Created = null;
        presentation.Properties.Core.Modified = null;
        return presentation;
    }
}

// The progress of a build. The engine, which counts one operation for each outline slide and one to finish the deck, fills the first part; lint the rest.
// The engine throttles its reports, keeps them rising and lets an exception of the handler through.
internal sealed class BuildProgress(IProgress<ProgressInfo> sink, int slides) : IProgress<ProgressInfo>
{
    /// <summary>The share of the slides in the whole build.</summary>
    internal const double SlideWeight = 0.9;

    public void Report(ProgressInfo value)
    {
        sink.Report(value with { Fraction = SlideWeight * value.Fraction, Completed = Math.Min(value.Completed, slides), Total = slides, Unit = ProgressUnit.Slides });
    }

    internal void BeginLint()
    {
        sink.Report(new ProgressInfo(ProgressPhase.Linting, SlideWeight, slides, slides, ProgressUnit.Slides));
    }

    internal void Complete()
    {
        sink.Report(new ProgressInfo(ProgressPhase.Linting, 1, slides, slides, ProgressUnit.Slides));
    }
}

internal static class BuildProblems
{
    internal static OpError Create(string code, string item, string message, string? hint)
    {
        return new OpError(code, null, null, item, message, null, [], null, hint);
    }
}

/// <summary>Builds one slide of an outline, with its continuations. Only <see cref="DeckBuilder"/> makes it; it is in no registry that a caller sees.</summary>
internal sealed record BuildSlideOperation() : DeckOperation("buildSlide")
{
    public required string Item { get; init; }

    public required OutlineSlide Slide { get; init; }

    [JsonIgnore]
    public BuildSession? Session { get; init; }
}

/// <summary>Prepares a deck that has slides already for the ones of an outline.</summary>
internal sealed record StartDeckOperation() : DeckOperation("startDeck")
{
    public string? Theme { get; init; }

    [JsonIgnore]
    public BuildSession? Session { get; init; }
}

/// <summary>Sets the theme, the title and the sections of the deck, after its slides.</summary>
internal sealed record FinishDeckOperation() : DeckOperation("finishDeck")
{
    public string? Title { get; init; }

    public string? Theme { get; init; }

    public required IReadOnlyList<string> Sections { get; init; }

    [JsonIgnore]
    public BuildSession? Session { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(StartDeckOperation))]
[JsonSerializable(typeof(BuildSlideOperation))]
[JsonSerializable(typeof(FinishDeckOperation))]
internal sealed partial class BuilderOperationJsonContext : JsonSerializerContext;

internal sealed class BuilderOperationModule : IOperationModule
{
    // The builder checks the content itself.
    private static readonly JsonElement s_schema = JsonElement.Parse("""{ "type": "object" }""");

    private static readonly Lazy<OperationRegistry> s_registry = new(static () => new OperationRegistryBuilder().Add(new BuilderOperationModule()).Build());

    internal static OperationRegistry Registry => s_registry.Value;

    public string Name => "PowerSharp.Builder";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<StartDeckOperation>(
            "startDeck", "Builder", OperationFlags.None, BuilderOperationJsonContext.Default.StartDeckOperation,
            static () => s_schema, static (_, _) => { }, static (operation, context) => operation.Session!.Start(context)),
        new OperationDescriptor<BuildSlideOperation>(
            "buildSlide", "Builder", OperationFlags.None, BuilderOperationJsonContext.Default.BuildSlideOperation,
            static () => s_schema, static (_, _) => { }, static (operation, context) => operation.Session!.BuildSlide(operation.Item, operation.Slide, context)),
        new OperationDescriptor<FinishDeckOperation>(
            "finishDeck", "Builder", OperationFlags.None, BuilderOperationJsonContext.Default.FinishDeckOperation,
            static () => s_schema, static (_, _) => { }, static (operation, context) => operation.Session!.Finish(operation, context)),
    ];
}

/// <summary>A piece of content that wants a placeholder.</summary>
internal sealed record Piece(PieceRole Role, string Item)
{
    public IReadOnlyList<MarkdownParagraph> Text { get; init; } = [];

    public OutlineImage? Image { get; init; }

    public TableRows? Table { get; init; }

    public OutlineChart? Chart { get; init; }

    /// <summary>Gets a value indicating whether the start of this content is on an earlier slide.</summary>
    public bool IsContinued { get; init; }

    /// <summary>Gets the heading of this text; both go to the same slide.</summary>
    public Piece? Heading { get; init; }
}

/// <summary>One build: the state that its operations share.</summary>
internal sealed class BuildSession
{
    private const string Continued = " (cont.)";

    // The built-in template is the same in every new presentation, and describing its layouts costs as much as building a short deck.
    private static readonly Lazy<TemplateView> s_defaultView = new(static () =>
    {
        using var presentation = Presentation.Create();
        return presentation.DescribeTemplate();
    });

    private readonly DeckOutline _outline;
    private readonly BuildOptions _options;
    private readonly Presentation _presentation;
    private readonly Presentation? _template;
    private readonly CancellationToken _cancellationToken;
    private readonly TextFiller _filler;
    private readonly bool _isRebuild;
    private readonly List<Slide?> _firstSlides = [];
    private SlideLayout[] _layouts = [];
    private TemplateView _view = null!;
    private Slide[] _former = [];

    internal BuildSession(
        DeckOutline outline, BuildOptions options, Presentation presentation, Presentation? template, CancellationToken cancellationToken, bool isRebuild = false)
    {
        _isRebuild = isRebuild;
        _outline = outline;
        _options = options;
        _presentation = presentation;
        _template = template;
        _cancellationToken = cancellationToken;
        _filler = new TextFiller(options.Overflow, options.Layout.TextFit, cancellationToken);
        if (!isRebuild)
        {
            ReadTemplate();
        }
    }

    internal List<SlideBuildReport> Reports { get; } = [];

    internal List<OpError> Errors { get; } = [];

    internal List<OpError> Warnings { get; } = [];

    internal DeckOperation[] Operations()
    {
        var operations = new List<DeckOperation>();
        if (_isRebuild)
        {
            operations.Add(new StartDeckOperation { Theme = _outline.Theme, Session = this });
        }

        Add(_outline.Slides, string.Empty);
        for (int i = 0; i < _outline.Sections.Count; i++)
        {
            Add(_outline.Sections[i].Slides, "/sections/" + Number(i));
        }

        operations.Add(new FinishDeckOperation { Title = _outline.Title, Theme = _outline.Theme, Sections = [.. _outline.Sections.Select(static section => section.Name)], Session = this });
        return [.. operations];

        void Add(IReadOnlyList<OutlineSlide> slides, string parent)
        {
            for (int i = 0; i < slides.Count; i++)
            {
                operations.Add(new BuildSlideOperation { Item = parent + "/slides/" + Number(i), Slide = slides[i], Session = this });
            }
        }
    }

    /// <summary>Begins to build into a deck that is there already. Its slides stay until the new ones are made, because the outline can use their images.</summary>
    internal void Start(ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        _former = [.. _presentation.Slides];
        _presentation.Sections.Clear();
        ReadTemplate();
        context.ReportChanged(ElementRef.Deck);
    }

    private void ReadTemplate()
    {
        if (_outline.Theme is { } theme)
        {
            _presentation.ApplyTheme(BuiltInThemes.Get(theme));
        }

        _layouts = [.. _presentation.Masters.SelectMany(static master => master.Layouts)];
        _view = _template is null && _outline.Theme is null && ReferenceEquals(_options.Capacity, CapacityEstimator.Heuristic)
            ? s_defaultView.Value
            : _presentation.DescribeTemplate(_options.Capacity, _cancellationToken);
    }

    internal void BuildSlide(string item, OutlineSlide source, ApplyContext context)
    {
        if (Errors.Count > 0)
        {
            return;
        }

        if (_layouts.Length == 0)
        {
            Errors.Add(BuildProblems.Create("PSA0712", "/template", "The template has no layouts.", "Use a template with at least one layout."));
            return;
        }

        int? layout = FindLayout(item, source.Layout);
        List<Piece> pieces = PiecesOf(item, source);
        SlideKind kind = source.Kind ?? Judge(source, isFirst: _firstSlides.Count == 0);
        string? title = string.IsNullOrWhiteSpace(source.Title) ? null : MarkdownSubset.Clean(source.Title).Trim();
        string? subtitle = string.IsNullOrWhiteSpace(source.Subtitle) ? null : MarkdownSubset.Clean(source.Subtitle).Trim();
        var built = new List<BuiltSlide>();
        SlideKind pageKind = kind;
        do
        {
            _cancellationToken.ThrowIfCancellationRequested();
            bool isFirst = built.Count == 0;
            string? pageTitle = isFirst || title is null ? title : title + Continued;
            (BuiltSlide page, pieces, Slide slide) = BuildPage(item, pageKind, layout, isFirst, pageTitle, isFirst ? subtitle : null, pieces, canContinue: built.Count < _options.Overflow.MaxContinuationSlides);
            context.ReportCreated(page.Ref);
            built.Add(page);
            if (isFirst)
            {
                _firstSlides.Add(slide);
                if (!string.IsNullOrWhiteSpace(source.Notes))
                {
                    slide.EnsureNotes().Text = MarkdownSubset.Clean(source.Notes);
                }
            }

            pageKind = pieces.Count > 1 ? kind : Judge(pieces);
        }
        while (pieces.Count > 0 && Errors.Count == 0);
        Reports.Add(new SlideBuildReport { Item = item, Kind = kind, Slides = built });
    }

    // The layout with a name, an exact match before one that ignores case, and the first of equals. A name without a layout is a warning.
    private int? FindLayout(string item, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        name = name.Trim();
        int index = Array.FindIndex(_layouts, layout => string.Equals(layout.Name, name, StringComparison.Ordinal));
        if (index < 0)
        {
            index = Array.FindIndex(_layouts, layout => string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (index >= 0)
        {
            return index;
        }

        const int MaxNames = 20;
        string names = string.Join(", ", _layouts.Take(MaxNames).Select(static layout => "'" + MessageText.Sanitize(layout.Name ?? string.Empty) + "'"));
        Warnings.Add(BuildProblems.Create(
            "PSA0712",
            item + "/layout",
            "The template has no layout '" + MessageText.Sanitize(name) + "', so the best one by its placeholders is used.",
            "The layouts are " + names + (_layouts.Length > MaxNames ? " and " + Number(_layouts.Length - MaxNames) + " more." : ".")));
        return null;
    }

    internal void Finish(FinishDeckOperation operation, ApplyContext context)
    {
        if (Errors.Count > 0)
        {
            // A new deck is thrown away. One that was there before must not keep a part of the outline: an operation that fails takes the whole batch back.
            if (_isRebuild)
            {
                throw new InvalidOperationException("The outline cannot be built.");
            }

            return;
        }

        foreach (Slide former in _former)
        {
            context.ReportDeleted(ElementRef.Of(former));
            _presentation.Slides.Remove(former);
        }

        if (!string.IsNullOrWhiteSpace(operation.Title))
        {
            _presentation.Properties.Core.Title = MarkdownSubset.Clean(operation.Title).Trim();
        }

        // The sections with slides come first, because each of them splits the last one.
        int slide = _outline.Slides.Count;
        foreach (OutlineSection section in _outline.Sections)
        {
            if (section.Slides.Count > 0)
            {
                _ = _presentation.Sections.Add(MarkdownSubset.Clean(section.Name), _firstSlides[slide]!);
                slide += section.Slides.Count;
            }
        }

        int offset = _outline.Slides.Count > 0 ? 1 : 0;
        for (int i = 0; i < _outline.Sections.Count; i++)
        {
            if (_outline.Sections[i].Slides.Count == 0)
            {
                _ = _presentation.Sections.AddEmpty(MarkdownSubset.Clean(_outline.Sections[i].Name), i + offset);
            }
        }
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static List<MarkdownParagraph> Literal(string text)
    {
        return [.. text.Split('\n').Select(static line => new MarkdownParagraph(MarkdownKind.Paragraph, 0, 0, [new MarkdownSpan(line.Trim())]))];
    }

    private static List<MarkdownParagraph> TextOf(string? body, IReadOnlyList<OutlineBullet> bullets)
    {
        List<MarkdownParagraph> text = body is null ? [] : MarkdownSubset.Read(body);
        Add(bullets, 0);
        return text;

        void Add(IReadOnlyList<OutlineBullet> items, int level)
        {
            foreach (OutlineBullet bullet in items)
            {
                text.Add(new MarkdownParagraph(MarkdownKind.Bullet, Math.Min(level, MarkdownSubset.MaxLevel), 0, MarkdownSubset.ReadInline(bullet.Text)));
                Add(bullet.Items, level + 1);
            }
        }
    }

    private static SlideKind Judge(OutlineSlide slide, bool isFirst)
    {
        bool hasText = slide.Bullets.Count > 0 || !string.IsNullOrWhiteSpace(slide.Body);
        return slide.Table is not null ? SlideKind.Table
            : slide.Chart is not null ? SlideKind.Chart
            : slide.Left is not null || slide.Right is not null ? (slide.Left?.Heading ?? slide.Right?.Heading) is null ? SlideKind.TwoColumn : SlideKind.Comparison
            : slide.Image is not null ? slide.Bullets.Count > 0 ? SlideKind.TwoColumn : SlideKind.Picture
            : hasText ? SlideKind.Bullets
            : slide.Title is null && slide.Subtitle is null ? SlideKind.Blank
            : isFirst ? SlideKind.Title
            : slide.Subtitle is not null ? SlideKind.Section
            : SlideKind.Closing;
    }

    private static SlideKind Judge(List<Piece> rest)
    {
        return rest.Count == 0 ? SlideKind.Blank : rest[0].Role switch
        {
            PieceRole.Picture => SlideKind.Picture,
            PieceRole.Table => SlideKind.Table,
            PieceRole.Chart => SlideKind.Chart,
            _ => SlideKind.Bullets,
        };
    }

    private List<Piece> PiecesOf(string item, OutlineSlide slide)
    {
        var pieces = new List<Piece>();
        AddText(TextOf(slide.Body, slide.Bullets), item + (slide.Bullets.Count > 0 ? "/bullets" : "/body"), null);
        AddColumn(slide.Left, item + "/left");
        AddColumn(slide.Right, item + "/right");
        AddImage(slide.Image, item + "/image");
        if (TableRows.Of(slide.Table) is { } table)
        {
            pieces.Add(new Piece(PieceRole.Table, item + "/table") { Table = table });
        }

        if (slide.Chart is { } chart && ChartContent.Fits(chart))
        {
            pieces.Add(new Piece(PieceRole.Chart, item + "/chart") { Chart = chart });
        }
        else if (TableRows.Of(slide.Chart) is { } data)
        {
            pieces.Add(new Piece(PieceRole.Table, item + "/chart") { Table = data });
            Warnings.Add(BuildProblems.Create(PsaCodes.ValueOutOfRange, item + "/chart", "The chart type cannot show this data, so the slide shows it as a table.", null));
        }

        return pieces;

        void AddText(List<MarkdownParagraph> text, string pointer, Piece? heading)
        {
            if (text.Count > 0)
            {
                pieces.Add(new Piece(PieceRole.Text, pointer) { Text = text, Heading = heading });
            }
        }

        void AddColumn(OutlineColumn? column, string pointer)
        {
            if (column is null)
            {
                return;
            }

            Piece? heading = string.IsNullOrWhiteSpace(column.Heading) ? null
                : new Piece(PieceRole.Heading, pointer + "/heading") { Text = Literal(MarkdownSubset.Clean(column.Heading)) };
            int before = pieces.Count;
            AddText(TextOf(column.Body, column.Bullets), pointer + (column.Bullets.Count > 0 ? "/bullets" : "/body"), heading);
            AddImage(column.Image, pointer + "/image");
            if (heading is not null && pieces.Count > before && pieces[before].Heading is null)
            {
                pieces[before] = pieces[before] with { Heading = heading };
            }
            else if (heading is not null && pieces.Count == before)
            {
                pieces.Add(heading with { Role = PieceRole.Text });
            }
        }

        void AddImage(OutlineImage? image, string pointer)
        {
            if (image is not null)
            {
                pieces.Add(new Piece(PieceRole.Picture, pointer) { Image = image });
            }
        }
    }

    // Makes one slide and returns the pieces that go on.
    private (BuiltSlide Page, List<Piece> Remaining, Slide Slide) BuildPage(string item, SlideKind kind, int? layout, bool isFirst, string? title, string? subtitle, List<Piece> content, bool canContinue)
    {
        var rest = new List<Piece>();
        List<Piece> shown = [.. content];
        List<(Piece Piece, bool IsOptional)> pieces;
        List<LayoutChoice> ranked;
        while (true)
        {
            pieces = Arrange(item, title, subtitle, shown);
            ranked = LayoutScorer.Rank(_view, kind, [.. pieces.Select(static p => new LayoutNeed(p.Piece.Role, [.. p.Piece.Text.Select(static paragraph => paragraph.Text.Length)], p.IsOptional))]);

            // The layout that the outline names comes first. A continuation takes it only when it has a place for everything.
            if (layout is { } named && ranked.Find(choice => choice.Index == named) is { } wanted && (isFirst || wanted.HoldsAll))
            {
                _ = ranked.Remove(wanted);
                ranked.Insert(0, wanted);
                break;
            }

            if (ranked[0].HoldsAll || shown.Count <= 1 || !canContinue)
            {
                break;
            }

            // No layout has a place for all, so the last piece goes to the next slide.
            rest.Insert(0, shown[^1]);
            shown.RemoveAt(shown.Count - 1);
        }

        LayoutChoice choice = ranked[0];
        Slide slide = _presentation.Slides.Add(_layouts[choice.Index]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        var elements = new List<BuiltElement>();
        var overflow = new List<OverflowAction>();
        var continued = new List<Piece>();

        // The shapes are looked up before the first change, because pictures and tables take the place of their placeholders.
        Shape?[] slots = [.. choice.Slots.Select(slot => slot is { } index ? FindSlot(slide, choice.Layout.Placeholders[index]) : null)];
        Shape[] unused = [.. slide.Shapes.Descendants().Where(shape => shape.Placeholder is { } marker && LayoutScorer.IsContent(marker.Type) && !slots.Contains(shape))];
        foreach (Shape shape in unused)
        {
            _ = shapes.Remove(shape);
        }

        // A piece without a place goes into the free area below the title.
        int homeless = Enumerable.Range(0, slots.Length).Count(i => slots[i] is null && !pieces[i].IsOptional);
        int nextHome = 0;
        for (int i = 0; i < pieces.Count && Errors.Count == 0; i++)
        {
            (Piece piece, bool optional) = pieces[i];
            if (slots[i] is null && optional)
            {
                continue;
            }

            Rect2D bounds = slots[i]?.GetSlideBounds(BoundsKind.Frame) ?? FreeArea(nextHome++, homeless, piece.Role == PieceRole.Title);
            bool canSplit = canContinue && piece.Role is PieceRole.Text or PieceRole.Table;
            Shape element;
            switch (piece.Role)
            {
                case PieceRole.Picture:
                    if (PictureContent.Resolve(_presentation, _options, _template, piece.Image!.Source, out string code) is not { } image)
                    {
                        Errors.Add(BuildProblems.Create(code, piece.Item + "/source", "The image '" + MessageText.Sanitize(piece.Image.Source) + "' " + (code == "PSA1401" ? "is not an image that can be read." : "was not found."), "Give BuildOptions.ResolveImage, or refer to an image of the template."));
                        continue;
                    }

                    element = PictureContent.Place(shapes, slots[i], bounds, image, piece.Image);
                    break;
                case PieceRole.Chart:
                    int position = slots[i] is { } area ? shapes.IndexOf(area) : shapes.Count;
                    Placeholder? holds = slots[i]?.Placeholder;
                    if (slots[i] is { } empty)
                    {
                        _ = shapes.Remove(empty);
                    }

                    element = ChartContent.Place(shapes, position, holds, bounds, piece.Chart!);
                    break;
                case PieceRole.Table:
                    int index = slots[i] is { } holder ? shapes.IndexOf(holder) : shapes.Count;
                    Placeholder? marker = slots[i]?.Placeholder;
                    if (slots[i] is { } old)
                    {
                        _ = shapes.Remove(old);
                    }

                    (Shape table, OverflowStep? step, bool overflowed, double size, TableRows? rows) =
                        TableContent.Place(shapes, index, marker, bounds, piece.Table!, _options.Overflow, canSplit, piece.IsContinued, _presentation.TableStyles.DefaultStyleId);
                    element = table;
                    Note(piece, element, overflowed, step, size);
                    if (rows is not null)
                    {
                        continued.Add(piece with { Table = rows, IsContinued = true });
                    }

                    break;
                default:
                    element = slots[i] ?? shapes.AddTextBox(bounds, string.Empty);
                    IReadOnlyList<MarkdownParagraph> text = WithUnplaced(piece, pieces, slots, i);
                    OverflowResult result = _filler.Fill(element, text, canSplit, piece.IsContinued);
                    Note(piece, element, result.Overflowed, result.Step, result.FontSizePoints);
                    if (result.Rest is { } later)
                    {
                        continued.Add(piece with { Text = later, IsContinued = true });
                    }

                    break;
            }

            elements.Add(new BuiltElement(piece.Item, ElementRef.Of(element)));
        }

        var page = new BuiltSlide { Ref = ElementRef.Of(slide), Layouts = [.. ranked.Select(static layout => layout.Score)], Elements = elements, Overflow = overflow };
        return (page, [.. continued, .. rest], slide);

        void Note(Piece piece, Shape element, bool overflowed, OverflowStep? step, double size)
        {
            if (!overflowed)
            {
                return;
            }

            overflow.Add(new OverflowAction { Step = step, Item = piece.Item, Ref = ElementRef.Of(element), FontSizePoints = size });
            if (step == OverflowStep.Error)
            {
                Errors.Add(BuildProblems.Create("PSA1207", piece.Item, "The content does not fit at " + Points() + " points.", "Shorten it, or allow OverflowStep.Split and more continuation slides."));
            }
            else if (step is null)
            {
                Warnings.Add(BuildProblems.Create("PSA1207", piece.Item, "The content does not fit at " + Points() + " points and runs over its area.", "Shorten it, or allow OverflowStep.Split and more continuation slides."));
            }
        }

        string Points()
        {
            return _options.Overflow.MinFontSizePoints.ToString(CultureInfo.InvariantCulture);
        }
    }

    // The pieces in the order in which they look for places: title, subtitle, and each content after its heading.
    private static List<(Piece Piece, bool IsOptional)> Arrange(string item, string? title, string? subtitle, List<Piece> content)
    {
        var pieces = new List<(Piece, bool)>();
        if (title is not null)
        {
            pieces.Add((new Piece(PieceRole.Title, item + "/title") { Text = Literal(title.Replace('\n', ' ')) }, false));
        }

        if (subtitle is not null)
        {
            // Without a place of its own it opens the text.
            pieces.Add((new Piece(PieceRole.Subtitle, item + "/subtitle") { Text = Literal(subtitle) }, content.Any(static piece => piece.Role == PieceRole.Text)));
        }

        foreach (Piece piece in content)
        {
            if (piece.Heading is { } heading)
            {
                pieces.Add((heading, piece.Role == PieceRole.Text));
            }

            pieces.Add((piece, false));
        }

        return pieces;
    }

    // The text of a piece after the subtitle and the heading that found no place.
    private static IReadOnlyList<MarkdownParagraph> WithUnplaced(Piece piece, List<(Piece Piece, bool IsOptional)> pieces, Shape?[] slots, int index)
    {
        if (piece.Role != PieceRole.Text)
        {
            return piece.Text;
        }

        var before = new List<MarkdownParagraph>();
        for (int i = 0; i < index; i++)
        {
            bool opens = pieces[i].Piece.Role == PieceRole.Subtitle && !pieces.Take(index).Any(static p => p.Piece.Role == PieceRole.Text);
            if (slots[i] is null && pieces[i].IsOptional && (opens || ReferenceEquals(pieces[i].Piece, piece.Heading)))
            {
                before.AddRange(pieces[i].Piece.Text.Select(static paragraph => paragraph with { Spans = [.. paragraph.Spans.Select(static span => span with { Bold = true })] }));
            }
        }

        return before.Count == 0 ? piece.Text : [.. before, .. piece.Text];
    }

    private static Shape? FindSlot(Slide slide, TemplatePlaceholder placeholder)
    {
        return slide.Shapes.Descendants().FirstOrDefault(shape => shape.Placeholder is { } marker && marker.Type == placeholder.Role && marker.EffectiveIndex == placeholder.Index);
    }

    private Rect2D FreeArea(int position, int count, bool isTitle)
    {
        SlideSize size = _presentation.SlideSize;
        double margin = size.Width.Emu * 0.07;
        double top = size.Height.Emu * 0.27;
        double width = (size.Width.Emu - (2 * margin)) / count;
        return isTitle
            ? new Rect2D(ToLength(margin), ToLength(size.Height.Emu * 0.06), ToLength(size.Width.Emu - (2 * margin)), ToLength(size.Height.Emu * 0.18))
            : new Rect2D(ToLength(margin + (position * width)), ToLength(top), ToLength(width), ToLength((size.Height.Emu * 0.92) - top));

        static Length ToLength(double emu)
        {
            return new Length((long)Math.Round(emu));
        }
    }
}
