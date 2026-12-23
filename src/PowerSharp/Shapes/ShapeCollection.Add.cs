// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Shapes;

/// <content>The factories of auto shapes, text boxes and lines (spec 09 sections 3.4 and 6.16, FR-SHP-250 to FR-SHP-258).</content>
/// <remarks>
/// A factory checks its arguments, builds the shape while it is detached, and inserts it as the one change that the presentation records: one version step and one undo step
/// (FR-SHP-256). When it throws, nothing changed and no ID was used.
/// </remarks>
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Adds a preset shape, for example a rectangle or an arrow, in front of every other shape of this collection (FR-SHP-250).
    /// </summary>
    /// <remarks>
    /// The shape is called by its preset and a number, such as <c>Rectangle 4</c> (<see cref="Presentation.ShapeNaming"/>). Its formatting is the default for shapes of the theme of the page
    /// when the theme has one, else the style that PowerPoint gives a new shape: filled and outlined in the first accent color, with centred text. It is never a placeholder.
    /// </remarks>
    /// <param name="preset">The preset.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection (the slide, or the child space of a group). The width and the height may be zero and must not be negative.</param>
    /// <param name="text">The text, or <see langword="null"/> for none. Line feeds, carriage returns and U+2029 start a new paragraph; U+000B and U+2028 are line breaks inside one.</param>
    /// <returns>The new shape.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is <see cref="PresetShape.Unknown"/> or not a member of the enumeration, or <paramref name="bounds"/> has a negative size or is outside the coordinate range of a slide.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"><paramref name="text"/> exceeds a limit of the text model, or every shape ID of the tree is used.</exception>
    public AutoShape AddAutoShape(PresetShape preset, Rect2D bounds, string? text = null)
    {
        return InsertAutoShape(Count, preset, bounds, text);
    }

    /// <summary>
    /// Inserts a preset shape at <paramref name="index"/>; the shapes from that position on move one step to the front. Otherwise it is <see cref="AddAutoShape"/>.
    /// </summary>
    /// <param name="index">The z position, from 0 (backmost) to <see cref="ModelCollection{T}.Count"/> (frontmost) inclusive.</param>
    /// <param name="preset">The preset.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The new shape.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the count, <paramref name="preset"/> is <see cref="PresetShape.Unknown"/> or not a member of the enumeration, or <paramref name="bounds"/> has a negative size or is outside the coordinate range of a slide.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"><paramref name="text"/> exceeds a limit of the text model, or every shape ID of the tree is used.</exception>
    public AutoShape InsertAutoShape(int index, PresetShape preset, Rect2D bounds, string? text = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        ModelProperty.ThrowIfUndefined(preset, nameof(preset));
        if (preset == PresetShape.Unknown)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), preset, "PresetShape.Unknown stands for a preset of a file that PowerSharp does not know; choose a preset to draw.");
        }

        var shape = new AutoShape
        {
            DeclaredTransform = CreateFrame(bounds, null, null, nameof(bounds)),
            DeclaredGeometry = PresetGeometry.Create(preset),
        };
        ShapeDefaults.ApplyToAutoShape(shape, FindTheme());
        SetInitialText(shape.TextBody!, text);
        return InsertNew(index, shape, NamingOptions.GetPresetName(preset));
    }

    /// <summary>
    /// Adds a text box in front of every other shape of this collection (FR-SHP-251): a rectangle without fill and line that wraps its text at its width and fits its height to the text.
    /// </summary>
    /// <remarks>
    /// The default for text boxes of the theme of the page replaces that formatting when the theme has one. The height is that of <paramref name="bounds"/> until the text is laid out again, which
    /// PowerPoint does when the text is edited.
    /// </remarks>
    /// <param name="bounds">The frame, in the coordinates of this collection (the slide, or the child space of a group). The width and the height may be zero and must not be negative.</param>
    /// <param name="text">The text, or <see langword="null"/> for none. Line feeds, carriage returns and U+2029 start a new paragraph; U+000B and U+2028 are line breaks inside one.</param>
    /// <returns>The new text box: an auto shape whose <see cref="AutoShape.IsTextBox"/> is set.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> has a negative size or is outside the coordinate range of a slide.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"><paramref name="text"/> exceeds a limit of the text model, or every shape ID of the tree is used.</exception>
    public AutoShape AddTextBox(Rect2D bounds, string? text = null)
    {
        var shape = new AutoShape
        {
            IsTextBox = true,
            DeclaredTransform = CreateFrame(bounds, null, null, nameof(bounds)),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle),
        };
        ShapeDefaults.ApplyToTextBox(shape, FindTheme());
        SetInitialText(shape.TextBody!, text);
        return InsertNew(Count, shape, NamingOptions.TextBox);
    }

    /// <summary>
    /// Adds a straight line from one point to another in front of every other shape of this collection (FR-SHP-252). It is a connector whose ends are free.
    /// </summary>
    /// <remarks>
    /// The frame of the line is the box of the two points, flipped so that the line starts at <paramref name="from"/>; arrowheads of the formatting therefore stand at the ends that their names say.
    /// Its formatting is the default for lines of the theme of the page when the theme has one, else a thin line in the first accent color.
    /// </remarks>
    /// <param name="from">The start, in the coordinates of this collection (the slide, or the child space of a group).</param>
    /// <param name="to">The end.</param>
    /// <returns>The new line.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A point, or the distance of the points, is outside the coordinate range of a slide.</exception>
    public Connector AddLine(Point2D from, Point2D to)
    {
        _ = TransformValidation.CheckOffset(from, nameof(from));
        _ = TransformValidation.CheckOffset(to, nameof(to));
        var frame = new Rect2D(
            new Point2D(Length.Min(from.X, to.X), Length.Min(from.Y, to.Y)),
            new Size2D((to.X - from.X).Abs(), (to.Y - from.Y).Abs()));
        var line = new Connector
        {
            DeclaredTransform = CreateFrame(frame, to.X < from.X ? true : null, to.Y < from.Y ? true : null, nameof(to)),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.Line),
        };
        ShapeDefaults.ApplyToLine(line, FindTheme());
        return InsertNew(Count, line, NamingOptions.GetPresetName(PresetShape.Line));
    }

    // A connector without ends, in the form that AddLine gives a line; connectShapes glues and routes it.
    internal Connector AddStraightConnector()
    {
        var connector = new Connector
        {
            DeclaredTransform = CreateFrame(default, null, null, nameof(Connector)),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.StraightConnector1),
        };
        ShapeDefaults.ApplyToLine(connector, FindTheme());
        return InsertNew(Count, connector, NamingOptions.GetPresetName(PresetShape.StraightConnector1));
    }

    /// <summary>
    /// Adds a connector between two ends and routes it as PowerPoint does (FR-SHP-183, spec 09 section 6.9): a straight line, an elbow or a curve from the first end to the second.
    /// </summary>
    /// <param name="routing">The kind of route.</param>
    /// <param name="start">The first end.</param>
    /// <param name="end">The second end.</param>
    /// <returns>The connector, appended to this collection.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The routing is not defined, a point is outside the coordinates of the format, or a shape has no connection site of that index.</exception>
    /// <exception cref="ArgumentException">A shape of an end is not on the page of the collection, or is a group.</exception>
    public Connector AddConnector(ConnectorRouting routing, ConnectorEndpoint start, ConnectorEndpoint end)
    {
        ModelProperty.ThrowIfUndefined(routing, nameof(routing));
        CheckEndpoint(start, nameof(start));
        CheckEndpoint(end, nameof(end));

        // A free end is read back from the frame below; the corner of a glued end does not matter, as routing replaces it.
        Point2D from = start.Point;
        Point2D to = end.Point;
        var box = new Rect2D(
            new Point2D(Length.Min(from.X, to.X), Length.Min(from.Y, to.Y)),
            new Size2D((to.X - from.X).Abs(), (to.Y - from.Y).Abs()));
        var connector = new Connector
        {
            DeclaredTransform = CreateFrame(box, to.X < from.X ? true : null, to.Y < from.Y ? true : null, nameof(end)),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.StraightConnector1),
        };
        ShapeDefaults.ApplyToLine(connector, FindTheme());

        using var batch = ChangeBatch.Begin((ModelNode)Owner);
        GiveIdentity(connector);
        Insert(Count, connector);
        bool routed = false;
        try
        {
            connector.Start = start.Shape is { } first ? new ConnectionEnd(first.Id, start.SiteIndex) : null;
            connector.End = end.Shape is { } second ? new ConnectionEnd(second.Id, end.SiteIndex) : null;
            (ResolvedEnd a, ResolvedEnd b) = ConnectionResolver.Resolve(connector);
            ConnectorRouter.Apply(connector, ConnectorRouter.Route(a, b, routing));
            routed = true;
        }
        finally
        {
            if (!routed)
            {
                _ = Remove(connector);
            }
        }

        string name = NamingOptions.GetPresetName(((PresetGeometry)connector.CurrentGeometry).Preset);
        connector.Name = connector.HasId ? name + " " + (connector.Id - 1).ToString(CultureInfo.InvariantCulture) : name;
        return connector;
    }

    private void CheckEndpoint(ConnectorEndpoint end, string paramName)
    {
        if (end.Shape is not { } shape)
        {
            _ = TransformValidation.CheckOffset(end.Point, paramName);
            return;
        }

        if (OwningTree is not { } tree || !ReferenceEquals(shape.Tree, tree))
        {
            throw new ArgumentException("The shape of the end is not on the page of this collection.", paramName);
        }

        if (shape is GroupShape)
        {
            throw new ArgumentException("Groups have no connection sites; glue the end to a shape inside the group.", paramName);
        }

        int sites = ConnectionResolver.ResolveAll(shape).Length;
        if (end.SiteIndex >= sites)
        {
            throw new ArgumentOutOfRangeException(paramName, end.SiteIndex, "The shape has " + sites.ToString(CultureInfo.InvariantCulture) + " connection sites.");
        }
    }

    private ShapeNamingOptions NamingOptions => FindPresentation()?.ShapeNaming ?? ShapeNamingOptions.Default;

    /// <summary>
    /// Inserts a finished, detached shape that a factory made, after it gave the shape its default name <c>"&lt;display name&gt; &lt;ID - 1&gt;"</c> (spec 09 section 6.16). The ID and the rest of the identity
    /// are given first, because the name holds the ID, so that the insertion is the one recorded change. In a group that is not part of a tree the shape has no ID yet and its name no number.
    /// </summary>
    /// <typeparam name="TShape">The type of the shape.</typeparam>
    /// <param name="index">A valid position.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="displayName">The display name of its kind.</param>
    /// <returns><paramref name="shape"/>.</returns>
    private TShape InsertNew<TShape>(int index, TShape shape, string displayName)
        where TShape : Shape
    {
        GiveIdentity(shape);
        shape.Name = shape.HasId ? displayName + " " + (shape.Id - 1).ToString(CultureInfo.InvariantCulture) : displayName;
        Insert(index, shape);
        return shape;
    }

    private static DeclaredTransform CreateFrame(Rect2D bounds, bool? flipHorizontal, bool? flipVertical, string paramName)
    {
        _ = TransformValidation.CheckOffset(bounds.Location, paramName);
        _ = TransformValidation.CheckExtent(bounds.Size, paramName);
        return new DeclaredTransform(bounds.Location, bounds.Size, null, flipHorizontal, flipVertical);
    }

    // The paragraphs of the text take the formatting of the one empty paragraph of the body (spec 11 section 6.6.1). TextBody.SetText (T11.12) is to replace this.
    private static void SetInitialText(TextBody body, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        // Checked as a whole, with the separators of paragraphs as line breaks, so that the message gives the index in the text of the caller.
        TextValidation.ThrowIfInvalidParagraphText(
            text.Replace('\r', TextValidation.LineSeparator).Replace('\n', TextValidation.LineSeparator).Replace(TextValidation.ParagraphSeparator, TextValidation.LineSeparator),
            nameof(text));
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] is not ('\r' or '\n' or TextValidation.ParagraphSeparator))
            {
                continue;
            }

            string paragraph = text[start..i];
            if (start == 0)
            {
                _ = body.InsertParagraph(0, paragraph);
                body.RemoveParagraphAt(1);
            }
            else
            {
                _ = body.AddParagraph(paragraph);
            }

            if (i + 1 < text.Length && text[i] == '\r' && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }
    }

    private Theme? FindTheme()
    {
        return ShapeDefaults.FindTheme(OwningTree?.Parent as SlideBase);
    }

    internal Presentation? FindPresentation()
    {
        ShapeTree? tree = OwningTree;
        return tree?.Presentation ?? (tree?.Parent as SlideBase)?.HomePresentation;
    }
}
