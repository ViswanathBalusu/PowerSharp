// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Vision;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Ai.Accessibility;

/// <summary>An element that has no alternative text and needs one, with what a model has to know of its surroundings.</summary>
/// <param name="Shape">The element.</param>
/// <param name="Ref">Its ref.</param>
/// <param name="Slide">Its slide.</param>
/// <param name="Kind">The name of its kind, as a view of the deck has it.</param>
/// <param name="SlideTitle">The title of the slide; empty when it has none.</param>
/// <param name="NearbyText">The text of the slide that is closest to the element, the closest first.</param>
internal sealed record AltTextCandidate(Shape Shape, ElementRef Ref, Slide Slide, string Kind, string SlideTitle, string NearbyText)
{
    /// <summary>Draws the element as it is on the slide.</summary>
    internal VisionImage RenderCrop(CancellationToken cancellationToken)
    {
        return Slide.RenderForVision(new VisionRenderOptions { Crop = Ref, Marks = false }, cancellationToken);
    }
}

/// <summary>Finds the elements that need alternative text: pictures, charts, diagrams and drawings that are not decoration (FR-AIS-030, T39.10.01).</summary>
internal static class AltTextCandidates
{
    // What is near explains the element; the whole slide would only cost tokens.
    private const int MaxNearbyTexts = 4;
    private const int MaxNearbyLength = 800;

    /// <summary>Finds them.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The elements in the order of the slides, each from the back to the front.</returns>
    internal static IReadOnlyList<AltTextCandidate> Find(Presentation presentation, CancellationToken cancellationToken)
    {
        var found = new List<AltTextCandidate>();
        foreach (Slide slide in presentation.Slides)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Shape> shapes = DecorativeClassifier.Classify(slide).NeedsAltText;
            if (shapes.Count == 0)
            {
                continue;
            }

            string title = slide.GetTitle() ?? string.Empty;
            List<(Rect2D Bounds, string Text)> texts = [.. TextsOf(slide).Where(item => item.Text != title.Trim())];
            found.AddRange(shapes.Select(shape =>
                new AltTextCandidate(shape, ElementRef.Of(shape), slide, DecorativeClassifier.KindOf(shape), title, Nearby(shape.GetSlideBounds(), texts))));
        }

        return found;
    }

    private static IEnumerable<(Rect2D Bounds, string Text)> TextsOf(Slide slide)
    {
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (!shape.IsHidden && shape is ITextBodyOwner owner && owner.TextBody is { } body && string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text)).Trim() is { Length: > 0 } text)
            {
                yield return (shape.GetSlideBounds(), text);
            }
        }
    }

    private static string Nearby(Rect2D bounds, List<(Rect2D Bounds, string Text)> texts)
    {
        var nearby = new StringBuilder();
        foreach ((_, string text) in texts.OrderBy(item => Distance(bounds, item.Bounds)).Take(MaxNearbyTexts))
        {
            int room = MaxNearbyLength - nearby.Length;
            if (room <= 0)
            {
                break;
            }

            // A cut never goes through a pair of surrogates.
            int length = text.Length <= room ? text.Length : char.IsHighSurrogate(text[room - 1]) ? room - 1 : room;
            _ = nearby.Append(nearby.Length == 0 ? string.Empty : "\n").Append(text, 0, length);
        }

        return nearby.ToString();
    }

    // The gap between two shapes, zero when they touch.
    private static double Distance(Rect2D a, Rect2D b)
    {
        double x = Math.Max(0, Math.Max((double)a.Left.Emu - b.Right.Emu, (double)b.Left.Emu - a.Right.Emu));
        double y = Math.Max(0, Math.Max((double)a.Top.Emu - b.Bottom.Emu, (double)b.Top.Emu - a.Bottom.Emu));
        return (x * x) + (y * y);
    }
}
