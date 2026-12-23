// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>
/// Wraps the shapes of each use of a form in a group shape (spec 31 FR-IMP-303, T31.22.03). A form that gives one shape gets no group: PowerPoint has none with a single
/// shape, and a form around another one would only repeat it.
/// </summary>
internal sealed class FormGrouping
{
    private readonly IReadOnlyList<PageMark> _marks;
    private readonly Dictionary<FormInvocation, int> _first = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FormInvocation, int> _last = new(ReferenceEqualityComparer.Instance);
    private readonly List<(Shape Shape, FormInvocation? Form)> _added = [];

    /// <summary>Initializes the grouping of a page.</summary>
    /// <param name="marks">The marks of the page in painting order, which the orders of the shapes count.</param>
    public FormGrouping(IReadOnlyList<PageMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        _marks = marks;
        for (int i = 0; i < marks.Count; i++)
        {
            for (FormInvocation? form = marks[i].Form; form is not null; form = form.Parent)
            {
                _ = _first.TryAdd(form, i);
                _last[form] = i;
            }
        }
    }

    /// <summary>Finds the innermost form around two others.</summary>
    /// <param name="first">A form, or <see langword="null"/> for the page.</param>
    /// <param name="second">Another one.</param>
    /// <returns>The form, or <see langword="null"/> for the page.</returns>
    public static FormInvocation? FindCommon(FormInvocation? first, FormInvocation? second)
    {
        while (!ReferenceEquals(first, second) && first is not null && second is not null)
        {
            if (first.Depth >= second.Depth)
            {
                first = first.Parent;
            }
            else
            {
                second = second.Parent;
            }
        }

        return ReferenceEquals(first, second) ? first : null;
    }

    /// <summary>
    /// Sorts what becomes shapes so that the parts of each form follow each other. Reading order can move text later in the page: text of a form does not leave the form, and
    /// other text comes before a form that it would get into.
    /// </summary>
    /// <typeparam name="T">The kind of the parts.</typeparam>
    /// <param name="parts">The parts, sorted by their order.</param>
    /// <param name="getPlace">Gets the order and the form of a part.</param>
    /// <returns>The parts in their final order.</returns>
    public IReadOnlyList<T> Arrange<T>(IReadOnlyList<T> parts, Func<T, (int Order, FormInvocation? Form)> getPlace)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(getPlace);
        return [.. parts.Select(part => (Part: part, Key: GetKey(getPlace(part)))).OrderBy(static part => part.Key.Order).ThenBy(static part => part.Key.Depth).Select(static part => part.Part)];
    }

    /// <summary>Records a shape that was added to the slide.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="form">Its form, or <see langword="null"/>.</param>
    public void Add(Shape shape, FormInvocation? form)
    {
        _added.Add((shape, form));
    }

    /// <summary>Groups the shapes that were added, the innermost forms first.</summary>
    /// <param name="tree">The shapes of the slide.</param>
    public void Group(ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        Dictionary<FormInvocation, List<Shape>> members = new(ReferenceEqualityComparer.Instance);
        foreach ((Shape shape, FormInvocation? form) in _added)
        {
            Put(form, shape);
        }

        // Forms that have shapes only inside of other forms get theirs while these are grouped.
        int deepest = members.Count == 0 ? -1 : members.Keys.Max(static form => form.Depth);
        for (int depth = deepest; depth >= 0; depth--)
        {
            foreach (FormInvocation form in members.Keys.Where(form => form.Depth == depth).OrderBy(form => _first[form]).ToArray())
            {
                List<Shape> shapes = members[form];
                if (shapes.Count > 1 && depth < ResourceLimits.Server.MaxGroupDepth)
                {
                    shapes = [tree.Group(shapes)];
                }

                shapes.ForEach(shape => Put(form.Parent, shape));
            }
        }

        void Put(FormInvocation? form, Shape shape)
        {
            if (form is null)
            {
                return;
            }

            if (!members.TryGetValue(form, out List<Shape>? shapes))
            {
                members.Add(form, shapes = []);
            }

            shapes.Add(shape);
        }
    }

    // Parts at the start of a form come in front of its shapes, those of forms further out first.
    private (int Order, int Depth) GetKey((int Order, FormInvocation? Form) place)
    {
        int order = place.Form is { } own && _last.TryGetValue(own, out int last) ? Math.Clamp(place.Order, _first[own], last) : place.Order;
        FormInvocation? stranger = null;
        int depth = place.Form is null ? -1 : place.Form.Depth;
        for (FormInvocation? form = _marks[order].Form; form is not null && form.Depth > depth; form = form.Parent)
        {
            stranger = form;
        }

        return stranger is null ? (order, int.MaxValue) : (_first[stranger], depth);
    }
}
