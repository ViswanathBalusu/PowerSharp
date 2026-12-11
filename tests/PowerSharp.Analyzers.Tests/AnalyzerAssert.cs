// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace PowerSharp.Analyzers.Tests;

/// <summary>Assertions over the diagnostics of an analyzer run.</summary>
internal static class AnalyzerAssert
{
    /// <summary>Asserts that the run produced no diagnostics at all.</summary>
    public static void NoDiagnostics(ImmutableArray<Diagnostic> diagnostics)
    {
        Assert.IsTrue(diagnostics.IsEmpty, "Expected no diagnostics but got:" + Environment.NewLine + string.Join(Environment.NewLine, diagnostics));
    }

    /// <summary>
    /// Asserts that the run produced exactly one diagnostic per entry of <paramref name="reportedTexts"/>, all with the rule
    /// <paramref name="id"/>, in source order, each pointing at the given source text (the identifier of the reported symbol).
    /// </summary>
    public static void Reports(ImmutableArray<Diagnostic> diagnostics, string id, params string[] reportedTexts)
    {
        string actual = string.Join(", ", diagnostics.Select(diagnostic => diagnostic.Id + "@" + AnalyzerHost.TextOf(diagnostic)));
        string expected = string.Join(", ", reportedTexts.Select(text => id + "@" + text));
        Assert.AreEqual(expected, actual, "Diagnostics differ. Messages:" + Environment.NewLine + string.Join(Environment.NewLine, diagnostics));
    }

    /// <summary>
    /// Asserts the properties every library-code rule (PSR006, PSR007) shares: ID, error severity, enabled by default,
    /// category, the requirement ID in the message and a help link to the library-code section of the review guide.
    /// </summary>
    public static void LibraryDescriptorIsComplete(DiagnosticDescriptor descriptor, string id, string requirementId)
    {
        Assert.AreEqual(id, descriptor.Id);
        Assert.AreEqual(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
        Assert.IsTrue(descriptor.IsEnabledByDefault);
        Assert.AreEqual("PowerSharp.Library", descriptor.Category);
        Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.Title.ToString()));
        Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.Description.ToString()));
        StringAssert.Contains(descriptor.MessageFormat.ToString(), "(" + requirementId + ")", StringComparison.Ordinal);
        StringAssert.Contains(descriptor.HelpLinkUri, "docs/api/review-guide.md#library-code-rules", StringComparison.Ordinal);
    }

    /// <summary>Asserts the properties every rule of the API analyzers shares: ID, error severity, enabled by default, category and a help link to the review guide.</summary>
    public static void DescriptorIsComplete(DiagnosticDescriptor descriptor, string id)
    {
        Assert.AreEqual(id, descriptor.Id);
        Assert.AreEqual(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
        Assert.IsTrue(descriptor.IsEnabledByDefault);
        Assert.AreEqual("PowerSharp.Api", descriptor.Category);
        Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.Title.ToString()));
        Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.Description.ToString()));
        StringAssert.Contains(descriptor.MessageFormat.ToString(), "(API", StringComparison.Ordinal);
        StringAssert.Contains(descriptor.HelpLinkUri, "docs/api/review-guide.md#", StringComparison.Ordinal);
    }
}
