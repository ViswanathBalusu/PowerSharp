// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// The <c>/SMask</c> entry of an ExtGState (ISO 32000-2 section 11.6.5.2, Table 58): the name <c>/None</c>, which ends the soft mask that is
/// in effect, or a reference to a soft-mask dictionary that another writer produced (<c>&lt;&lt; /Type /Mask /S /Alpha /G n 0 R &gt;&gt;</c>,
/// FR-PDF-094). An ExtGState that does not set the soft mask has no value of this type at all.
/// </summary>
/// <param name="ObjectNumber">The object number of the soft-mask dictionary, 1 or more; 0 for <c>/None</c>.</param>
internal readonly record struct ExtGStateSoftMask(int ObjectNumber)
{
    /// <summary>Gets <c>/SMask /None</c>.</summary>
    public static ExtGStateSoftMask None => default;

    /// <summary>Gets a value that tells whether this is <c>/None</c>.</summary>
    public bool IsNone => ObjectNumber == 0;

    /// <summary>Gets the soft mask that is the dictionary at an object number.</summary>
    /// <param name="objectNumber">The object number of the soft-mask dictionary, 1 or more.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is below 1.</exception>
    public static ExtGStateSoftMask Of(int objectNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(objectNumber, 1);
        return new ExtGStateSoftMask(objectNumber);
    }
}

/// <summary>
/// The parameters by which ExtGState dictionaries are interned (FR-PDF-090): the stroking and non-stroking constant opacity, the blend mode
/// and the soft mask. An entry that is <see langword="null"/> is not written, so that the graphics state keeps what it has.
/// </summary>
/// <param name="StrokingAlphaUnits">The stroking opacity <c>/CA</c> in units of 1/10,000, 0 to 10,000, or <see langword="null"/> for none.</param>
/// <param name="NonStrokingAlphaUnits">The non-stroking opacity <c>/ca</c> in units of 1/10,000, 0 to 10,000, or <see langword="null"/> for none.</param>
/// <param name="BlendMode">The blend mode <c>/BM</c>, or <see langword="null"/> for none.</param>
/// <param name="SoftMask">The soft mask <c>/SMask</c>, or <see langword="null"/> for none.</param>
internal readonly record struct ExtGStateParameters(
    long? StrokingAlphaUnits,
    long? NonStrokingAlphaUnits,
    BlendMode? BlendMode = null,
    ExtGStateSoftMask? SoftMask = null)
{
    /// <summary>Gets a value that tells whether no entry is set.</summary>
    public bool IsEmpty => StrokingAlphaUnits is null && NonStrokingAlphaUnits is null && BlendMode is null && SoftMask is null;
}

