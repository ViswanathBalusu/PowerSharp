// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary>The checks that the picture operations share.</summary>
internal static class PictureChecks
{
    private const int MaxName = 255;
    private const int MaxAltText = 4_000;

    /// <summary>Reads a focal point: <see langword="null"/> when none is given; reports <c>PSA1406</c> and <c>PSA1413</c>.</summary>
    public static FocalPoint? FocalPointOf(ValidationContext context, FocalPointJson? json)
    {
        if (json is null)
        {
            return null;
        }

        JsonElement value = json.Value;
        if (value.ValueKind == JsonValueKind.String && value.GetString() == "auto")
        {
            PictureErrors.Report(context, PictureErrors.NoService, "/focalPoint", "No service here finds the subject of an image; give x and y.");
            return null;
        }

        if (value.ValueKind == JsonValueKind.Object
            && value.TryGetProperty("x", out JsonElement x) && x.ValueKind == JsonValueKind.Number
            && value.TryGetProperty("y", out JsonElement y) && y.ValueKind == JsonValueKind.Number
            && x.GetDouble() is >= 0 and <= 1 && y.GetDouble() is >= 0 and <= 1)
        {
            return new FocalPoint(x.GetDouble(), y.GetDouble());
        }

        PictureErrors.Report(context, PictureErrors.FocalPointRange, "/focalPoint", "Give x and y from 0 to 1.");
        return null;
    }

    public static FocalPoint? Focus(FocalPointJson? json)
    {
        return json is null ? null : new FocalPoint(json.Value.GetProperty("x").GetDouble(), json.Value.GetProperty("y").GetDouble());
    }

    public static void Length(ValidationContext context, string? value, int max, string pointer)
    {
        if (value is not null && value.Length > max)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "The text is too long.", null, ["at most " + max.ToString(CultureInfo.InvariantCulture) + " characters"], value.Length.ToString(CultureInfo.InvariantCulture), "Shorten the text.");
        }
    }

    public static void Texts(ValidationContext context, AddPictureOperation operation)
    {
        Length(context, operation.Name, MaxName, "/name");
        Length(context, operation.AltText, MaxAltText, "/altText");
        Length(context, operation.Title, MaxAltText, "/title");
    }
}

internal static class AddPictureOperations
{
    public static void Validate(AddPictureOperation operation, ValidationContext context)
    {
        PictureChecks.Texts(context, operation);
        _ = PictureChecks.FocalPointOf(context, operation.FocalPoint);
        if ((operation.Target is null) == (operation.Placeholder is null))
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/target", "Give exactly one of target and placeholder.", expected: ["target", "placeholder"]);
        }
        else if (operation.Placeholder is { } holder)
        {
            if (operation.Bounds is not null || operation.Fit is not null || operation.ZIndex is not null)
            {
                PictureErrors.Report(context, PictureErrors.Conflicting, "/placeholder", "A placeholder fixes the place, the fit and the z-order; leave out bounds, fit and zIndex.");
            }

            if (context.TryResolveTarget(holder, "/placeholder", out Shape? shape) && !PicturePlaceholders.CanHoldPicture(shape))
            {
                PictureErrors.Report(context, PictureErrors.PlaceholderNotCapable, "/placeholder", "Give an empty picture, content or text placeholder.", ElementRef.Of(shape).ToString());
            }
        }
        else
        {
            ShapeCollection? parent = AddShapeOperations.CheckParent(operation.Target!, "/target", context);
            if (parent is not null && operation.ZIndex is { } index && (index < 0 || index > parent.Count))
            {
                context.Report(PsaCodes.ValueOutOfRange, "/zIndex", "zIndex is outside the shapes of the target.", null, ["0 to " + parent.Count.ToString(CultureInfo.InvariantCulture)], index.ToString(CultureInfo.InvariantCulture), "Leave zIndex out to put the picture on top.");
            }
        }

        _ = operation.Bounds?.TryResolve(context, "/bounds", context.Presentation.SlideSize, out _);
        ImageSource? source = ImageSourceResolver.Resolve(context, operation.Source, "/source", operation.SvgFallback);
        if (operation.Link == true && operation.Source?.Path is null)
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/link", "Only a path source can be linked.");
        }

        if (operation.Orientation == ImageOrientationMode.ReencodePixels && context.Layout.ImageTranscoder is null && source is not null)
        {
            PictureErrors.Report(context, PictureErrors.NoService, "/orientation", "Re-encoding needs the image processing of PowerSharp.Rendering.");
        }
    }

    public static void Apply(AddPictureOperation operation, ApplyContext context)
    {
        PresentationImage image = ImageSourceResolver.Add(context, ImageSourceResolver.Take(operation.Source));
        var options = new AddPictureOptions
        {
            Orientation = operation.Orientation ?? ImageOrientationMode.BakeIntoFrame,
            Transcoder = context.IsDryRun ? null : context.Layout.ImageTranscoder,
        };
        if (context.IsDryRun && options.Orientation == ImageOrientationMode.ReencodePixels)
        {
            // A dry run calls no service.
            options = options with { Orientation = ImageOrientationMode.BakeIntoFrame };
        }

        FocalPoint? focus = PictureChecks.Focus(operation.FocalPoint);
        PictureFrame frame;
        if (operation.Placeholder is { } holder)
        {
            Shape placeholder = context.ResolveTarget<Shape>(holder);
            bool crops = placeholder.Placeholder?.Type == PlaceholderType.Picture;
            ShapeCollection parent = ShapeTargets.SiblingsOf(placeholder);
            frame = parent.InsertPicture(placeholder, image.Reference, options);
            if (crops && focus is { } point && frame.NaturalSize is not null)
            {
                frame.CropToFill(point);
            }
        }
        else
        {
            ShapeCollection parent = AddShapeOperations.ParentOf(context.ResolveReference<object>(operation.Target!))!;
            SlideSize slide = context.Presentation.SlideSize;
            Rect2D? bounds = operation.Bounds is { } box ? new Rect2D(box.X.Resolve(slide.Width), box.Y.Resolve(slide.Height), box.Width.Resolve(slide.Width), box.Height.Resolve(slide.Height)) : null;
            frame = parent.AddPicture(image.Reference, bounds, operation.Fit, focus, options);
            if (operation.ZIndex is { } index && index < parent.Count - 1)
            {
                parent.Move(parent.Count - 1, index);
            }
        }

        if (operation.Name is { } name)
        {
            frame.Name = name;
        }

        if (operation.AltText is { } alt)
        {
            frame.AltText = alt;
        }

        if (operation.Title is { } title)
        {
            frame.AltTextTitle = title;
        }

        if (operation.Decorative is { } decorative)
        {
            frame.IsDecorative = decorative;
        }

        if (operation.LockAspect is { } locked)
        {
            frame.Locks = frame.Locks with { NoChangeAspect = locked };
        }

        if (operation.Link == true)
        {
            frame.SetLink(new Uri(operation.Source.Path!, UriKind.RelativeOrAbsolute));
        }

        context.ReportCreated(ElementRef.Of(frame));
    }
}
