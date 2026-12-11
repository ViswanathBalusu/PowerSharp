// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.Logging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Extensions.Logging.Tests;

/// <summary>Tests of the <see cref="ILogger"/>-backed diagnostics sink (T05.08.02, FR-DIA-020, IR-DIA-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LoggerSinkTests
{
    internal static Diagnostic Make(
        string code = "PS0411",
        DiagnosticSeverity severity = DiagnosticSeverity.Warning,
        string message = "A message.",
        DiagnosticLocation? location = null,
        string? elementRef = null,
        int occurrences = 1)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code, CultureInfo.InvariantCulture),
            Severity = severity,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = message,
            Location = location,
            ElementRef = elementRef,
            Occurrences = occurrences,
        };
    }

    private static object? Get(RecordingLogger.Entry entry, string key)
    {
        foreach (KeyValuePair<string, object?> pair in entry.State)
        {
            if (pair.Key == key)
            {
                return pair.Value;
            }
        }

        return null;
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_Severities_MapToInformationWarningError()
    {
        var logger = new RecordingLogger();
        var sink = new LoggerDiagnosticsSink(logger);

        sink.Report(Make(severity: DiagnosticSeverity.Info));
        sink.Report(Make(severity: DiagnosticSeverity.Warning));
        sink.Report(Make(severity: DiagnosticSeverity.Error));

        CollectionAssert.AreEqual(
            new[] { LogLevel.Information, LogLevel.Warning, LogLevel.Error },
            logger.Entries.Select(entry => entry.Level).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_EveryReturn_IsContinue()
    {
        var sink = new LoggerDiagnosticsSink(new RecordingLogger());

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make(severity: DiagnosticSeverity.Error)));
        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make(severity: DiagnosticSeverity.Info)));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    [DataRow("PS0411", 411, "PS0411")]
    [DataRow("PSA0401", 401, "PSA0401")]
    [DataRow("PSL3801", 3801, "PSL3801")]
    [DataRow("PS0101", 101, "PS0101")]
    [DataRow("PS9999", 9999, "PS9999")]
    public void Report_Code_BecomesEventIdAndName(string code, int expectedId, string expectedName)
    {
        var logger = new RecordingLogger();

        new LoggerDiagnosticsSink(logger).Report(Make(code));

        RecordingLogger.Entry entry = logger.Entries.Single();
        Assert.AreEqual(expectedId, entry.EventId.Id);
        Assert.AreEqual(expectedName, entry.EventId.Name);
        Assert.AreEqual(code, Get(entry, "Code"));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_DefaultCode_DoesNotThrowAndHasNoEventName()
    {
        var logger = new RecordingLogger();
        Diagnostic diagnostic = Make() with { Code = default };

        new LoggerDiagnosticsSink(logger).Report(diagnostic);

        RecordingLogger.Entry entry = logger.Entries.Single();
        Assert.AreEqual(0, entry.EventId.Id);
        Assert.IsNull(entry.EventId.Name);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_Location_IsLoggedAsStructuredState()
    {
        var logger = new RecordingLogger();
        var location = new DiagnosticLocation("/ppt/slides/slide1.xml", ByteOffset: 4096, Line: 12, Column: 7, XmlPath: "/p:sld/p:cSld", RecordPath: "Slide[0]/Shape[2]", SlideIndex: 0, PageIndex: 3);

        new LoggerDiagnosticsSink(logger).Report(Make(location: location, elementRef: "s1/sh2", occurrences: 5));

        RecordingLogger.Entry entry = logger.Entries.Single();
        Assert.AreEqual("/ppt/slides/slide1.xml", Get(entry, "PartName"));
        Assert.AreEqual(4096L, Get(entry, "ByteOffset"));
        Assert.AreEqual(12, Get(entry, "Line"));
        Assert.AreEqual(7, Get(entry, "Column"));
        Assert.AreEqual("/p:sld/p:cSld", Get(entry, "XmlPath"));
        Assert.AreEqual("Slide[0]/Shape[2]", Get(entry, "RecordPath"));
        Assert.AreEqual(0, Get(entry, "SlideIndex"));
        Assert.AreEqual(3, Get(entry, "PageIndex"));
        Assert.AreEqual("/ppt/slides/slide1.xml:12:7", Get(entry, "Location"));
        Assert.AreEqual("s1/sh2", Get(entry, "ElementRef"));
        Assert.AreEqual(5, Get(entry, "Occurrences"));
        Assert.AreEqual("MinorFormattingLoss", Get(entry, "Category"));
        Assert.AreEqual("A message.", Get(entry, "Message"));
        Assert.AreEqual("[/ppt/slides/slide1.xml:12:7] A message.", entry.Text);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_NoLocation_OmitsLocationKeysAndBrackets()
    {
        var logger = new RecordingLogger();

        new LoggerDiagnosticsSink(logger).Report(Make());

        RecordingLogger.Entry entry = logger.Entries.Single();
        foreach (string key in new[] { "PartName", "ByteOffset", "Line", "Column", "XmlPath", "RecordPath", "SlideIndex", "PageIndex", "Location", "ElementRef" })
        {
            Assert.IsFalse(entry.State.Any(pair => pair.Key == key), key);
        }

        Assert.AreEqual("A message.", entry.Text);
        Assert.AreEqual("{Message}", Get(entry, "{OriginalFormat}"));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_PartialLocation_LogsOnlyKnownFields()
    {
        var logger = new RecordingLogger();

        new LoggerDiagnosticsSink(logger).Report(Make(location: new DiagnosticLocation(SlideIndex: 4)));

        RecordingLogger.Entry entry = logger.Entries.Single();
        Assert.AreEqual(4, Get(entry, "SlideIndex"));
        Assert.IsFalse(entry.State.Any(pair => pair.Key is "PartName" or "Line" or "Column" or "Location"));
        Assert.AreEqual("A message.", entry.Text);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_State_IsAStableReadOnlyListEndingWithOriginalFormat()
    {
        var logger = new RecordingLogger();

        new LoggerDiagnosticsSink(logger).Report(Make(location: new DiagnosticLocation("a.pptx", Line: 1)));

        RecordingLogger.Entry entry = logger.Entries.Single();
        int enumerated = 0;
        foreach (KeyValuePair<string, object?> pair in entry.State)
        {
            Assert.AreEqual(entry.State[enumerated].Key, pair.Key);
            enumerated++;
        }

        Assert.AreEqual(entry.State.Count, enumerated);
        Assert.AreEqual("{OriginalFormat}", entry.State[entry.State.Count - 1].Key);
        Assert.AreEqual("Code", entry.State[0].Key);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void IsEnabled_FollowsTheLoggerForEachMappedLevel()
    {
        var logger = new RecordingLogger { MinimumLevel = LogLevel.Warning };
        var sink = new LoggerDiagnosticsSink(logger);

        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Warning));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Error));

        logger.MinimumLevel = LogLevel.None;
        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Error));

        logger.MinimumLevel = LogLevel.Trace;
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Info));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void IsEnabled_QueriesTheMappedLevel()
    {
        var logger = new RecordingLogger();
        var sink = new LoggerDiagnosticsSink(logger);

        _ = sink.IsEnabled(DiagnosticSeverity.Info);
        _ = sink.IsEnabled(DiagnosticSeverity.Warning);
        _ = sink.IsEnabled(DiagnosticSeverity.Error);

        CollectionAssert.AreEqual(
            new[] { LogLevel.Information, LogLevel.Warning, LogLevel.Error },
            logger.IsEnabledQueries.ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_LevelDisabled_DoesNotLogAndContinues()
    {
        var logger = new RecordingLogger { MinimumLevel = LogLevel.Error };
        var sink = new LoggerDiagnosticsSink(logger);

        DiagnosticAction info = sink.Report(Make(severity: DiagnosticSeverity.Info));
        DiagnosticAction warning = sink.Report(Make(severity: DiagnosticSeverity.Warning));
        DiagnosticAction error = sink.Report(Make(severity: DiagnosticSeverity.Error));

        Assert.AreEqual(DiagnosticAction.Continue, info);
        Assert.AreEqual(DiagnosticAction.Continue, warning);
        Assert.AreEqual(DiagnosticAction.Continue, error);
        Assert.AreEqual(1, logger.Entries.Count);
        Assert.AreEqual(LogLevel.Error, logger.Entries[0].Level);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_NoException_IsPassedToTheLogger()
    {
        var logger = new RecordingLogger();

        new LoggerDiagnosticsSink(logger).Report(Make());

        Assert.IsNull(logger.Entries.Single().Exception);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Constructor_NullLogger_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new LoggerDiagnosticsSink(null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_NullDiagnostic_Throws()
    {
        var sink = new LoggerDiagnosticsSink(new RecordingLogger());

        Assert.ThrowsExactly<ArgumentNullException>(() => sink.Report(null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Sink_ImplementsDiagnosticsSinkAndIsReachableThroughTheInterface()
    {
        var logger = new RecordingLogger { MinimumLevel = LogLevel.Warning };
        IDiagnosticsSink sink = new LoggerDiagnosticsSink(logger);

        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Error));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Report_ManyThreads_LogsEveryDiagnosticOnce()
    {
        var logger = new RecordingLogger();
        var sink = new LoggerDiagnosticsSink(logger);

        Parallel.For(0, 200, i => sink.Report(Make(message: "m" + i.ToString(CultureInfo.InvariantCulture))));

        Assert.AreEqual(200, logger.Entries.Count);
        Assert.AreEqual(200, logger.Entries.Select(entry => entry.Text).Distinct().Count());
    }

    /// <summary>A hand-written logger that records every entry and every <see cref="IsEnabled"/> query.</summary>
    internal sealed class RecordingLogger : ILogger
    {
        private readonly object _gate = new();
        private readonly List<Entry> _entries = [];
        private readonly List<LogLevel> _queries = [];

        public LogLevel MinimumLevel { get; set; } = LogLevel.Trace;

        public IReadOnlyList<Entry> Entries
        {
            get
            {
                lock (_gate)
                {
                    return [.. _entries];
                }
            }
        }

        public IReadOnlyList<LogLevel> IsEnabledQueries
        {
            get
            {
                lock (_gate)
                {
                    return [.. _queries];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            lock (_gate)
            {
                _queries.Add(logLevel);
            }

            return logLevel != LogLevel.None && logLevel >= MinimumLevel;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var pairs = state as IReadOnlyList<KeyValuePair<string, object?>>;
            Assert.IsNotNull(pairs, "The log state must be a read-only list of key/value pairs.");
            var entry = new Entry(logLevel, eventId, pairs, exception, formatter(state, exception));
            lock (_gate)
            {
                _entries.Add(entry);
            }
        }

        public sealed record Entry(LogLevel Level, EventId EventId, IReadOnlyList<KeyValuePair<string, object?>> State, Exception? Exception, string Text);
    }
}
