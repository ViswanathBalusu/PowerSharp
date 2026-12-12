// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// The registry of the ExtGState dictionaries that set transparency parameters, as the content writer sees it (spec 27 section 4.6,
/// FR-PDF-090): an ExtGState is requested by its parameters and is the same object whenever the parameters are the same. The
/// implementation (T27.05.01) also takes the blend mode and the soft mask and never writes <c>/TR</c>, <c>/TR2</c>, <c>/HT</c> or overprint keys.
/// </summary>
internal interface IExtGStateRegistry
{
    /// <summary>
    /// Gets the object number of the ExtGState <c>&lt;&lt; /Type /ExtGState /CA … /ca … &gt;&gt;</c> that holds the constant opacities
    /// given, creating it on the first request: equal arguments give the same object number.
    /// </summary>
    /// <param name="strokingAlphaUnits">The stroking opacity <c>/CA</c> in units of 1/10,000, 0 to 10,000; <see langword="null"/> for an ExtGState without <c>/CA</c>.</param>
    /// <param name="nonStrokingAlphaUnits">The non-stroking opacity <c>/ca</c> in units of 1/10,000, 0 to 10,000; <see langword="null"/> for an ExtGState without <c>/ca</c>.</param>
    /// <returns>The object number of the ExtGState, 1 or more.</returns>
    int GetOpacityState(long? strokingAlphaUnits, long? nonStrokingAlphaUnits);
}
