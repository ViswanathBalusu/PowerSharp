// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// <c>mc:MustUnderstand</c> and content in namespaces that are neither understood nor ignorable (ECMA-376-3:2015, spec 06 section 6.7
/// steps 2 and 3, FR-PKG-234, FR-PKG-239).
/// </summary>
/// <remarks>
/// <para>
/// <b>MustUnderstand.</b> The prefixes in the <c>mc:MustUnderstand</c> of an element are resolved with the declarations in scope on that
/// element, and the attribute applies to that element only. When one of them names a namespace that the reader does not understand, the
/// load fails with <see cref="UnsupportedFormatException"/> after PS0651 was reported at error severity, naming the namespace. The MCE and
/// XML namespaces are understood whatever the set says. With <see cref="MceOptions.TreatMustUnderstandAsIgnorable"/> the reader reports
/// PS0651 as a warning instead and adds the namespace to the ignorable namespaces of the element, so that the element itself, if it is
/// in that namespace, its descendants and their attributes in it are left out as for <c>mc:Ignorable</c> (FR-PKG-232); the sink
/// receives them. The check comes before the fate of the element is decided, also for an element that <c>mc:Ignorable</c> leaves out.
/// A prefix that does not resolve is reported by PS0650 and does not count. <c>mc:MustUnderstand</c> inside content that is left out is
/// not looked at: that content is skipped as raw XML.
/// </para>
/// <para>
/// <b>Unknown, not ignorable.</b> An element or an attribute in a namespace that the reader does not understand and that no
/// <c>mc:Ignorable</c> in scope names is not content that ECMA-376-3 allows a consumer to skip. The processed view shows it as it is,
/// so that the format reader can preserve it, and the reader reports PS0653 at warning severity (<see cref="NonIgnorableUnknownPolicy.PreserveWithWarning"/>),
/// once for each namespace and kind of node in a reader: a part that is full of such elements gets one warning, with the location of the
/// first. With <see cref="NonIgnorableUnknownPolicy.Error"/> the load fails with <see cref="UnsupportedFormatException"/> after PS0653
/// was reported at error severity, at the first such element or attribute. Names in no namespace, in the XML namespace, in the namespace of
/// namespace declarations and in the MCE namespace are never unknown.
/// </para>
/// </remarks>
public sealed partial class MceXmlReader
{
    // Distinct (kind, namespace) pairs of unknown content that were reported; bounded so that a part full of distinct names costs no more.
    private const int MaxTrackedUnknown = 256;

    private const string ExtensionList = "extLst";

    private readonly MceOptions _options = new();

    // The context depth of the outermost open extension list, or 0.
    private int _extensionDepth;

