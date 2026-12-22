// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The header and footer flags of the master (p:hf, spec 07 sections 3.4 and 6.2, T07.06.01, FR-DOM-120).
public sealed partial class SlideMaster
{
    private HeaderFooterFlags? _headerFooter;

    /// <summary>
    /// Gets or sets the header and footer flags of the master (<c>p:sldMaster/p:hf</c>, FR-DOM-120), or <see langword="null"/> when it has
    /// no <c>p:hf</c> element. <c>null</c> and <c>new HeaderFooterFlags()</c>, an element with every attribute at its default of
    /// <see langword="true"/>, are different states. Layouts that declare none of their own follow it (spec 07 section 6.2 step 1). Assigning an equal value changes nothing; a change is one mutation.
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

    /// <summary>
    /// Sets the visibility and the text of the header and footer items on the master, its layouts and the slides of those layouts (FR-DOM-127). Slides get and lose placeholders; masters and layouts keep theirs and get matching flags.
    /// It is one change of the presentation; <see cref="HeaderFooterSettings.Scope"/> is ignored.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentException">A text holds a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    /// <exception cref="System.InvalidOperationException">Header settings are given, or an item cannot be shown or written on a dependent page. Nothing has changed.</exception>
    public void ApplyHeaderFooterToDependents(HeaderFooterSettings settings)
    {
        System.ArgumentNullException.ThrowIfNull(settings);
        var plan = new HeaderFooterPlan(settings);
        plan.ThrowIfHeader();
        foreach (SlideLayout layout in Layouts)
        {
            layout.PlanHeaderFooter(plan, settings);
        }

        plan.AddTemplate(this, required: false);
        plan.AddFlags(this, HeaderFooter, header: false);
        plan.Run();
    }
}
