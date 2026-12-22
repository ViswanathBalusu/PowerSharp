// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// Presentation-wide header and footer settings (spec 07 sections 3.4 and 6.2, T07.06.04, FR-DOM-128).
public sealed partial class Presentation
{
    private PresentationHeaderFooter? _headerFooter;

    /// <summary>Gets the object that applies header and footer settings to the whole presentation (FR-DOM-128).</summary>
    public PresentationHeaderFooter HeaderFooter
    {
        get
        {
            PresentationHeaderFooter? existing = Volatile.Read(ref _headerFooter);
            if (existing is not null)
            {
                return existing;
            }

            var created = new PresentationHeaderFooter(this);
            return Interlocked.CompareExchange(ref _headerFooter, created, null) ?? created;
        }
    }
}
