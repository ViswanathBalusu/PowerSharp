// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Content;

/// <summary>
/// Joins the ExtGState registry of the document with the resource scope of one content stream: it asks the registry for the interned
/// ExtGState of an opacity and lists it in the scope, so that the content stream can name it with <c>gs</c> (spec 27 FR-PDF-037,
/// FR-PDF-080, FR-PDF-090).
/// </summary>
internal sealed class OpacityStateBinding
{
    private readonly IExtGStateRegistry _registry;
    private readonly PdfResourceScope _resources;

    /// <summary>Creates a binding.</summary>
    /// <param name="registry">The registry that interns the ExtGState dictionaries.</param>
    /// <param name="resources">The resource scope of the content stream that names them.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OpacityStateBinding(IExtGStateRegistry registry, PdfResourceScope resources)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(resources);
        _registry = registry;
        _resources = resources;
    }

    /// <summary>Gets the resource name, such as <c>GS1</c>, of the ExtGState that sets the given opacities, listing it in the scope.</summary>
    /// <param name="strokingAlphaUnits">The <c>/CA</c> in units of 1/10,000, or <see langword="null"/> for none.</param>
    /// <param name="nonStrokingAlphaUnits">The <c>/ca</c> in units of 1/10,000, or <see langword="null"/> for none.</param>
    /// <returns>The name without the solidus.</returns>
    public string GetName(long? strokingAlphaUnits, long? nonStrokingAlphaUnits)
    {
        return _resources.Use(PdfResourceKind.ExtGState, _registry.GetOpacityState(strokingAlphaUnits, nonStrokingAlphaUnits));
    }
}
