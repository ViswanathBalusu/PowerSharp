// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Tests of <see cref="DiagnosticsReporter.ThrowSourceModified"/> (T05.05.03, FR-DIA-293, FR-DIA-296, FR-DIA-112): PS0553 is reported
/// first and thrown as <see cref="CorruptDocumentException"/> with the same message, and the name of the source is sanitized.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-293")]
public sealed class ThrowSourceModifiedTests
{
    private static DiagnosticsReporter NewReporter(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
    }

    [TestMethod]
    public void ThrowSourceModified_ReportsPs0553ThenThrowsACorruptDocumentExceptionWithTheSameMessage()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => reporter.ThrowSourceModified("deck.pptx"));

        Assert.AreEqual("PS0553", exception.Code.Value);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0553", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(diagnostic.Message, exception.Message);
        Assert.Contains("deck.pptx", exception.Message);
        Assert.AreEqual("deck.pptx", diagnostic.Arguments.Single(static argument => argument.Key == "source").Value);
    }

    [TestMethod]
    public void ThrowSourceModified_TruncatesAndEscapesTheName()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        string name = new string('x', 200) + "\r\nsecond line";

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => reporter.ThrowSourceModified(name));

        Assert.DoesNotContain("second line", exception.Message);
        Assert.DoesNotContain("\n", exception.Message);
        Assert.AreEqual(exception.Message, sink.Diagnostics.Single().Message);
    }

    [TestMethod]
    public void ThrowSourceModified_NullName_Throws()
    {
        DiagnosticsReporter reporter = NewReporter(out _);

        Assert.Throws<ArgumentNullException>(() => reporter.ThrowSourceModified(null!));
    }
}
