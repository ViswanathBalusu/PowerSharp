// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Imaging;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Accessibility;

/// <summary>Which kinds of content the slides of a deck have, so that a criterion without anything to apply to can be told from one that is met.</summary>
internal static class DeckContentCensus
{
    /// <summary>Looks at every slide, hidden ones included, as the lint rules do. Hidden shapes and footers do not count.</summary>
    internal static HashSet<AccessibilitySubject> Of(Presentation presentation, CancellationToken cancellationToken)
    {
        var found = new HashSet<AccessibilitySubject>();
        foreach (Slide slide in presentation.Slides)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = found.Add(AccessibilitySubject.Slides);
            if (slide.Transition is { } transition)
            {
                if (transition.AdvanceAfter is not null)
                {
                    _ = found.Add(AccessibilitySubject.AutoAdvance);
                }

                if (transition.Kind != TransitionKind.None)
                {
                    _ = found.Add(AccessibilitySubject.Motion);
                }
            }

            if (slide.Timing is { HasRoot: true } timing)
            {
                _ = found.Add(AccessibilitySubject.Motion);
                if (timing.InteractiveSequences.Count > 0)
                {
                    _ = found.Add(AccessibilitySubject.Interactive);
                }
            }

            foreach (Shape shape in ContentRules.Shapes(slide))
            {
                Add(found, presentation, shape);
            }
        }

        return found;
    }

    private static void Add(HashSet<AccessibilitySubject> found, Presentation presentation, Shape shape)
    {
        if (shape.ClickAction is not null || shape.HoverAction is not null)
        {
            _ = found.Add(AccessibilitySubject.Links);
            _ = found.Add(AccessibilitySubject.Interactive);
        }

        AddText(found, shape);
        switch (shape.Kind)
        {
            case ShapeKind.Group:
                return;
            case ShapeKind.TextBox or ShapeKind.Table:
                break;
            case ShapeKind.AutoShape:
                // An empty placeholder draws nothing in a show.
                if (shape.Placeholder is null)
                {
                    _ = found.Add(AccessibilitySubject.Graphics);
                }

                break;
            case ShapeKind.Connector:
                _ = found.Add(AccessibilitySubject.Graphics);
                break;
            default:
                _ = found.Add(AccessibilitySubject.Graphics);
                _ = found.Add(AccessibilitySubject.NonText);
                AddObject(found, presentation, shape);
                break;
        }

        _ = found.Add(AccessibilitySubject.Content);
    }

    private static void AddObject(HashSet<AccessibilitySubject> found, Presentation presentation, Shape shape)
    {
        switch (shape.Kind)
        {
            case ShapeKind.Audio or ShapeKind.Video:
                _ = found.Add(AccessibilitySubject.Media);
                _ = found.Add(AccessibilitySubject.Motion);
                _ = found.Add(AccessibilitySubject.Interactive);
                if (shape.Kind == ShapeKind.Video)
                {
                    _ = found.Add(AccessibilitySubject.Video);
                }

                break;
            case ShapeKind.Chart or ShapeKind.SmartArt or ShapeKind.LegacyDiagram:
                _ = found.Add(AccessibilitySubject.Text);
                break;
            case ShapeKind.Picture:
                if ((shape as PictureFrame)?.Image is { } image && presentation.ImagesOrNull?.FindForUse(image)?.Format == ImageFormat.Gif)
                {
                    _ = found.Add(AccessibilitySubject.Motion);
                }

                break;
            default:
                // Zooms, embedded objects, 3D models, controls and kinds that are not known.
                _ = found.Add(AccessibilitySubject.Interactive);
                break;
        }
    }

    private static void AddText(HashSet<AccessibilitySubject> found, Shape shape)
    {
        foreach (InlineItem item in ContentRules.Bodies(shape).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items))
        {
            RunProperties? properties = item switch
            {
                Run run when run.Text.Length > 0 => run.Properties,
                TextField field => field.Properties,
                _ => null,
            };
            if (properties is null)
            {
                continue;
            }

            _ = found.Add(AccessibilitySubject.Text);
            if (properties.ClickHyperlink is not null)
            {
                _ = found.Add(AccessibilitySubject.Links);
                _ = found.Add(AccessibilitySubject.Interactive);
                return;
            }
        }
    }
}
