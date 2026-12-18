// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The property updaters that <c>Presentation.UpdateProperties</c> routes to (spec 07 FR-DOM-307): the property-update counterpart of
/// <see cref="InspectorTable"/>.
/// </summary>
/// <remarks>
/// <para>
/// The built-in table, <see cref="BuiltIn"/>, names every implementation of the core assembly directly; nothing is discovered by reflection, so it
/// is NativeAOT and trimming safe. A format epic registers its updater by replacing the pending entry of its formats in
/// <c>s_builtInUpdaters</c> (E21 for the PPTX family, task T21.12.02); until then a pending updater throws
/// <see cref="FeatureNotSupportedException"/> naming the epic. A format that no entry lists, such as <see cref="DocumentFormat.Ppt95"/>, has no
/// updater: <c>UpdateProperties</c> throws <see cref="UnsupportedFormatException"/> for it.
/// </para>
/// <para>
/// Tests build their own table with the constructor and pass it to the internal overload of <c>Presentation.UpdateProperties</c>; there is no
/// mutable static state.
/// </para>
/// </remarks>
internal sealed class PropertyUpdaterTable
{
    private static readonly IPropertyUpdater[] s_builtInUpdaters =
    [
        new PendingUpdater(
            [
                DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
                DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
            ],
            "E21 (spec 21 FR-PPTX-261, task T21.12.02)"),
        new PendingUpdater([DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot], "E22 (spec 22; no task of its own exists yet)"),
        new PendingUpdater([DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp], "E23 (spec 23; no task of its own exists yet)"),
    ];

    private readonly IPropertyUpdater[] _updaters;

    /// <summary>Initializes a table; the first updater that lists a format serves it.</summary>
    /// <param name="updaters">The updaters, in lookup order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="updaters"/> or an updater is <see langword="null"/>.</exception>
    internal PropertyUpdaterTable(IReadOnlyList<IPropertyUpdater> updaters)
    {
        ArgumentNullException.ThrowIfNull(updaters);
        _updaters = [.. updaters];
        foreach (IPropertyUpdater updater in _updaters)
        {
            ArgumentNullException.ThrowIfNull(updater, nameof(updaters));
        }
    }

    /// <summary>Gets the table of the updaters built into the core assembly.</summary>
    internal static PropertyUpdaterTable BuiltIn { get; } = new(s_builtInUpdaters);

    /// <summary>Gets the updaters, in lookup order.</summary>
    internal IReadOnlyList<IPropertyUpdater> Updaters => _updaters;

    /// <summary>Returns the updater of <paramref name="format"/>.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The first updater that lists the format, or <see langword="null"/> when none does.</returns>
    internal IPropertyUpdater? Find(DocumentFormat format)
    {
        if (format == DocumentFormat.Unknown)
        {
            return null;
        }

        foreach (IPropertyUpdater updater in _updaters)
        {
            IReadOnlyList<DocumentFormat> formats = updater.Formats;
            for (int i = 0; i < formats.Count; i++)
            {
                if (formats[i] == format)
                {
                    return updater;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The updater of a format family whose implementation has not landed yet: it throws <see cref="FeatureNotSupportedException"/> naming the
    /// epic that brings it.
    /// </summary>
    private sealed class PendingUpdater : IPropertyUpdater
    {
        private readonly DocumentFormat[] _formats;
        private readonly string _owner;

        internal PendingUpdater(DocumentFormat[] formats, string owner)
        {
            _formats = formats;
            _owner = owner;
        }

        public IReadOnlyList<DocumentFormat> Formats => _formats;

        public void Update(InspectionContext context, DocumentProperties properties, Stream output)
        {
            ArgumentNullException.ThrowIfNull(context);
            string message = string.Create(
                CultureInfo.InvariantCulture,
                $"Updating the properties of the format {context.Format} is not implemented yet; its updater is registered by {_owner}.");
            var exception = new FeatureNotSupportedException(FormatErrorCodes.Write, message);
            context.Scope.Diagnostics.ReportAndThrow(
                new Diagnostic
                {
                    Code = FormatErrorCodes.Write,
                    Severity = DiagnosticSeverity.Error,
                    Category = DiagnosticCategory.NotImplemented,
                    Message = message,
                },
                exception);
        }
    }
}
