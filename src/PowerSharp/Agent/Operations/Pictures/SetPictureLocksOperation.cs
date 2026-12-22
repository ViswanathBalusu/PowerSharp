// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

internal static class SetPictureLocksOperations
{
    public static void Validate(SetPictureLocksOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Target, "/target", out PictureFrame? _);
    }

    public static void Apply(SetPictureLocksOperation operation, ApplyContext context)
    {
        PictureFrame frame = context.ResolveTarget<PictureFrame>(operation.Target);
        PictureLocks now = frame.Locks;
        PictureLocksJson set = operation.Locks;
        frame.Locks = new PictureLocks(
            set.NoGrouping ?? now.NoGrouping,
            set.NoSelect ?? now.NoSelect,
            set.NoRotation ?? now.NoRotation,
            set.NoChangeAspect ?? now.NoChangeAspect,
            set.NoMove ?? now.NoMove,
            set.NoResize ?? now.NoResize,
            set.NoEditPoints ?? now.NoEditPoints,
            set.NoAdjustHandles ?? now.NoAdjustHandles,
            set.NoChangeArrowheads ?? now.NoChangeArrowheads,
            set.NoChangeShapeType ?? now.NoChangeShapeType,
            set.NoCrop ?? now.NoCrop);
        context.ReportChanged(ElementRef.Of(frame));
    }
}
