// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Errors;

/// <summary>
/// Tests of <see cref="ResourceLimitExceededException"/> (T05.06.02, FR-DIA-111, FR-DIA-112, FR-DIA-114): the identity of the limit,
/// the configured and observed values, PS0511 or PS0512, and the message that equals the message of the matching diagnostic.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-111")]
public sealed class ResourceLimitExceededExceptionTests
{
    private static readonly DiagnosticLocation s_location = new("/ppt/media/image1.png", ByteOffset: 12);

    [TestMethod]
    public void Constructor_LimitConfiguredAndObserved_AreExposed()
    {
        var inner = new OverflowException();

        var exception = new ResourceLimitExceededException(LimitIds.MaxImagePixels, 100_000_000, 250_000_000, s_location, inner);

        Assert.AreEqual(LimitIds.MaxImagePixels, exception.LimitId);
        Assert.AreEqual(100_000_000L, exception.ConfiguredValue);
        Assert.AreEqual(250_000_000L, exception.ObservedValue);
        Assert.AreSame(s_location, exception.Location);
        Assert.AreSame(inner, exception.InnerException);
    }

    [TestMethod]
    public void Constructor_NoLocationNoInner_BothAreNull()
    {
        var exception = new ResourceLimitExceededException(LimitIds.MaxSlides, 10, 11);

        Assert.IsNull(exception.Location);
        Assert.IsNull(exception.InnerException);
    }

