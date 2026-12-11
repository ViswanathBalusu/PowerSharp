// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The properties of the slide sorter view (<c>p:sorterViewPr</c>, <c>CT_SorterViewProperties</c> of ECMA-376 part 1
/// section 19.2.2, spec 07 section 4.13, FR-DOM-244, SR-DOM-093): whether the thumbnails show formatting, and the scale and
/// origin of <see cref="CommonViewProperties"/>.
/// </summary>
public sealed class SorterViewProperties : CommonViewProperties
{
    private bool? _showFormatting;

    /// <summary>Initializes properties that declare nothing.</summary>
    public SorterViewProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>showFormatting</c>: whether the thumbnails show the formatting of the slides.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? ShowFormatting
    {
        get => _showFormatting;
        set => ModelProperty.Set(this, ref _showFormatting, value);
    }

    /// <summary>Gets <see cref="ShowFormatting"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowFormatting => _showFormatting ?? true;

    /// <inheritdoc/>
    internal override string DiagnosticName => "SorterViewProperties";
}