    // The namespace that was last found to be understood, compared by reference.
    private string? _lastUnderstood;
    private readonly HashSet<string> _unknownElementNamespaces = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unknownAttributeNamespaces = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance that processes markup compatibility as the options say.</summary>
    /// <param name="inner">The reader of the part, positioned before its first node; this reader disposes it.</param>
    /// <param name="options">The understood namespaces and the policies for content that is not understood.</param>
    /// <param name="sink">The sink of the content that is left out, or <see langword="null"/>; see <see cref="SetPreservationSink"/>.</param>
    /// <param name="scope">The operation, which gives the limits and the diagnostics.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="MceOptions.Understood"/> is <see langword="null"/>, or <see cref="MceOptions.NonIgnorableUnknown"/> is not a defined value.</exception>
    public MceXmlReader(XmlReader inner, MceOptions options, IMcePreservationSink? sink, OperationScope scope, string? partName = null)
        : this(inner, scope, partName)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Understood is null)
        {
            throw new ArgumentException("MceOptions.Understood must not be null.", nameof(options));
        }

        if (!Enum.IsDefined(options.NonIgnorableUnknown))
        {
            throw new ArgumentException("MceOptions.NonIgnorableUnknown is not a defined value.", nameof(options));
        }

        _options = options;
        _isUnderstood = options.Understood.IsUnderstood;
        _sink = sink;
    }

    /// <summary>
    /// Gets the options the reader processes markup compatibility with: the understood namespaces, which tell a format reader what content in the
    /// processed view is neither understood nor ignorable, and the policies.
    /// </summary>
    public MceOptions Options => _options;

    /// <summary>
    /// Gets a value indicating whether the current node is an application-defined extension element or in one, where markup compatibility is suspended
    /// (<see cref="MceOptions.ExtensionListsAreApplicationDefined"/>).
    /// </summary>
    public bool IsInExtensionElement => _extensionDepth != 0 && _contexts.Depth >= _extensionDepth;

    // Tells, for the element that the wrapped reader has just read and whose context is not yet open, whether it is or is in an extension list.
    private bool EnterExtensionScope()
    {
        if (_extensionDepth != 0)
        {
            if (_contexts.Depth >= _extensionDepth)
            {
                return true;
            }

            _extensionDepth = 0;
        }

        if (!_options.ExtensionListsAreApplicationDefined
            || !string.Equals(_inner.LocalName, ExtensionList, StringComparison.Ordinal)
            || !IsUnderstoodNamespace(_inner.NamespaceURI))
        {
            return false;
        }

        _extensionDepth = _contexts.Depth + 1;
        return true;
    }

    // Tells whether the reader understands a namespace; the MCE and XML namespaces are understood whatever the set answers.
    private bool IsUnderstoodNamespace(string namespaceUri)
    {
        // Neighbouring elements are nearly always in one namespace, whose name the wrapped reader gives as one string.
        if (ReferenceEquals(namespaceUri, _lastUnderstood))
        {
            return true;
        }

        if (!MceNamespace.IsMce(namespaceUri)
            && !string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal)
            && !_isUnderstood(namespaceUri))
        {
            return false;
        }

        _lastUnderstood = namespaceUri;
        return true;
    }

    // Checks the mc:MustUnderstand of the element whose context has just been opened (spec 06 section 6.7 step 2, FR-PKG-234).
    private void CheckMustUnderstand()
    {
        ReadOnlySpan<MceName> names = _contexts.CurrentMustUnderstand;
        for (int i = 0; i < names.Length; i++)
        {
            MceName name = names[i];
            if (IsUnderstoodNamespace(name.NamespaceUri))
            {
                continue;
            }

            if (!_options.TreatMustUnderstandAsIgnorable)
            {
                FailMustUnderstand(name.NamespaceUri);
            }

            ReportMustUnderstandRecovered(name.NamespaceUri);
            _contexts.Add(MceAttributeKind.Ignorable, name);
        }
    }

    [DoesNotReturn]
    private void FailMustUnderstand(string namespaceUri)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.MustUnderstandNotUnderstood;
        DiagnosticLocation location = CurrentLocation();
        string message = MustUnderstandMessage(namespaceUri);
        _diagnostics.ReportAndThrow(
            NewDiagnostic(descriptor, DiagnosticSeverity.Error, message, location),
            new UnsupportedFormatException(descriptor.Code, message, location));
    }

    // The same code at warning severity, as the recovery option says (FR-PKG-234).
    private void ReportMustUnderstandRecovered(string namespaceUri)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.MustUnderstandNotUnderstood;
        string message = MustUnderstandMessage(namespaceUri) + " The namespace is treated as ignorable.";
        _diagnostics.Report(NewDiagnostic(descriptor, DiagnosticSeverity.Warning, message, CurrentLocation()), namespaceUri);
    }

    private static string MustUnderstandMessage(string namespaceUri)
    {
        return "mc:MustUnderstand names the namespace '" + MessageText.Sanitize(namespaceUri) + "', which is not understood.";
    }

    private static Diagnostic NewDiagnostic(DiagnosticDescriptor descriptor, DiagnosticSeverity severity, string message, DiagnosticLocation location)
    {
        return new Diagnostic
        {
            Code = descriptor.Code,
            Severity = severity,
            Category = descriptor.Category,
            Message = message,
            Location = location,
        };
    }

    // Applies NonIgnorableUnknown to the element the processed view has just shown and to its attributes (spec 06 section 6.7 step 3,
    // FR-PKG-239). The attributes that the view hides are in the MCE namespace or are ignorable and not understood, so they never qualify.
    private void CheckUnknownContent()
    {
        string namespaceUri = _inner.NamespaceURI;
        if (IsUnknownNonIgnorable(namespaceUri))
        {
            HandleUnknown(isAttribute: false, namespaceUri);
        }

        int count = HasOnlyPlainAttributes ? 0 : _inner.AttributeCount;
        if (count == 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            _inner.MoveToAttribute(i);
            string attributeNamespace = _inner.NamespaceURI;
            if (IsUnknownNonIgnorable(attributeNamespace))
            {
                _ = _inner.MoveToElement();
                HandleUnknown(isAttribute: true, attributeNamespace);
            }
        }

        _ = _inner.MoveToElement();
    }

    private bool IsUnknownNonIgnorable(string namespaceUri)
    {
        return namespaceUri.Length != 0
            && !string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal)
            && !IsUnderstoodNamespace(namespaceUri)
            && !_contexts.IsIgnorable(namespaceUri);
    }

    private void HandleUnknown(bool isAttribute, string namespaceUri)
    {
        string kind = isAttribute ? "attribute" : "element";
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.NonIgnorableUnknownNamespace;
        string text = "An " + kind + " is in the namespace '" + MessageText.Sanitize(namespaceUri) + "', which is neither understood nor declared ignorable";
        if (_options.NonIgnorableUnknown == NonIgnorableUnknownPolicy.Error)
        {
            DiagnosticLocation failLocation = CurrentLocation();
            string failMessage = text + "; the reader is set to fail.";
            _diagnostics.ReportAndThrow(
                NewDiagnostic(descriptor, DiagnosticSeverity.Error, failMessage, failLocation),
                new UnsupportedFormatException(descriptor.Code, failMessage, failLocation));
        }

        HashSet<string> reported = isAttribute ? _unknownAttributeNamespaces : _unknownElementNamespaces;
        if (reported.Contains(namespaceUri))
        {
            return;
        }

        if (reported.Count < MaxTrackedUnknown)
        {
            _ = reported.Add(namespaceUri);
        }

        _diagnostics.Report(NewDiagnostic(descriptor, DiagnosticSeverity.Warning, text + "; it was kept.", CurrentLocation()), kind + ":" + namespaceUri);
    }
}
