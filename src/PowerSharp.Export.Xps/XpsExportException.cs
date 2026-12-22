// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Xps;

/// <summary>An XPS export that failed with a diagnostic of spec 28 section 8.</summary>
public sealed class XpsExportException : PowerSharpException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The diagnostic code.</param>
    /// <param name="message">The message.</param>
    /// <param name="location">Where it happened.</param>
    /// <param name="innerException">The cause.</param>
    public XpsExportException(DiagnosticCode code, string message, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, message, location, innerException)
    {
    }
}
