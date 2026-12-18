// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Tests.Sections;

/// <summary>
/// Fixtures and descriptions shared by the section tests: presentations with numbered slides, and a text form of the slide order and
/// of the sections that the tests write down by hand as the expected value.
/// </summary>
internal static class SectionTestSupport
{
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");

    internal static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // Appends a slide the way a reader does: it is attached at the end of the slides.
    internal static Slide AddSlide(Presentation presentation)
    {
        return InsertSlide(presentation, presentation.Slides.Count);
    }

    internal static Slide InsertSlide(Presentation presentation, int index)
    {
        Slide slide = NewSlide(presentation);
        presentation.Slides.AttachAt(index, slide);
        return slide;
    }

    // A slide with an ID that is not part of the presentation yet.
    internal static Slide NewSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        return slide;
    }

    internal static Slide[] AddSlides(Presentation presentation, int count)
    {
        var slides = new Slide[count];
        for (int i = 0; i < count; i++)
        {
            slides[i] = AddSlide(presentation);
        }

        return slides;
    }

    // The slide order as the numbers of the given slides, for example "0 2 1".
    internal static string Order(Presentation presentation, IReadOnlyDictionary<Slide, int> labels)
    {
        var text = new StringBuilder();
        foreach (Slide slide in presentation.Slides)
        {
            if (text.Length > 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(labels[slide]);
        }

        return text.ToString();
    }

    // The sections in order with the numbers of their slides, for example "A=[0,1] B=[] C=[2]", or "none" without sections. It reads
    // the live view of each section (Section.Slides), not the runs.
    internal static string Sections(Presentation presentation, IReadOnlyDictionary<Slide, int> labels)
    {
        if (presentation.Sections.Count == 0)
        {
            return "none";
        }

        var text = new StringBuilder();
        foreach (Section section in presentation.Sections)
        {
            if (text.Length > 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(section.Name).Append("=[");
            for (int i = 0; i < section.Slides.Count; i++)
            {
                if (i > 0)
                {
                    _ = text.Append(',');
                }

                _ = text.Append(labels[section.Slides[i]]);
            }

            _ = text.Append(']');
        }

        return text.ToString();
    }

    // The labels of slides created in order: the first slide is 0, the next 1, and so on.
    internal static Dictionary<Slide, int> Label(IReadOnlyList<Slide> slides)
    {
        var labels = new Dictionary<Slide, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < slides.Count; i++)
        {
            labels[slides[i]] = i;
        }

        return labels;
    }
}
