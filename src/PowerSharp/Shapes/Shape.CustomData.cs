// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Shapes;

// The customer data of a shape (spec 07 section 4.11, FR-DOM-203, SR-DOM-010, SR-DOM-072, T09.29.01): the p:custDataLst of p:nvPr.
public abstract partial class Shape
{
    private CustomData? _customData;

    /// <summary>
    /// Gets the customer data of the shape: the custom XML parts it refers to and its tags (<c>p:custDataLst</c> of <c>p:nvPr</c>, FR-DOM-203). Never <see langword="null"/>; the shape owns them for its
    /// whole life and creates them when they are first read. Customer data that hold nothing are not written.
    /// </summary>
    /// <remarks>
    /// A clone has the tags and the part references of its original. A shape that is removed releases its part references, and has them again when it is added back, except those to parts that the
    /// presentation no longer holds. A shape that was never in a presentation can have tags, but cannot refer to a part.
    /// </remarks>
    public CustomData CustomData => Volatile.Read(ref _customData) ?? CreateCustomData(Presentation ?? (Tree?.Parent as SlideBase)?.HomePresentation);

    /// <summary>Gets the customer data of the shape if they were created, without creating them.</summary>
    internal CustomData? ExistingCustomData => Volatile.Read(ref _customData);

    // Creating a child that the shape holds for its whole life is not a mutation, so it records nothing.
    internal CustomData CreateCustomData(Presentation? home)
    {
        CustomData created = Adopt(home is null ? new CustomData() : new CustomData(home));
        return Interlocked.CompareExchange(ref _customData, created, null) ?? created;
    }

    /// <summary>
    /// Moves the customer data of a shape that this one takes the place of during a load. The object moves and is not copied: the parts it refers to and the record of the tags part it was read from
    /// name it.
    /// </summary>
    /// <param name="staging">The shape that was read; it is not used afterwards.</param>
    internal void TakeCustomDataFrom(Shape staging)
    {
        if (staging._customData is not { } data)
        {
            return;
        }

        staging._customData = null;
        data.Detach();
        data.AttachTo(this);
        _customData = data;
    }
}
