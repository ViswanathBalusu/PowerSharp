// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace PowerSharp.Tests;

/// <summary>A change that a transaction cannot undo. Every public setter of a presentation can be undone, so the tests of irreversible changes write a field themselves.</summary>
internal static class UnjournaledChange
{
    public static void SetFirstSlideNumber(Presentation presentation, int value)
    {
        Field(presentation) = value;
        presentation.VersionStamp.Record(ChangeKind.Property, presentation, null);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_firstSlideNumber")]
    private static extern ref int Field(Presentation presentation);
}
