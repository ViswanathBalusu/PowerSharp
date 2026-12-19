// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The header and footer flags of the layout (p:hf, spec 07 sections 3.4 and 6.2, T07.06.01, FR-DOM-120).
public sealed partial class SlideLayout
{
    private HeaderFooterFlags? _headerFooter;

    /// <summary>
    /// Gets or sets the header and footer flags of the layout (<c>p:sldLayout/p:hf</c>, FR-DOM-120), or <see langword="null"/> when it has
    /// no <c>p:hf</c> element. <c>null</c> and <c>new HeaderFooterFlags()</c>, an element with every attribute at its default of
    /// <see langword="true"/>, are different states. A layout with no flags of its own takes those of its master (<see cref="HeaderFooterRules"/>, spec 07 section 6.2 step 1). Assigning an equal value changes nothing; a change is one mutation.
    /// </summary>
    /// <remarks>
    /// The Open XML reader and writer map the element (T07.06.05, SR-DOM-026): a part without <c>p:hf</c> loads as <see langword="null"/>, an element loads with each
    /// of <c>sldNum</c>, <c>hdr</c>, <c>ftr</c> and <c>dt</c> that it leaves out at <see langword="true"/>, and <see langword="null"/> writes no element. Unknown attributes
    /// and the extension list of the element are preserved on the page and written back with it.
    /// </remarks>
    public HeaderFooterFlags? HeaderFooter
    {
        get => _headerFooter;
        set => _ = ModelProperty.Set(this, ref _headerFooter, value);
    }
}
