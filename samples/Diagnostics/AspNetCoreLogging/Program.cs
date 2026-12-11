using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PowerSharp.Extensions.Logging;
using PowerSharp.Primitives.Diagnostics;

// The transcript must not depend on the machine, so the sample pins the invariant culture and writes its own log lines.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Four findings, as a reader of a deck would raise them. A real operation reports them through the reporter that its options create.
Diagnostic[] findings =
[
    new Diagnostic
    {
        Code = Code("PS0411"),
        Severity = DiagnosticSeverity.Info,
        Category = DiagnosticCategory.MinorFormattingLoss,
        Message = "The value 99999999999 of sz is outside the range of Int32 and was clamped to 2147483647.",
        Location = new DiagnosticLocation(PartName: "ppt/slides/slide3.xml", Line: 12, Column: 5, SlideIndex: 2),
    },
    new Diagnostic
    {
        Code = Code("PS0404"),
        Severity = DiagnosticSeverity.Warning,
        Category = DiagnosticCategory.MinorFormattingLoss,
        Message = "No theme color for the slot accent5 in this context; black used.",
        Location = new DiagnosticLocation(PartName: "ppt/slides/slide1.xml", XmlPath: "/p:sld/p:cSld/p:spTree/p:sp", SlideIndex: 0),
        ElementRef = "slide:256/shape:4",
    },
    new Diagnostic
    {
        Code = Code("PS0530"),
        Severity = DiagnosticSeverity.Info,
        Category = DiagnosticCategory.Security,
        Message = "The external resource https://example.com/logo.png was denied: the default resolver denies every external resource.",
    },
    new Diagnostic
    {
        Code = Code("PS0511"),
        Severity = DiagnosticSeverity.Error,
        Category = DiagnosticCategory.Limits,
        Message = "The limit MaxShapesPerSlide of 5000 was exceeded by 120.",
        Location = new DiagnosticLocation(PartName: "ppt/slides/slide7.xml"),
    },
];

Console.WriteLine("== Registered sink, nothing filtered ==");
Report(BuildHost(static _ => { }, mutedCodes: null), DiagnosticsOptions.Default);

Console.WriteLine();
Console.WriteLine("== Logging filter: category PowerSharp.Diagnostics at Warning ==");
Report(BuildHost(static logging => logging.AddFilter("PowerSharp.Diagnostics", LogLevel.Warning), mutedCodes: null), DiagnosticsOptions.Default);

Console.WriteLine();
Console.WriteLine("== Filter by code in the options: suppress PS0530, raise PS0404 to Error ==");
DiagnosticsOptions byCode = DiagnosticsOptions.Default with
{
    Suppressed = new HashSet<DiagnosticCode> { Code("PS0530") },
    SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [Code("PS0404")] = DiagnosticSeverity.Error },
};
Report(BuildHost(static _ => { }, mutedCodes: null), byCode);

Console.WriteLine();
Console.WriteLine("== Filter by code for the logging sink only: DiagnosticsSinks.Filter excludes PS0411 and PS0530 ==");
Report(
    BuildHost(static _ => { }, mutedCodes: null),
    DiagnosticsOptions.Default,
    static sink => DiagnosticsSinks.Filter(sink, DiagnosticSeverity.Info, [Code("PS0411"), Code("PS0530")]));

Console.WriteLine();
Console.WriteLine("== Filter by code in a log provider: mute PS0411 by EventId.Name ==");
Report(BuildHost(static _ => { }, mutedCodes: new HashSet<string> { "PS0411" }), DiagnosticsOptions.Default);

static DiagnosticCode Code(string value)
{
    return DiagnosticCode.Parse(value, CultureInfo.InvariantCulture);
}

// Registration: the sink is one singleton that writes to one logger. Its category is the name that logging filters and
// configuration ("Logging:LogLevel:PowerSharp.Diagnostics") use. ASP.NET Core's WebApplication.CreateBuilder has the same
// Services and Logging members, so the same lines work there.
IHost BuildHost(Action<ILoggingBuilder> filter, HashSet<string>? mutedCodes)
{
    HostApplicationBuilder builder = Host.CreateApplicationBuilder();
    builder.Logging.ClearProviders();
    builder.Logging.AddProvider(new LineLoggerProvider(Console.Out, mutedCodes));
    filter(builder.Logging);

    builder.Services.AddSingleton<IDiagnosticsSink>(static services =>
        new LoggerDiagnosticsSink(services.GetRequiredService<ILoggerFactory>().CreateLogger("PowerSharp.Diagnostics")));

    return builder.Build();
}

// What an operation does with its options: create the reporter once, ask it before building a message, report, complete.
void Report(IHost host, DiagnosticsOptions options, Func<IDiagnosticsSink, IDiagnosticsSink>? wrap = null)
{
    using (host)
    {
        IDiagnosticsSink sink = host.Services.GetRequiredService<IDiagnosticsSink>();
        DiagnosticsReporter reporter = (options with { Sink = wrap is null ? sink : wrap(sink) }).CreateReporter();
        foreach (Diagnostic finding in findings)
        {
            if (reporter.IsEnabled(finding.Code, finding.Severity))
            {
                reporter.Report(finding);
            }
            else
            {
                Console.WriteLine($"(skipped {finding.Code}: not enabled, so no message is built)");
            }
        }

        DiagnosticSummary summary = reporter.Complete();
        Console.WriteLine($"summary: {summary.Entries.Count} codes delivered, {summary.Dropped} dropped");
    }
}

/// <summary>A log provider that writes every entry as text lines, so the transcript is the same on every machine.</summary>
internal sealed class LineLoggerProvider(TextWriter output, HashSet<string>? mutedCodes) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName)
    {
        return new LineLogger(categoryName, output, mutedCodes);
    }

    public void Dispose()
    {
    }
}

internal sealed class LineLogger(string category, TextWriter output, HashSet<string>? mutedCodes) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return logLevel != LogLevel.None;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        // The code is the event name; the number part is the event id (PS0411 and PSA0411 both give 411).
        if (eventId.Name is { } code && mutedCodes is not null && mutedCodes.Contains(code))
        {
            return;
        }

        output.WriteLine($"{logLevel,-11} {eventId.Name} (id {eventId.Id}) {category}: {formatter(state, exception)}");

        // The structured state: one key per field, so a structured provider indexes them without parsing the text.
        if (state is IReadOnlyList<KeyValuePair<string, object?>> pairs)
        {
            List<string> fields = [];
            foreach (KeyValuePair<string, object?> pair in pairs)
            {
                if (pair.Key != "Message")
                {
                    fields.Add($"{pair.Key}={Convert.ToString(pair.Value, CultureInfo.InvariantCulture)}");
                }
            }

            output.WriteLine($"            {string.Join("; ", fields)}");
        }
    }
}
