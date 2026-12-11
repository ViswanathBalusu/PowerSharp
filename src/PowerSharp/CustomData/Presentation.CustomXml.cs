// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The custom XML parts of the presentation (spec 07 section 3.4, T07.05.06). A separate file keeps this block apart from the page and
// settings members of Presentation.cs; the customer data lists that refer to the parts follow with T07.05.07.
public sealed partial class Presentation
{
    // Created on first use so that a presentation that never reads its custom XML parts pays nothing. Published with a
    // compare-and-swap so that concurrent readers of an unmodified presentation (FR-ARC-070) see one collection.
    private CustomXmlPartCollection? _customXmlParts;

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
