// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>An element part, wrapper, page stage and background made of delegates.</summary>
internal sealed class TestPart(Action<ElementContext> emit) : IElementPart, IElementWrapper
{
    /// <summary>Gets a part that draws nothing.</summary>
    public static TestPart Nothing { get; } = new(static _ => { });

    /// <summary>Gets a part that fills the local box of the shape with black.</summary>
    public static TestPart Box { get; } = new(DrawBox);

    /// <summary>Gets components that draw every shape as one black box and report nothing.</summary>
    public static SceneComponents Boxes { get; } = new() { Fill = Box, Text = Nothing, Line = Nothing };

    public void Emit(ElementContext element)
    {
        emit(element);
    }

    public void Open(ElementContext element)
    {
        emit(element);
    }

    private static void DrawBox(ElementContext element)
    {
        DisplayListBuilder builder = element.Builder;
        using BuilderScope transform = builder.Transform(element.Transform);
        var path = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(element.Size.Width, 0)).LineTo(new(element.Size.Width, element.Size.Height)).Close().ToPath();
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
    }
}

internal sealed class TestStage(Action<PageBuildState> run) : IPageStage, IBackgroundEmitter
{
    public void Run(PageBuildState page)
    {
        run(page);
    }

    public ColorF? GetPageColor(PageBuildRequest request)
    {
        return new ColorF(0, 0, 1, 1);
    }

    public void Emit(PageBuildState page)
    {
        run(page);
    }
}

internal sealed class TestTransforms(Func<GroupShape, Matrix3x2> group) : IGroupTransformSource
{
    public Matrix3x2 GetGroupTransform(GroupShape shape)
    {
        return group(shape);
    }

    public Matrix3x2 GetShapeTransform(Shape shape, out PowerSharp.Primitives.Geometry.SizeF size)
    {
        return SlideSpaceTransforms.Instance.GetShapeTransform(shape, out size);
    }
}
