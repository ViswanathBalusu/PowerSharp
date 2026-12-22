// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Slides;

/// <summary>A presentation with one master and layouts written as text, for the tests of the editing of slides.</summary>
internal static class SlideEditDeck
{
    internal static readonly DateTimeOffset Now = new(2006, 10, 12, 16, 28, 34, TimeSpan.Zero);

    /// <summary>Creates the presentation and a master.</summary>
    internal static Presentation New()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("0b6c1c52-6a3e-4d0f-9e6c-51a0a9f0d3b7") });
        presentation.TimeProvider = new FixedTime();
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        return presentation;
    }

    /// <summary>Adds a layout whose placeholders are written like <c>title;body/half@1</c>: the type token, <c>|</c> for vertical, the size and the index.</summary>
    internal static SlideLayout AddLayout(Presentation presentation, string placeholders)
    {
        var layout = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(layout);
        presentation.Masters[0].Layouts.AttachLast(layout);
        foreach (string text in placeholders.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string rest = text;
            uint? index = null;
            if (rest.IndexOf('@', StringComparison.Ordinal) is >= 0 and var at)
            {
                index = uint.Parse(rest[(at + 1)..], CultureInfo.InvariantCulture);
                rest = rest[..at];
            }

            PlaceholderSize size = rest.Contains("/half", StringComparison.Ordinal) ? PlaceholderSize.Half : rest.Contains("/quarter", StringComparison.Ordinal) ? PlaceholderSize.Quarter : PlaceholderSize.Full;
            rest = rest.Split('/')[0];
            bool vertical = rest.EndsWith('|');
            var shape = new AutoShape
            {
                Placeholder = Placeholder.FromTypeToken(rest.TrimEnd('|'), index, vertical ? PlaceholderOrientation.Vertical : PlaceholderOrientation.Horizontal, size, hasCustomPrompt: true),
                Name = "Named by the author",
            };
            layout.Shapes.Shapes.Add(shape);
            Paragraph paragraph = TextBodyOwner.Ensure(shape).Paragraphs[0];
            _ = shape.Placeholder!.Value.Type switch
            {
                PlaceholderType.SlideNumber => Field(paragraph, FieldType.SlideNumber),
                PlaceholderType.DateTime => Field(paragraph, FieldType.DateTimeFormat(1)),
                _ => paragraph.AppendRun("Prompt") as InlineItem,
            };
        }

        return layout;
    }

    /// <summary>Writes the placeholders of a page in z-order: name, marker in the form of <see cref="AddLayout"/>, and whether it has a text body.</summary>
    internal static string Describe(SlideBase page)
    {
        return string.Join("; ", page.Shapes.Shapes.Select(static shape =>
        {
            Placeholder marker = shape.Placeholder!.Value;
            return shape.Name + "=" + marker.TypeToken + (marker.Orientation == PlaceholderOrientation.Vertical ? "|" : string.Empty)
                + (marker.Size == PlaceholderSize.Full ? string.Empty : "/" + marker.Size.ToString().ToLowerInvariant())
                + (marker.Index is { } index ? "@" + index.ToString(CultureInfo.InvariantCulture) : string.Empty)
                + (((ITextBodyOwner)shape).TextBody is null ? " no text" : string.Empty);
        }));
    }

    internal static string Ids(Presentation presentation)
    {
        return string.Join(' ', presentation.Slides.Select(static slide => slide.Id));
    }

    internal static Slide[] AddSlides(Presentation presentation, int count)
    {
        SlideLayout layout = presentation.Layouts.Count > 0 ? presentation.Layouts[0] : AddLayout(presentation, "title");
        return [.. Enumerable.Range(0, count).Select(_ => presentation.Slides.Add(layout))];
    }

    internal static PresentationHistory History(Presentation presentation)
    {
        return presentation.EnableHistory(HistoryOptions.Default);
    }

    internal static CollectingDiagnosticsSink Collect(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        return sink;
    }

    private static TextField Field(Paragraph paragraph, FieldType type)
    {
        TextField field = paragraph.AppendField(type);
        field.CachedText = "old";
        return field;
    }

    internal sealed class FixedTime : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return Now;
        }
    }
}
