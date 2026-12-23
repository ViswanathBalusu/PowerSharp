// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Formatting;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary><c>addModel3D</c>: adds a 3D model from a binary glTF 2.0 file (spec 15 section 12.3).</summary>
public sealed record AddModel3DOperation() : DeckOperation("addModel3D")
{
    /// <summary>Gets the slide or group the model goes on.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the GLB data.</summary>
    public required MediaSourceSpecJson Source { get; init; }

    /// <summary>Gets the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the picture shown for the model; a generic one is used when it is absent.</summary>
    public MediaSourceSpecJson? Poster { get; init; }

    /// <summary>Gets changes to the default view.</summary>
    public Model3DViewJson? View { get; init; }
}

internal static class AddModel3DOperations
{
    internal static void Validate(AddModel3DOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Parent, "/parent", context);
        _ = ObjectOperationSupport.ResolveBounds(operation.Bounds, context, out _);
        if (MediaSources.Resolve(context, operation.Source, "/source", SourceUse.File) is { } source)
        {
            using Stream content = context.Presentation.Blobs.Get(source.Blob).OpenRead();
            GlbValidationResult result = GlbValidator.Validate(content);
            if (!result.IsValid)
            {
                ObjectOperationSupport.Report(context, ObjectOperationSupport.InvalidModel, "/source", result.Reason);
            }
        }

        ObjectOperationSupport.CheckImage(operation.Poster, "/poster", context);
        Model3DViewJson.Validate(operation.View, "/view", context);
    }

    internal static void Apply(AddModel3DOperation operation, ApplyContext context)
    {
        object parent = context.ResolveReference<object>(operation.Parent);
        ShapeCollection shapes = AddShapeOperations.ParentOf(parent)!;
        Rect2D bounds = ObjectOperationSupport.Bounds(context, operation.Bounds);
        PictureFill? poster = ObjectOperationSupport.Picture(context, operation.Poster);
        using Stream content = context.Presentation.Blobs.Get(MediaSources.Take(operation.Source).Blob).OpenRead();
        Model3DFrame frame = shapes.AddModel3D(content, bounds, poster);
        if (operation.View is { } view)
        {
            // The given poster shows the given view, so it is not stale.
            frame.View = view.ApplyTo(frame.View);
            if (poster is not null)
            {
                frame.Poster = poster;
            }
        }

        context.ReportCreated(ElementRef.Of(frame));
    }
}