    [TestMethod]
    public void Constructor_LimitOutsideTheCatalog_IsAcceptedByName()
    {
        var exception = new ResourceLimitExceededException(new LimitId("MaxBindingNestingDepth"), 16, 17);

        Assert.AreEqual("MaxBindingNestingDepth", exception.LimitId.Name);
        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Code_EveryLimitOfTheCatalogButMaxDuration_IsPs0511()
    {
        foreach (LimitId limit in LimitIds.All)
        {
            var exception = new ResourceLimitExceededException(limit, 1, 2);

            string expected = limit == LimitIds.MaxDuration ? "PS0512" : "PS0511";
            Assert.AreEqual(expected, exception.Code.Value, limit.Name);
        }
    }

    [TestMethod]
    public void Code_MaxDuration_IsPs0512AndTheTimeLimitDescriptor()
    {
        var exception = new ResourceLimitExceededException(LimitIds.MaxDuration, 5000, 5001);

        Assert.AreEqual(DiagnosticDescriptors.TimeLimitExceeded.Code, exception.Code);
        Assert.AreEqual(5000L, exception.ConfiguredValue);
        Assert.AreEqual(5001L, exception.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void Message_AnyLimit_IsTheMessageOfPs0511()
    {
        var exception = new ResourceLimitExceededException(LimitIds.MaxEntryUncompressedBytes, 1048576, 2097152);

        Assert.AreEqual("The limit MaxEntryUncompressedBytes of 1048576 was exceeded by 2097152.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void Message_MaxDuration_IsTheMessageOfPs0512WithTheDuration()
    {
        var exception = new ResourceLimitExceededException(LimitIds.MaxDuration, 5000, 6000);

        Assert.AreEqual("The operation exceeded its time limit of 00:00:05.", exception.Message);
    }

    [TestMethod]
    [DoNotParallelize]
    [Requirement("FR-DIA-114")]
    public void Message_CultureWithGroupingAndOtherDigits_StaysInvariant()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");

            var exception = new ResourceLimitExceededException(LimitIds.MaxTotalUncompressedBytes, 1234567, -7654321);

            Assert.AreEqual("The limit MaxTotalUncompressedBytes of 1234567 was exceeded by -7654321.", exception.Message);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void Message_LimitNameWithControlCharacter_IsEscapedOnOneLine()
    {
        var exception = new ResourceLimitExceededException(new LimitId("Max\nDepth"), 1, 2);

        Assert.DoesNotContain('\n', exception.Message);
        Assert.Contains("Max\\u000ADepth", exception.Message);
    }

    [TestMethod]
    public void Values_LargeAndNegative_KeepFullPrecision()
    {
        var large = new ResourceLimitExceededException(LimitIds.MaxInputBytes, long.MaxValue - 1, long.MaxValue);
        var negative = new ResourceLimitExceededException(LimitIds.MaxInputBytes, long.MinValue, -1);

        Assert.AreEqual(long.MaxValue - 1, large.ConfiguredValue);
        Assert.AreEqual(long.MaxValue, large.ObservedValue);
        Assert.AreEqual(long.MinValue, negative.ConfiguredValue);
        Assert.AreEqual(-1L, negative.ObservedValue);
    }

    [TestMethod]
    [DataRow(long.MaxValue)]
    [DataRow(0L)]
    [DataRow(-5L)]
    public void Message_MaxDurationOutsideTheRangeOfATimeSpan_DoesNotThrow(long milliseconds)
    {
        var exception = new ResourceLimitExceededException(LimitIds.MaxDuration, milliseconds, milliseconds);

        Assert.StartsWith("The operation exceeded its time limit of ", exception.Message);
        Assert.AreEqual(milliseconds, exception.ConfiguredValue);
    }

    [TestMethod]
    public void Constructor_DefaultLimitId_ThrowsArgumentException()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => new ResourceLimitExceededException(default, 1, 2));

        Assert.AreEqual("limitId", thrown.ParamName);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void Constructor_BlankLimitName_ThrowsArgumentException(string name)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => new ResourceLimitExceededException(new LimitId(name), 1, 2));

        Assert.AreEqual("limitId", thrown.ParamName);
    }

    // ---- ThrowLimitExceeded: report before throw (FR-DIA-112) ----

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ThrowLimitExceeded_AnyLimit_DeliversPs0511ThenThrowsTheSameFailure()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => reporter.ThrowLimitExceeded(LimitIds.MaxSlides, 10, 11, s_location));

        Diagnostic delivered = sink.Diagnostics.Single();
        Assert.AreEqual("PS0511", delivered.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, delivered.Severity);
        Assert.AreEqual(thrown.Message, delivered.Message);
        Assert.AreEqual("The limit MaxSlides of 10 was exceeded by 11.", delivered.Message);
        Assert.AreEqual(thrown.Code, delivered.Code);
        Assert.AreSame(s_location, delivered.Location);
        Assert.AreSame(s_location, thrown.Location);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("limit", "MaxSlides"), new("configured", "10"), new("observed", "11") },
            delivered.Arguments.ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ThrowLimitExceeded_MaxDuration_DeliversPs0512ThenThrows()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => reporter.ThrowLimitExceeded(LimitIds.MaxDuration, 90_000, 90_001));

        Diagnostic delivered = sink.Diagnostics.Single();
        Assert.AreEqual("PS0512", delivered.Code.Value);
        Assert.AreEqual("The operation exceeded its time limit of 00:01:30.", delivered.Message);
        Assert.AreEqual(thrown.Message, delivered.Message);
        Assert.AreEqual(90_001L, thrown.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ThrowLimitExceeded_CodeSuppressed_StillThrowsAndCountsTheDiagnostic()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, suppressed: [DiagnosticDescriptors.LimitExceeded.Code]);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => reporter.ThrowLimitExceeded(LimitIds.MaxTextLength, 1, 2));

        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(1, reporter.Complete().Entries.Single(entry => entry.Code == DiagnosticDescriptors.LimitExceeded.Code).Count);
    }

    [TestMethod]
    public void ThrowLimitExceeded_DefaultLimitId_ThrowsArgumentExceptionAndReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        Assert.Throws<ArgumentException>(() => reporter.ThrowLimitExceeded(default, 1, 2));

        Assert.IsEmpty(sink.Diagnostics);
    }
}
