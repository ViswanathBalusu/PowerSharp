// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary>Three lengths in EMU.</summary>
public sealed record Vector3Json
{
    /// <summary>Gets the x component.</summary>
    public required long X { get; init; }

    /// <summary>Gets the y component.</summary>
    public required long Y { get; init; }

    /// <summary>Gets the z component.</summary>
    public required long Z { get; init; }
}

/// <summary>Angles about the three axes in degrees.</summary>
public sealed record Rotation3Json
{
    /// <summary>Gets the angle about the x axis.</summary>
    public double X { get; init; }

    /// <summary>Gets the angle about the y axis.</summary>
    public double Y { get; init; }

    /// <summary>Gets the angle about the z axis.</summary>
    public double Z { get; init; }
}

/// <summary>Changes to the view of a 3D model; members that are absent stay.</summary>
public sealed record Model3DViewJson
{
    /// <summary>Gets the position of the camera in EMU.</summary>
    public Vector3Json? CameraPosition { get; init; }

    /// <summary>Gets the point the camera looks at, in EMU.</summary>
    public Vector3Json? LookAt { get; init; }

    /// <summary>Gets the up direction of the camera.</summary>
    public Vector3Json? Up { get; init; }

    /// <summary>Gets the field of view in degrees, above 0 and below 180.</summary>
    public double? FieldOfView { get; init; }

    /// <summary>Gets the rotation of the model.</summary>
    public Rotation3Json? Rotation { get; init; }

    /// <summary>Gets the uniform scale of the model, above zero.</summary>
    public double? Scale { get; init; }

    internal static void Validate(Model3DViewJson? view, string pointer, ValidationContext context)
    {
        if (view is null)
        {
            return;
        }

        if (view.FieldOfView is { } field && field is not (> 0 and < 180))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/fieldOfView", "The field of view is above 0 and below 180 degrees.", null, ["0 to 180"], null, "Give fieldOfView in degrees, such as 45.");
        }

        if (view.Scale is { } scale && !(scale > 0 && double.IsFinite(scale)))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/scale", "The scale is above zero.", null, ["a number above 0"], null, "Give scale as a factor, such as 1.5.");
        }

        if (view.Rotation is { } rotation && !(Math.Abs(rotation.X) <= 360 && Math.Abs(rotation.Y) <= 360 && Math.Abs(rotation.Z) <= 360))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/rotation", "An angle is from -360 to 360 degrees.", null, ["-360 to 360"], null, "Give the angles in degrees.");
        }
    }

    internal Model3DView ApplyTo(Model3DView view)
    {
        return view with
        {
            CameraPosition = CameraPosition is { } p ? new Point3D(Emu(p.X), Emu(p.Y), Emu(p.Z)) : view.CameraPosition,
            LookAt = LookAt is { } l ? new Point3D(Emu(l.X), Emu(l.Y), Emu(l.Z)) : view.LookAt,
            CameraUp = Up is { } u ? new Vector3D(Emu(u.X), Emu(u.Y), Emu(u.Z)) : view.CameraUp,
            FieldOfView = FieldOfView is { } field ? Angle.FromDegrees(field) : view.FieldOfView,
            ModelRotation = Rotation is { } r ? new Rotation3D(Angle.FromDegrees(r.X), Angle.FromDegrees(r.Y), Angle.FromDegrees(r.Z)) : view.ModelRotation,
            ModelScale = Scale is { } s ? new Scale3D(s, s, s) : view.ModelScale,
        };
    }

    private static Length Emu(long value)
    {
        return new Length(value);
    }
}

/// <summary><c>setModel3DView</c>: changes the camera and transform of a 3D model; the stored poster then shows the old view (spec 15 section 12.3).</summary>
public sealed record SetModel3DViewOperation() : DeckOperation("setModel3DView")
{
    /// <summary>Gets the model.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the changes.</summary>
    public required Model3DViewJson View { get; init; }
}

internal static class SetModel3DViewOperations
{
    internal static void Validate(SetModel3DViewOperation operation, ValidationContext context)
    {
        _ = ObjectOperationSupport.Target<Model3DFrame>(operation.Target, context, "a 3D model");
        Model3DViewJson.Validate(operation.View, "/view", context);
    }

    internal static void Apply(SetModel3DViewOperation operation, ApplyContext context)
    {
        Model3DFrame frame = context.ResolveTarget<Model3DFrame>(operation.Target);
        Model3DView view = operation.View.ApplyTo(frame.View);
        if (view != frame.View)
        {
            frame.View = view;
            context.ReportChanged(ElementRef.Of(frame));
        }
    }
}
