// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary>The kind of a new ActiveX control.</summary>
[JsonConverter(typeof(ActiveXControlKindConverter))]
public enum ActiveXControlKind
{
    /// <summary>A Windows Media Player control.</summary>
    WindowsMediaPlayer,
}

internal sealed class ActiveXControlKindConverter() : JsonStringEnumConverter<ActiveXControlKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary><c>addActiveXControl</c>: adds a Windows Media Player control to a slide (spec 15 section 12.3). The file can carry active content, so <see cref="AllowActiveX"/> must be true. Nothing is run.</summary>
public sealed record AddActiveXControlOperation() : DeckOperation("addActiveXControl")
{
    /// <summary>Gets the slide the control goes on.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the kind.</summary>
    public required ActiveXControlKind Kind { get; init; }

    /// <summary>Gets the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets values of properties of the control, such as <c>URL</c>; a null value removes a property.</summary>
    public IReadOnlyDictionary<string, string?>? Properties { get; init; }

    /// <summary>Gets whether the caller allows a control to be created; it must be true.</summary>
    public bool? AllowActiveX { get; init; }
}

internal static class AddActiveXControlOperations
{
    private const string Url = "URL";

    internal static void Validate(AddActiveXControlOperation operation, ValidationContext context)
    {
        if (operation.AllowActiveX != true)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.ActiveXNotAllowed, "/allowActiveX", "Set allowActiveX to true when the user wants a file with an ActiveX control.", null, ["true"]);
        }

        if (context.TryResolveTarget(operation.Parent, "/parent", out object? parent) && parent is not Slide)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/parent", "Give the ref of a slide.", operation.Parent, ["a slide"], parent.GetType().Name);
        }

        _ = ObjectOperationSupport.ResolveBounds(operation.Bounds, context, out _);
    }

    internal static void Apply(AddActiveXControlOperation operation, ApplyContext context)
    {
        Slide slide = context.ResolveReference<Slide>(operation.Parent);
        Rect2D bounds = ObjectOperationSupport.Bounds(context, operation.Bounds);
        context.ReportChanging(ElementRef.Of(slide));
        string url = operation.Properties?.GetValueOrDefault(Url) ?? string.Empty;
        ActiveXControl control = slide.Controls.AddWindowsMediaPlayer(bounds, new Uri(url, UriKind.RelativeOrAbsolute));
        foreach ((string name, string? value) in (operation.Properties ?? new Dictionary<string, string?>()).Where(static pair => pair.Key != Url).OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            control.SetProperty(name, value);
        }

        context.ReportCreated(ElementRef.Of(control));
    }
}
