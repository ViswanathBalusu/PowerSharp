// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Binding.Expressions;

namespace PowerSharp.Binding;

/// <summary>
/// Binds the slides of a deck. A slide with a shape that has <c>bind:each=path</c> is replaced by one copy for each item, bound with the item as its scope (FR-ENH-042).
/// </summary>
/// <param name="presentation">The deck.</param>
/// <param name="session">The binding.</param>
internal sealed class SlideRepeater(Presentation presentation, BindingSession session)
{
    /// <summary>Gets the slides that were made.</summary>
    public List<Slide> Created { get; } = [];

    /// <summary>Gets the refs of the slides of the template that are gone.</summary>
    public List<ElementRef> Removed { get; } = [];

    /// <summary>Binds every slide.</summary>
    /// <param name="root">The scope of the data.</param>
    public void BindAll(BindingScope root)
    {
        foreach (Slide slide in (Slide[])[.. presentation.Slides])
        {
            session.ThrowIfCancelled();
            if (SlideMarkers.Find(slide, session) is not { } markers)
            {
                continue;
            }

            if (markers.Each is not null)
            {
                Repeat(slide, markers, root);
            }
            else if (SlideConditionals.Holds(markers, root, session))
            {
                ShapeBinder.BindPage(slide, root, session, depth: 0);
            }
            else
            {
                Remove(slide);
            }
        }
    }

    private void Repeat(Slide template, SlideMarkers markers, BindingScope root)
    {
        session.Current = markers.EachShape;
        session.Limits.RequireDepth(1);
        BindingOutcome outcome = session.GetItems(markers.Each!, root, markers.EachShape, out IEnumerable<BindingScope> items);
        if (outcome == BindingOutcome.Kept)
        {
            session.Current = null;
            return;
        }

        session.Template = template;
        int position = presentation.Slides.IndexOf(template) + 1;
        foreach (BindingScope item in items)
        {
            session.ThrowIfCancelled();
            session.Current = markers.EachShape;
            if (!SlideConditionals.Holds(markers, item, session))
            {
                continue;
            }

            session.Limits.AddSlides(1);
            Slide copy = presentation.Slides.InsertClone(position++, template);
            Created.Add(copy);
            ShapeBinder.BindPage(copy, item, session, depth: 1);
        }

        session.Template = null;
        session.Current = null;
        Remove(template);
    }

    private void Remove(Slide slide)
    {
        session.Changing?.Invoke(slide);
        Removed.Add(ElementRef.Of(slide));
        presentation.Slides.Remove(slide);
    }
}
