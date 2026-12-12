// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Formats;

/// <summary>
/// The format inspectors and the security half that <c>Presentation.Inspect</c> routes to (spec 07 FR-DOM-305 to FR-DOM-308): the inspection
/// counterpart of <see cref="FormatTable"/>.
/// </summary>
/// <remarks>
/// <para>
/// The built-in table, <see cref="BuiltIn"/>, names every implementation of the core assembly directly; nothing is discovered by reflection, so it
/// is NativeAOT and trimming safe. A format epic registers its inspector by replacing the pending entry of its formats in
/// <c>s_builtInInspectors</c> (E21 for the PPTX family, E22 for the binary formats, E23 for the OpenDocument formats); until then a pending
/// inspector throws <see cref="FeatureNotSupportedException"/> naming the epic. The security half, <c>s_builtInSecurity</c>, is
/// <see cref="BuiltInInspectionSecurity"/> over the <see cref="SecurityInspector"/> of task T32.03.04.
/// </para>
/// <para>
/// A format that no entry lists, such as <see cref="DocumentFormat.Ppt95"/>, is reported by its format and its container alone, without throwing
/// (spec 22 FR-PPT-381). Tests build their own table with the constructor and pass it to the internal overloads of <c>Presentation.Inspect</c>;
/// there is no mutable static state.
/// </para>
/// </remarks>
internal sealed class InspectorTable
{
    private static readonly IPresentationInspector[] s_builtInInspectors =
    [
        new PendingInspector(
            [
                DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
                DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
            ],
            "E21 (spec 21 FR-PPTX-260)"),
        new PendingInspector([DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot], "E22 (spec 22)"),
        new PendingInspector([DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp], "E23 (spec 23)"),
    ];

    private static readonly IInspectionSecurity s_builtInSecurity = BuiltInInspectionSecurity.Instance;

    private readonly IPresentationInspector[] _inspectors;

    /// <summary>Initializes a table; the first inspector that lists a format serves it.</summary>
    /// <param name="inspectors">The format inspectors, in lookup order.</param>
    /// <param name="security">The security half.</param>
    /// <exception cref="ArgumentNullException">An argument or an inspector is <see langword="null"/>.</exception>
    internal InspectorTable(IReadOnlyList<IPresentationInspector> inspectors, IInspectionSecurity security)
    {
        ArgumentNullException.ThrowIfNull(inspectors);
        ArgumentNullException.ThrowIfNull(security);
        _inspectors = [.. inspectors];
        foreach (IPresentationInspector inspector in _inspectors)
        {
            ArgumentNullException.ThrowIfNull(inspector, nameof(inspectors));
        }

        Security = security;
    }

    /// <summary>Gets the table of the inspectors built into the core assembly.</summary>
    internal static InspectorTable BuiltIn { get; } = new(s_builtInInspectors, s_builtInSecurity);

    /// <summary>Gets the format inspectors, in lookup order.</summary>
    internal IReadOnlyList<IPresentationInspector> Inspectors => _inspectors;

    /// <summary>Gets the security half.</summary>
    internal IInspectionSecurity Security { get; }

    /// <summary>Returns the inspector of <paramref name="format"/>.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The first inspector that lists the format, or <see langword="null"/> when none does.</returns>
    internal IPresentationInspector? Find(DocumentFormat format)
    {
        if (format == DocumentFormat.Unknown)
        {
            return null;
        }

        foreach (IPresentationInspector inspector in _inspectors)
        {
            IReadOnlyList<DocumentFormat> formats = inspector.Formats;
            for (int i = 0; i < formats.Count; i++)
            {
                if (formats[i] == format)
                {
                    return inspector;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The inspector of a format family whose implementation has not landed yet: both calls throw <see cref="FeatureNotSupportedException"/>
    /// naming the epic that brings it.
    /// </summary>
    private sealed class PendingInspector : IPresentationInspector
    {
        private readonly DocumentFormat[] _formats;
        private readonly string _owner;

        internal PendingInspector(DocumentFormat[] formats, string owner)
        {
            _formats = formats;
            _owner = owner;
        }

        public IReadOnlyList<DocumentFormat> Formats => _formats;

        public PresentationFacts Inspect(InspectionContext context)
        {
            throw NotYet(context, "Inspecting");
        }

        public DocumentProperties ReadProperties(InspectionContext context)
        {
            throw NotYet(context, "Reading the properties of");
        }

        private FeatureNotSupportedException NotYet(InspectionContext context, string operation)
        {
            ArgumentNullException.ThrowIfNull(context);
            string message = string.Create(
                CultureInfo.InvariantCulture,
                $"{operation} the format {context.Format} is not implemented yet; its inspector is registered by {_owner}.");
            var exception = new FeatureNotSupportedException(FormatErrorCodes.Read, message);
            context.Scope.Diagnostics.ReportAndThrow(
                new Diagnostic
                {
                    Code = FormatErrorCodes.Read,
                    Severity = DiagnosticSeverity.Error,
                    Category = DiagnosticCategory.NotImplemented,
                    Message = message,
                },
                exception);
            return exception;
        }
    }
}