/// <summary>
/// Writes the ExtGState dictionaries of a document, one for each distinct set of parameters (spec 27 section 4.6, FR-PDF-090, FR-PDF-303): the
/// constant opacities <c>/CA</c> and <c>/ca</c>, the blend mode <c>/BM</c> and the soft mask <c>/SMask</c>. A set that is asked for again,
/// by value, gets the object of the first request, so a document that uses 50% opacity on a hundred shapes has one ExtGState for it. The
/// resource names (<c>GS1</c>, <c>GS2</c> and so on) are given by the <see cref="PdfResourceScope"/> of the content stream in the order of first
/// use, so the names and the object numbers depend on the content only (FR-PDF-007).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is written.</b> Exactly <c>&lt;&lt; /Type /ExtGState /CA … /ca … /BM … /SMask … &gt;&gt;</c>, in that order, and only the entries that are set.
/// The dictionary never has <c>/TR</c>, <c>/TR2</c>, <c>/HT</c> or an overprint key (<c>/OP</c>, <c>/op</c>, <c>/OPM</c>): there is no parameter that
/// could produce them, which is what FR-PDF-303 asks of every PDF/A part. The opacities are written as the exact decimals of the units
/// (5,000 is <c>0.5</c>).
/// </para>
/// <para>
/// <b>PDF/A-1.</b> With <c>pdfAPart</c> 1, an opacity other than 1, a blend mode other than Normal and a soft mask other than <c>/None</c> are
/// refused with an <see cref="InvalidOperationException"/> (FR-PDF-303): the layer writer flattens transparent content before it asks for such a
/// state (FR-PDF-102), so a request is a bug of the caller and is not silently changed. Every other part keeps transparency (FR-PDF-294).
/// </para>
/// <para>
/// <b>Writing.</b> The object is written at the first request, as a top-level object, so no other object may be open when
/// <see cref="GetState"/> or <see cref="GetOpacityState"/> is called, which holds while content streams are built in memory. A soft-mask
/// dictionary that the <c>/SMask</c> refers to may be written later. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class ExtGStateRegistry : IExtGStateRegistry
{
    /// <summary>The largest opacity in units of 1/10,000: fully opaque.</summary>
    public const long OpaqueAlphaUnits = 10_000;

    private const double UnitsPerOne = 10_000;

    private readonly PdfObjectWriter _objects;
    private readonly int _pdfAPart;
    private readonly Dictionary<ExtGStateParameters, int> _states = [];

    /// <summary>Creates a registry.</summary>
    /// <param name="objects">The object layer that numbers and frames the ExtGState objects.</param>
    /// <param name="pdfAPart">The part of PDF/A the document conforms to, 1 to 4, or 0 for none; 1 restricts the parameters (FR-PDF-303).</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pdfAPart"/> is not 0 to 4.</exception>
    public ExtGStateRegistry(PdfObjectWriter objects, int pdfAPart = 0)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentOutOfRangeException.ThrowIfLessThan(pdfAPart, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pdfAPart, 4);
        _objects = objects;
        _pdfAPart = pdfAPart;
    }

    /// <summary>Gets the number of ExtGState objects written so far.</summary>
    public int StateCount => _states.Count;

    /// <summary>Gets a value that tells whether the document may use transparency; <see langword="false"/> for PDF/A-1, whose transparent content is flattened first (FR-PDF-303, FR-PDF-102).</summary>
    public bool AllowsTransparency => _pdfAPart != 1;

    /// <inheritdoc/>
    public int GetOpacityState(long? strokingAlphaUnits, long? nonStrokingAlphaUnits)
    {
        return GetState(new ExtGStateParameters(strokingAlphaUnits, nonStrokingAlphaUnits));
    }

    /// <summary>Gets the object number of the ExtGState that has the given parameters, writing it on the first request.</summary>
    /// <param name="parameters">The parameters; at least one entry is set.</param>
    /// <returns>The object number, 3 or more; equal parameters give the same number.</returns>
    /// <exception cref="ArgumentException">No entry is set.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An opacity is outside 0 to 10,000, the blend mode is not a defined value, or the soft mask is a reference below 1.</exception>
    /// <exception cref="InvalidOperationException">The parameters are not allowed under PDF/A-1 (FR-PDF-303), or another object is open.</exception>
    public int GetState(ExtGStateParameters parameters)
    {
        Validate(parameters);
        if (_states.TryGetValue(parameters, out int existing))
        {
            return existing;
        }

        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException("Object " + _objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is open; ExtGState dictionaries are written between objects.");
        }

        int number = _objects.AllocateObjectNumber();
        _objects.WriteObject(number, parameters, static (values, state) => Write(values, state));
        _states.Add(parameters, number);
        return number;
    }

    // FR-PDF-303: the checks of PDF/A-1 come after those of any document, so that a bad value is reported as such.
    private void Validate(ExtGStateParameters parameters)
    {
        if (parameters.IsEmpty)
        {
            throw new ArgumentException("An ExtGState sets at least one parameter.", nameof(parameters));
        }

        CheckAlpha(parameters.StrokingAlphaUnits, "/CA");
        CheckAlpha(parameters.NonStrokingAlphaUnits, "/ca");
        if (parameters.BlendMode is { } blend && !Enum.IsDefined(blend))
        {
            throw new ArgumentOutOfRangeException(nameof(parameters), blend, "The blend mode is not a defined value.");
        }

        if (parameters.SoftMask is { ObjectNumber: < 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(parameters), parameters.SoftMask, "A soft mask is /None or a reference to an object.");
        }

        if (_pdfAPart != 1)
        {
            return;
        }

        if (parameters.StrokingAlphaUnits is { } and not OpaqueAlphaUnits || parameters.NonStrokingAlphaUnits is { } and not OpaqueAlphaUnits)
        {
            throw new InvalidOperationException("PDF/A-1 allows only an opacity of 1 in an ExtGState (FR-PDF-303); flatten the transparency first (FR-PDF-102).");
        }

        if (parameters.BlendMode is { } mode && mode != BlendMode.Normal)
        {
            throw new InvalidOperationException("PDF/A-1 allows only the Normal blend mode in an ExtGState (FR-PDF-303); flatten the transparency first (FR-PDF-102).");
        }

        if (parameters.SoftMask is { IsNone: false })
        {
            throw new InvalidOperationException("PDF/A-1 allows only /SMask /None in an ExtGState (FR-PDF-303); flatten the transparency first (FR-PDF-102).");
        }
    }

    private static void CheckAlpha(long? units, string key)
    {
        if (units is < 0 or > OpaqueAlphaUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(units), units, "The opacity " + key + " is 0 to 10,000 in units of 1/10,000.");
        }
    }

    private static void Write(PdfValueWriter values, ExtGStateParameters parameters)
    {
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("ExtGState"u8);
        if (parameters.StrokingAlphaUnits is { } stroking)
        {
            values.WriteName("CA"u8);
            values.WriteReal(stroking / UnitsPerOne);
        }

        if (parameters.NonStrokingAlphaUnits is { } nonStroking)
        {
            values.WriteName("ca"u8);
            values.WriteReal(nonStroking / UnitsPerOne);
        }

        if (parameters.BlendMode is { } blend)
        {
            values.WriteName("BM"u8);
            values.WriteName(NameOf(blend));
        }

        if (parameters.SoftMask is { } mask)
        {
            values.WriteName("SMask"u8);
            if (mask.IsNone)
            {
                values.WriteName("None"u8);
            }
            else
            {
                values.WriteReference(mask.ObjectNumber);
            }
        }

        values.EndDictionary();
    }

    // ISO 32000-2 Table 134 (FR-PDF-093): the standard names are the names of the enumeration.
    private static ReadOnlySpan<byte> NameOf(BlendMode mode)
    {
        return mode switch
        {
            BlendMode.Multiply => "Multiply"u8,
            BlendMode.Screen => "Screen"u8,
            BlendMode.Overlay => "Overlay"u8,
            BlendMode.Darken => "Darken"u8,
            BlendMode.Lighten => "Lighten"u8,
            BlendMode.ColorDodge => "ColorDodge"u8,
            BlendMode.ColorBurn => "ColorBurn"u8,
            BlendMode.HardLight => "HardLight"u8,
            BlendMode.SoftLight => "SoftLight"u8,
            BlendMode.Difference => "Difference"u8,
            BlendMode.Exclusion => "Exclusion"u8,
            BlendMode.Hue => "Hue"u8,
            BlendMode.Saturation => "Saturation"u8,
            BlendMode.Color => "Color"u8,
            BlendMode.Luminosity => "Luminosity"u8,
            _ => "Normal"u8,
        };
    }
}
