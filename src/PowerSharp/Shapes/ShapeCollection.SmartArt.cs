// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

public sealed partial class ShapeCollection
{
    internal Presentation? OwningPresentation => FindPresentation();

    // A frame that the caller made gets its ID and goes on top.
    internal void AddNewFrame(Shape frame)
    {
        GiveIdentity(frame);
        Insert(Count, frame);
    }
}
