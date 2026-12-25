// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>A presentation with one text box, into which tests import HTML, and short texts that say what came out.</summary>
internal sealed class HtmlDeck : IDisposable
{
    /// <summary>A PNG image with one red pixel.</summary>
    internal const string Pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==";

    internal HtmlDeck()
    {
        Presentation = Presentation.Create();
        Slide = Presentation.Slides.Count > 0 ? Presentation.Slides[0] : Presentation.Slides.Add(Presentation.Layouts[0]);
        Box = Slide.Shapes.Shapes.AddTextBox(new PowerSharp.Primitives.Geometry.Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(400), Length.FromPoints(300)));
        Sink = new RecordingDiagnosticsSink();
    }

    internal Presentation Presentation { get; }

    internal Slide Slide { get; }

    internal AutoShape Box { get; }

    internal TextBody Body => Box.TextBody!;

    internal RecordingDiagnosticsSink Sink { get; }

    public void Dispose()
    {
        Presentation.Dispose();
    }

    /// <summary>Imports into the text box.</summary>
    internal IReadOnlyList<Paragraph> Import(string html, HtmlImportOptions? options = null)
    {
        return HtmlImporter.ImportParagraphs(Body, html, (options ?? new HtmlImportOptions()) with { Diagnostics = new DiagnosticsOptions { Sink = Sink } }).Paragraphs;
    }

    /// <summary>Imports into a new text box and gives the texts, with / for a line break and | between paragraphs.</summary>
    internal static string Texts(string html, HtmlImportOptions? options = null)
    {
        using var deck = new HtmlDeck();
        return Texts(deck.Import(html, options));
    }

    internal static string Texts(IEnumerable<Paragraph> paragraphs)
    {
        return string.Join('|', paragraphs.Select(Text));
    }

    internal static string Text(Paragraph paragraph)
    {
        return string.Concat(paragraph.Items.Select(static item => item is Run run ? run.Text : "/"));
    }

    /// <summary>Imports and gives the runs with what they declare, for example <c>a{b} c</c>.</summary>
    internal static string Runs(string html, HtmlImportOptions? options = null)
    {
        using var deck = new HtmlDeck();
        return string.Join('|', deck.Import(html, options).Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text + Describe(run.Properties)))));
    }

    /// <summary>Imports and gives what the paragraphs declare.</summary>
    internal static string Paragraphs(string html, HtmlImportOptions? options = null)
    {
        using var deck = new HtmlDeck();
        return string.Join('|', deck.Import(html, options).Select(static paragraph => Text(paragraph) + Describe(paragraph.Properties)));
    }

    /// <summary>Imports and gives the codes that were reported, with the first value of each.</summary>
    internal static string Codes(string html, HtmlImportOptions? options = null)
    {
        using var deck = new HtmlDeck();
        _ = deck.Import(html, options);
        return Codes(deck.Sink);
    }

    internal static string Codes(RecordingDiagnosticsSink sink)
    {
        return string.Join('|', sink.Diagnostics.Select(static diagnostic => diagnostic.Code + "(" + string.Join(',', diagnostic.Arguments.Where(static pair => pair.Key is not ("unit" or "occurrences")).Select(static pair => pair.Value)) + ")"));
    }

    internal static string Describe(RunProperties run)
    {
        var parts = new List<string>();
        Add(parts, run.Bold, static bold => bold ? "b" : "b=0");
        Add(parts, run.Italic, static italic => italic ? "i" : "i=0");
        Add(parts, run.Underline, static underline => "u=" + underline);
        Add(parts, run.Strike, static strike => "strike=" + strike);
        Add(parts, run.Baseline, static baseline => "base=" + Number(baseline.ToFraction() * 100));
        Add(parts, run.Size, static size => "sz=" + Number(size.ToPoints()));
        Add(parts, run.Spacing, static spacing => "spc=" + Number(spacing.ToPoints()));
        Add(parts, run.Caps, static caps => "cap=" + caps);
        Add(parts, run.Language, static language => "lang=" + language);
        Add(parts, run.Latin, static font => "latin=" + font.Typeface);
        Add(parts, run.EastAsian, static font => "ea=" + font.Typeface);
        Add(parts, run.ComplexScript, static font => "cs=" + font.Typeface);
        Add(parts, run.Fill, static fill => "fill=" + (fill is SolidFill solid ? Color(solid.Color) : fill.GetType().Name));
        Add(parts, run.Highlight, static color => "hl=" + Color(color));
        Add(parts, run.ClickHyperlink, static link => "link=" + link.Url + (link.Tooltip is { } tooltip ? "'" + tooltip + "'" : string.Empty));
        return Join(parts);
    }

    private static void Add<T>(List<string> parts, T? value, Func<T, string> text)
        where T : struct
    {
        if (value is { } own)
        {
            parts.Add(text(own));
        }
    }

    private static void Add<T>(List<string> parts, T? value, Func<T, string> text)
        where T : class
    {
        if (value is not null)
        {
            parts.Add(text(value));
        }
    }

    internal static string Describe(ParagraphProperties paragraph)
    {
        var parts = new List<string>();
        if (paragraph.Level is { } level)
        {
            parts.Add("lvl=" + Number(level));
        }

        if (paragraph.Bullet is { } bullet)
        {
            parts.Add(bullet switch
            {
                Bullet.Character character => "bu=" + character.Char,
                Bullet.AutoNumber number => string.Create(CultureInfo.InvariantCulture, $"bu={number.Scheme}:{number.StartAt}"),
                _ => "bu=none",
            });
        }

        if (paragraph.Alignment is { } alignment)
        {
            parts.Add("algn=" + alignment);
        }

        if (paragraph.RightToLeft is { } rightToLeft)
        {
            parts.Add(rightToLeft ? "rtl" : "rtl=0");
        }

        Add("marL", paragraph.MarginLeft?.Emu);
        Add("indent", paragraph.Indent?.Emu);
        Space("line", paragraph.LineSpacing);
        Space("before", paragraph.SpaceBefore);
        Space("after", paragraph.SpaceAfter);
        return Join(parts);

        void Add(string name, long? value)
        {
            if (value is { } emu)
            {
                parts.Add(name + "=" + emu.ToString(CultureInfo.InvariantCulture));
            }
        }

        void Space(string name, TextSpacing? spacing)
        {
            if (spacing is { } own)
            {
                parts.Add(name + "=" + (own.Unit == TextSpacingUnit.Percent ? Number(own.Percent.ToFraction() * 100) + "%" : Number(own.Points.ToPoints())));
            }
        }
    }

    internal static string Number(double value)
    {
        return Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);
    }

    internal static string Color(ColorSpec color)
    {
        ColorTransform? alpha = color.Transforms.Count == 0 ? null : color.Transforms.Single();
        string text = "#" + color.Srgb.ToHex().TrimStart('#');
        return alpha is { } own ? text + " " + own.Kind.ToString().ToLowerInvariant() + " " + Number(own.Value / 1000d) + "%" : text;
    }

    private static string Join(List<string> parts)
    {
        return parts.Count == 0 ? string.Empty : "{" + string.Join(' ', parts) + "}";
    }

    /// <summary>A resolver that knows some addresses and notes what it was asked.</summary>
    internal sealed class Resolver(params (string Address, byte[] Content)[] known) : IResourceResolver
    {
        internal List<string> Asked { get; } = [];

        internal bool Throws { get; init; }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(request.Target);
            if (Throws)
            {
                throw new InvalidOperationException("The resolver failed.");
            }

            foreach ((string address, byte[] content) in known)
            {
                if (address == request.Target)
                {
                    return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.Provided(ResourceContent.FromBytes(content, "image/png")));
                }
            }

            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.NotFound());
        }
    }
}
