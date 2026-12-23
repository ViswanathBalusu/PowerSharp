// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

// The sources, targets and messages the object operations share.
internal static class ObjectOperationSupport
{
    internal const string SourceNotFound = "PSA1502";
    internal const string InvalidOleSource = "PSA1505";
    internal const string LinkNotAllowed = "PSA1506";
    internal const string ZoomTargetNotFound = "PSA1507";
    internal const string SummaryNeedsSection = "PSA1508";
    internal const string InvalidInk = "PSA1509";
    internal const string ActiveXNotAllowed = "PSA1510";
    internal const string ActiveXNotEditable = "PSA1511";
    internal const string InvalidModel = "PSA1513";
    internal const string WrongKind = "PSA1514";
    internal const string NoPreview = "PSA1516";

    internal static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    internal static void Report(ValidationContext context, string code, string pointer, string? detail, string? target = null, IReadOnlyList<string>? expected = null, string? found = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected, found, PsaCodes.DefaultHint(code) is { Length: > 0 } hint ? hint : detail);
    }

    internal static ReadOnlyMemory<byte> Read(ApplyContext context, MediaSourceSpecJson source)
    {
        using Stream content = context.Presentation.Blobs.Get(MediaSources.Take(source).Blob).OpenRead();
        byte[] bytes = new byte[content.Length];
        content.ReadExactly(bytes);
        return bytes;
    }

    // A problem is PSA1502 for the source and PSA1501 for bytes that are no picture.
    internal static void CheckImage(MediaSourceSpecJson? source, string pointer, ValidationContext context)
    {
        if (source is not null && MediaSources.Resolve(context, source, pointer, SourceUse.Picture) is { } picture)
        {
            _ = MediaSources.IsPicture(context, picture, pointer);
        }
    }

    internal static PictureFill? Picture(ApplyContext context, MediaSourceSpecJson? source)
    {
        return source is null
            ? null
            : new PictureFill(new Blip(MediaSources.AddPicture(context.Presentation, MediaSources.Take(source))), null, new StretchMode(null));
    }

    // Resolves a ref without reporting, so that each operation reports its own code.
    internal static bool TryFind<TNode>(ValidationContext context, string target, [NotNullWhen(true)] out TNode? node)
        where TNode : class
    {
        node = null;
        if (context.Aliases.Expand(target, context.OperationIndex, "/ops/" + Number(context.OperationIndex), out string expanded) is null
            && RefAliases.TryNormalize(context.Presentation, expanded, out ElementRef? reference)
            && context.Resolver.TryResolve(context.Presentation, reference, out object? found, out _))
        {
            node = found as TNode;
        }

        return node is not null;
    }

    internal static bool ResolveBounds(BoundsJson bounds, ValidationContext context, out Rect2D result)
    {
        if (!bounds.TryResolve(context, "/bounds", context.Presentation.SlideSize, out result))
        {
            return false;
        }

        if (result.Width.Emu <= 0 || result.Height.Emu <= 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/bounds", "The bounds need a width and a height.", null, ["positive width and height"], null, "Give width and height above zero.");
            return false;
        }

        return true;
    }

    internal static Rect2D Bounds(ApplyContext context, BoundsJson bounds)
    {
        return bounds.TryResolve(new ValidationContext(context.Presentation, context.OperationIndex), "/bounds", context.Presentation.SlideSize, out Rect2D result)
            ? result
            : throw new InvalidOperationException("Validated bounds can not be resolved.");
    }

    internal static TShape? Target<TShape>(string target, ValidationContext context, string kind)
        where TShape : Shape
    {
        if (!context.TryResolveTarget(target, "/target", out Shape? shape))
        {
            return null;
        }

        if (shape is TShape typed)
        {
            return typed;
        }

        Report(context, WrongKind, "/target", "Give the ref of " + kind + ".", target, [kind], shape.GetType().Name);
        return null;
    }
}
