// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The custom XML parts of the presentation (spec 07 section 3.4, T07.05.06) and its customer data (T07.05.07). A separate file keeps
// this block apart from the page and settings members of Presentation.cs.
public sealed partial class Presentation
{
    // Created on first use so that a presentation that never reads its custom XML parts pays nothing. Published with a
    // compare-and-swap so that concurrent readers of an unmodified presentation (FR-ARC-070) see one collection.
    private CustomXmlPartCollection? _customXmlParts;

    // The customer data of the presentation (p:custDataLst of p:presentation), created on first use like the parts.
    private CustomData? _customData;

    /// <summary>
    /// Gets the customer data of the presentation: the custom XML parts it refers to and its tags (<c>p:custDataLst</c> of
    /// <c>p:presentation</c>, FR-DOM-203). Never <see langword="null"/>; the presentation owns it for its whole life.
    /// </summary>
    public CustomData CustomData => Volatile.Read(ref _customData) ?? CreateOwned(ref _customData, new CustomData(this));

    /// <summary>Gets the customer data if they were created, without creating them: a save of an untouched presentation creates none.</summary>
    internal CustomData? ExistingCustomData => Volatile.Read(ref _customData);

    /// <summary>Gets the custom XML parts if the collection was created, without creating it.</summary>
    internal CustomXmlPartCollection? ExistingCustomXmlParts => Volatile.Read(ref _customXmlParts);

    /// <summary>
    /// Gets every custom XML part in the package, in file order (FR-DOM-204). Never <see langword="null"/>; the presentation owns the
    /// collection for its whole life. Removing a part drops every reference to it from the customer data lists.
    /// </summary>
    public CustomXmlPartCollection CustomXmlParts
    {
        get
        {
            CustomXmlPartCollection? existing = Volatile.Read(ref _customXmlParts);
            if (existing is not null)
            {
                return existing;
            }

            var created = new CustomXmlPartCollection(this);
            return Interlocked.CompareExchange(ref _customXmlParts, created, null) ?? created;
        }
    }
}
