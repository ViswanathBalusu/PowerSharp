// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The header and footer flags of the handout master (p:hf, spec 07 sections 3.4 and 6.2, T07.06.01, FR-DOM-120).
public sealed partial class HandoutMaster
{
    private HeaderFooterFlags? _headerFooter;

    /// <summary>
    /// Gets or sets the header and footer flags of the handout master (<c>p:handoutMaster/p:hf</c>, FR-DOM-120), or <see langword="null"/> when it has
    /// no <c>p:hf</c> element. <c>null</c> and <c>new HeaderFooterFlags()</c>, an element with every attribute at its default of
    /// <see langword="true"/>, are different states. Assigning an equal value changes nothing; a change is one mutation.
    /// </summary>
    /// <remarks>
    /// The Open XML reader and writer map the element in T07.06.05; until then a loaded <c>p:hf</c> is preserved as it was read and is not
    /// reflected here, and a value assigned here is not written.
    /// </remarks>
    public HeaderFooterFlags? HeaderFooter
    {
        get => _headerFooter;
        set => _ = ModelProperty.Set(this, ref _headerFooter, value);
    }
}
