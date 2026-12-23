// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Animation;

/// <summary>The deck <c>team-authored/animations-shape-edits</c>, in which PowerPoint changed a shape on the slide behind each slide (corpus/animation/edits/README.md).</summary>
internal static class ShapeEditDeck
{
    /// <summary>Makes edits as PowerPoint made them, and compares the timings.</summary>
    /// <param name="edits">What to do for each edit, by its name in the deck.</param>
    public static void Compare(params (string Name, Action<Slide> Edit)[] edits)
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-shape-edits");
        var problems = new List<string>();
        foreach ((string name, Action<Slide> edit) in edits)
        {
            int found = Enumerable.Range(0, presentation.Slides.Count).First(i => presentation.Slides[i].Name?.StartsWith("after", StringComparison.Ordinal) == true && presentation.Slides[i].Name!.EndsWith(" " + name, StringComparison.Ordinal));
            Slide slide = presentation.Slides[found - 1];
            edit(slide);
            if (EditDeck.Difference(presentation.Slides[found].Timing, slide.Timing) is { Length: > 0 } difference)
            {
                problems.Add(name + ": " + difference);
            }
        }

        if (problems.Count > 0)
        {
            Assert.Fail(string.Join("\n", problems));
        }
    }

    public static Shape Find(Slide slide, string name)
    {
        return slide.Shapes.Descendants().First(shape => shape.Name == name);
    }

    public static void Remove(Slide slide, string name)
    {
        Shape shape = Find(slide, name);
        _ = shape.ParentCollection!.Remove(shape);
    }
}
