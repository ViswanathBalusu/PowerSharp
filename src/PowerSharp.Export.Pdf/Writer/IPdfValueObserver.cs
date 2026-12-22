// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>Sees every value that is written into the objects of a file, in the order of the file (spec 27 FR-PDF-302: the check of a profile).</summary>
internal interface IPdfValueObserver
{
    /// <summary>Is called for a name: a key of a dictionary or a value.</summary>
    /// <param name="name">The bytes of the name without the solidus and without escapes.</param>
    void OnName(ReadOnlySpan<byte> name);

    /// <summary>Is called for a number or a Boolean, which is 0 or 1.</summary>
    /// <param name="value">The value.</param>
    void OnNumber(double value);

    /// <summary>Is called for a string.</summary>
    /// <param name="length">The number of bytes of the string itself, without parentheses and escapes.</param>
    void OnString(int length);

    /// <summary>Is called for a reference or null.</summary>
    void OnOther();

    /// <summary>Is called for the start of an array or a dictionary.</summary>
    /// <param name="isDictionary">Whether it is a dictionary.</param>
    void OnBegin(bool isDictionary);

    /// <summary>Is called for the end of the innermost array or dictionary.</summary>
    void OnEnd();

    /// <summary>Is called for the data of a stream, after its dictionary and before filters and encryption.</summary>
    /// <param name="data">The data as the caller of the stream writer gave it.</param>
    void OnStream(ReadOnlySpan<byte> data);
}
