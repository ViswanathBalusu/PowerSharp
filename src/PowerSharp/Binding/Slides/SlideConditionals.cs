// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Binding.Expressions;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>What the markers on a slide say about the slide as a whole.</summary>
/// <param name="Each">The path that repeats the slide, or <see langword="null"/>.</param>
/// <param name="EachShape">The shape with that marker.</param>
/// <param name="Conditions">The markers of the shapes whose conditions mean the slide.</param>
internal sealed record SlideMarkers(BindingPath? Each, Shape? EachShape, IReadOnlyList<BindingMarkers> Conditions)
{
    /// <summary>Finds the markers of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="session">Gets the errors.</param>
    /// <returns>The markers, or <see langword="null"/> after an error.</returns>
    public static SlideMarkers? Find(Slide slide, BindingSession session)
    {
        BindingPath? each = null;
        Shape? eachShape = null;
        var conditions = new List<BindingMarkers>();
        int errors = session.Errors.Count;
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (BindingMarkers.Read(shape, session) is not { } markers)
            {
                continue;
            }

            if (markers.Each is { } marker)
            {
                if (each is not null)
                {
                    session.Fail("The slide has more than one marker 'bind:each=path'.", ["one 'bind:each=path' on a slide"], "another one", node: shape);
                    return null;
                }

                each = marker.Path;
                eachShape = shape;
            }

            // A condition next to "bind:each=", or on a shape that shows nothing, means the slide.
            if (markers.Conditions.Any() && (markers.Each is not null || markers.IsMarkerOnly()))
            {
                conditions.Add(markers);
            }
        }

        return session.Errors.Count > errors ? null : new SlideMarkers(each, eachShape, conditions);
    }
}

/// <summary>Decides which slides stay (FR-ENH-043): a slide whose marker shape has <c>bind:if=path</c> goes away when the condition is false. Its section keeps the others.</summary>
internal static class SlideConditionals
{
    /// <summary>Tells whether a slide stays.</summary>
    /// <param name="markers">The markers of the slide.</param>
    /// <param name="scope">The scope; for a repeated slide, that of the item.</param>
    /// <param name="session">The binding.</param>
    /// <returns><see langword="true"/> when every condition holds.</returns>
    public static bool Holds(SlideMarkers markers, BindingScope scope, BindingSession session)
    {
        return markers.Conditions.All(condition => condition.Holds(scope, session));
    }
}
