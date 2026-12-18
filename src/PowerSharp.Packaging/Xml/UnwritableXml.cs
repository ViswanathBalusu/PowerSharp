// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The failure of a reader that copies markup it has read into an <see cref="System.Xml.XmlWriter"/> (the preserved elements of the core properties,
/// the ignored elements and the <c>mc:AlternateContent</c> blocks of markup compatibility, the content of a flat OPC part).
/// </summary>
/// <remarks>
/// The framework reader accepts names that XML reserves (an element named <c>xmlns:x</c>, a prefix that is bound against the rules of Namespaces in
/// XML) and the writer that copies the element refuses them with an <see cref="ArgumentException"/> or an <see cref="InvalidOperationException"/>.
/// Damaged input never escapes as such an exception: the copy ends in a <see cref="CorruptDocumentException"/> that names the part, the line and the
/// column. Spec 06 section 8.2 has no code of its own for the failure (spec gap), so the code is PS0610 as for the flat OPC reader.
/// </remarks>
internal static class UnwritableXml
{
    /// <summary>Tells whether an exception of an <see cref="System.Xml.XmlWriter"/> is the refusal of a name or a prefix that the reader accepted.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> for an <see cref="ArgumentException"/> or an <see cref="InvalidOperationException"/>.</returns>
    public static bool IsRefusal(Exception exception)
    {
        return exception is ArgumentException or InvalidOperationException;
    }

    /// <summary>Reports PS0610 and fails with a <see cref="CorruptDocumentException"/>.</summary>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="location">Where the copy failed: the part, the line and the column.</param>
    /// <param name="cause">The exception of the writer.</param>
    /// <param name="what">What was copied, for the message ("a preserved element", "the content of a markup compatibility block").</param>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    public static void Throw(DiagnosticsReporter diagnostics, DiagnosticLocation location, Exception cause, string what)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(cause);
        string message = "The " + what + " is not valid XML with namespaces: it uses a name or prefix that XML reserves, so the part was not read.";
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticDescriptors.CorruptZipStructure.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = message,
            Location = location,
        };
        diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(diagnostic.Code, message, location, cause));
    }
}
