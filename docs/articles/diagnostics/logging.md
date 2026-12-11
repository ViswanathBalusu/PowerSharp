# Diagnostics in your application's log

Status: draft · Task: [T05.08.03](../../backlog/E05-diagnostics-limits-resources.md) · Spec: [05 §3.1, §4.2, §6.1](../../spec/05-diagnostics-limits-resources.md) · ADR: [ADR-0011](../../spec/adr/0011-logging-bridge.md) · Requirement: IR-DIA-004, FR-DIA-020

This article shows how to send PowerSharp diagnostics to `Microsoft.Extensions.Logging` in a generic-host or ASP.NET Core application, what one log entry carries, and where you can filter by code. Every code sample compiles against `PowerSharp.Primitives` and `PowerSharp.Extensions.Logging`. The runnable version of the samples is `samples/Diagnostics/AspNetCoreLogging`; section 7 shows how to run it.

## 1. The bridge

PowerSharp reports a problem that it repaired, or could not repair, as a `Diagnostic` and hands it to an `IDiagnosticsSink`. You put the sink into the `DiagnosticsOptions` of an operation (FR-DIA-020).

The core packages depend on no logging framework (IR-DIA-004). The optional package `PowerSharp.Extensions.Logging` adds `LoggerDiagnosticsSink`, a sink that writes every diagnostic to an `ILogger`. The package depends only on `PowerSharp.Primitives` and `Microsoft.Extensions.Logging.Abstractions` (ADR-0011), and `PowerSharp.All` does not include it.

```shell
dotnet add package PowerSharp.Extensions.Logging
```

## 2. Register the sink in a generic host

Register one sink for the whole application. The sink writes to one logger, so the registration chooses the logger category. Use a name of your own that you can filter on, here `PowerSharp.Diagnostics`.

<!-- compile: registration -->
```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PowerSharp.Extensions.Logging;
using PowerSharp.Primitives.Diagnostics;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<IDiagnosticsSink>(static services =>
    new LoggerDiagnosticsSink(services.GetRequiredService<ILoggerFactory>().CreateLogger("PowerSharp.Diagnostics")));

using IHost host = builder.Build();
```

ASP.NET Core needs the same two lines. `WebApplication.CreateBuilder(args)` has the same `Services` and `Logging` members.

- The sink does not own the logger and does not dispose it.
- The sink is safe to share between threads when the logger is. Create it once, not once per operation.
- `ILogger<LoggerDiagnosticsSink>` also works. Its category is then `PowerSharp.Extensions.Logging.LoggerDiagnosticsSink`, which is a long name to put into a configuration file.

## 3. Report through the sink

An operation creates its reporter from its options once, and each raise site asks the reporter before it builds a message. The sample does the same by hand.

<!-- compile: registration -->
```csharp
using System.Globalization;

IDiagnosticsSink sink = host.Services.GetRequiredService<IDiagnosticsSink>();
DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();

Diagnostic finding = new()
{
    Code = DiagnosticCode.Parse("PS0404", CultureInfo.InvariantCulture),
    Severity = DiagnosticSeverity.Warning,
    Category = DiagnosticCategory.MinorFormattingLoss,
    Message = "No theme color for the slot accent5 in this context; black used.",
    Location = new DiagnosticLocation(PartName: "ppt/slides/slide1.xml"),
};

if (reporter.IsEnabled(finding.Code, finding.Severity))
{
    reporter.Report(finding);
}

reporter.Complete();
```

The console logger that `Host.CreateApplicationBuilder` registers by default writes:

<!-- output: registration -->
```text
warn: PowerSharp.Diagnostics[404]
      [ppt/slides/slide1.xml] No theme color for the slot accent5 in this context; black used.
```

`LoggerDiagnosticsSink.IsEnabled` returns `ILogger.IsEnabled` for the level that the severity maps to. A reporter reads it once, when the operation creates it, so a logging filter also stops PowerSharp from building messages that nobody will log (FR-DIA-049). A change of the logging configuration applies to the next operation, not to one that is running.

## 4. What a log entry carries

Severities map to log levels. The sink uses no other level.

| `DiagnosticSeverity` | `LogLevel` |
|---|---|
| `Info` | `Information` |
| `Warning` | `Warning` |
| `Error` | `Error` |

The `EventId` carries the code. Its `Name` is the full code, for example `PS0411`. Its `Id` is the four digits of the code as a number, so `PS0411` and `PSA0411` both give 411. Use the name when you must tell the kinds apart.

The log state is a read-only list of key/value pairs. A structured provider indexes the keys without parsing the text. Keys that are unknown for a diagnostic are left out.

| Key | Value |
|---|---|
| `Code` | The full code, for example `PS0411`. |
| `Category` | The `DiagnosticCategory` name, for example `MinorFormattingLoss`. |
| `Message` | The message of the diagnostic. |
| `Occurrences` | How many raises the diagnostic stands for: 1, or more in a summary diagnostic. |
| `PartName`, `ByteOffset`, `Line`, `Column`, `XmlPath`, `RecordPath`, `SlideIndex`, `PageIndex` | The fields of the `DiagnosticLocation`. |
| `ElementRef` | The canonical reference of the element, for example `slide:256/shape:4`. |
| `Location` | The text `part:line:column`, only when the location has a part name or a line. |
| `{OriginalFormat}` | `[{Location}] {Message}`, or `{Message}` when there is no `Location`. |

The formatted text is the message, preceded by the location in brackets when the location has a part name or a line. The sample writes the name, the id, the category of the logger, the text, and the state. These are its first two entries (the transcript has the full list):

```text
Information PS0411 (id 411) PowerSharp.Diagnostics: [ppt/slides/slide3.xml:12:5] The value 99999999999 of sz is outside the range of Int32 and was clamped to 2147483647.
            Code=PS0411; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide3.xml; Line=12; Column=5; SlideIndex=2; Location=ppt/slides/slide3.xml:12:5; {OriginalFormat}=[{Location}] {Message}
Warning     PS0404 (id 404) PowerSharp.Diagnostics: [ppt/slides/slide1.xml] No theme color for the slot accent5 in this context; black used.
            Code=PS0404; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide1.xml; XmlPath=/p:sld/p:cSld/p:spTree/p:sp; SlideIndex=0; ElementRef=slide:256/shape:4; Location=ppt/slides/slide1.xml; {OriginalFormat}=[{Location}] {Message}
```

## 5. Filter by code

There are four places to filter. They differ in what they can see and in what they affect.

| Place | Sees | Affects | Use it to |
|---|---|---|---|
| Logging configuration | Provider, category, level | Everything logged to that category | Drop whole severities of the PowerSharp category. |
| `DiagnosticsOptions` | The code | Every sink of the operation | Drop a code, change its severity, set a floor. |
| `DiagnosticsSinks.Filter` | The code and the severity | The one sink that it wraps | Keep a code out of the log but not out of another sink. |
| Your log provider | `EventId` and the state | One provider | Route or drop by code in your own logging back end. |

The filter rules of `Microsoft.Extensions.Logging` match the provider, the category and the level. They do not see the `EventId`, so they cannot select a code.

### 5.1 By level, in the logging configuration

Set a level for the category, in code before you build the host (a filter added after `Build()` throws), or in `appsettings.json`:

<!-- compile: filter -->
```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddFilter("PowerSharp.Diagnostics", LogLevel.Warning);
using IHost host = builder.Build();

ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("PowerSharp.Diagnostics");
Console.WriteLine(logger.IsEnabled(LogLevel.Information) + " " + logger.IsEnabled(LogLevel.Warning));
```

<!-- output: filter -->
```text
False True
```

<!-- json: filter -->
```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "PowerSharp.Diagnostics": "Warning"
    }
  }
}
```

The sample reports four findings. With the filter, the two `Information` findings are not logged. The reporter answers `IsEnabled` with `false` for them, so the raise site builds no message (the sample prints a line for each skipped finding):

<!-- output: scenario 2 -->
```text
(skipped PS0411: not enabled, so no message is built)
Warning     PS0404 (id 404) PowerSharp.Diagnostics: [ppt/slides/slide1.xml] No theme color for the slot accent5 in this context; black used.
            Code=PS0404; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide1.xml; XmlPath=/p:sld/p:cSld/p:spTree/p:sp; SlideIndex=0; ElementRef=slide:256/shape:4; Location=ppt/slides/slide1.xml; {OriginalFormat}=[{Location}] {Message}
(skipped PS0530: not enabled, so no message is built)
Error       PS0511 (id 511) PowerSharp.Diagnostics: [ppt/slides/slide7.xml] The limit MaxShapesPerSlide of 5000 was exceeded by 120.
            Code=PS0511; Category=Limits; Occurrences=1; PartName=ppt/slides/slide7.xml; Location=ppt/slides/slide7.xml; {OriginalFormat}=[{Location}] {Message}
summary: 2 codes delivered, 0 dropped
```

### 5.2 By code, in the options

`DiagnosticsOptions` decides by code before any sink sees the diagnostic (spec 05 §6.1). This is the first choice when a code is not wanted at all: a suppressed diagnostic is not delivered, and `IsEnabled` is `false` for it, so the raise site builds no message (FR-DIA-049, FR-DIA-062).

<!-- compile: options -->
```csharp
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

DiagnosticsOptions options = DiagnosticsOptions.Default with
{
    Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PS0530", CultureInfo.InvariantCulture) },
    SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity>
    {
        [DiagnosticCode.Parse("PS0404", CultureInfo.InvariantCulture)] = DiagnosticSeverity.Error,
    },
    MinimumSeverity = DiagnosticSeverity.Info,
};

Console.WriteLine(options.Suppressed.Count + " suppressed, " + options.SeverityOverrides.Count + " overridden");
```

<!-- output: options -->
```text
1 suppressed, 1 overridden
```

- `Suppressed` codes are never delivered. They are only counted in the operation's summary.
- `SeverityOverrides` replace the severity in both directions, so the sink maps the new severity to a log level. Only `PS` codes can be overridden. `PSA` and `PSL` codes have a fixed severity, and `Validate` rejects an override for them.
- Suppression wins over an override for the same code. `MinimumSeverity` sees the overridden severity.

Run through the sample, with `PS0530` suppressed and `PS0404` raised to `Error`, the log shows `PS0404` at the `Error` level, and the reporter skips `PS0530`:

<!-- output: scenario 3 -->
```text
Information PS0411 (id 411) PowerSharp.Diagnostics: [ppt/slides/slide3.xml:12:5] The value 99999999999 of sz is outside the range of Int32 and was clamped to 2147483647.
            Code=PS0411; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide3.xml; Line=12; Column=5; SlideIndex=2; Location=ppt/slides/slide3.xml:12:5; {OriginalFormat}=[{Location}] {Message}
Error       PS0404 (id 404) PowerSharp.Diagnostics: [ppt/slides/slide1.xml] No theme color for the slot accent5 in this context; black used.
            Code=PS0404; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide1.xml; XmlPath=/p:sld/p:cSld/p:spTree/p:sp; SlideIndex=0; ElementRef=slide:256/shape:4; Location=ppt/slides/slide1.xml; {OriginalFormat}=[{Location}] {Message}
(skipped PS0530: not enabled, so no message is built)
Error       PS0511 (id 511) PowerSharp.Diagnostics: [ppt/slides/slide7.xml] The limit MaxShapesPerSlide of 5000 was exceeded by 120.
            Code=PS0511; Category=Limits; Occurrences=1; PartName=ppt/slides/slide7.xml; Location=ppt/slides/slide7.xml; {OriginalFormat}=[{Location}] {Message}
summary: 3 codes delivered, 0 dropped
```

### 5.3 By code, for the logging sink only

`DiagnosticsSinks.Filter` wraps a sink, passes on the diagnostics at or above a severity, and drops the codes that you exclude. Use it when the log should not get a code that another sink still gets, for example a `CollectingDiagnosticsSink` that feeds your own report.

<!-- compile: sinkfilter -->
```csharp
using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using PowerSharp.Extensions.Logging;
using PowerSharp.Primitives.Diagnostics;

IDiagnosticsSink logSink = new LoggerDiagnosticsSink(NullLogger.Instance);
IDiagnosticsSink onlyForTheLog = DiagnosticsSinks.Filter(
    logSink,
    DiagnosticSeverity.Info,
    [DiagnosticCode.Parse("PS0411", CultureInfo.InvariantCulture), DiagnosticCode.Parse("PS0530", CultureInfo.InvariantCulture)]);

CollectingDiagnosticsSink everything = new();
IDiagnosticsSink both = DiagnosticsSinks.Composite(everything, onlyForTheLog);

Console.WriteLine(both.IsEnabled(DiagnosticSeverity.Info));
```

<!-- output: sinkfilter -->
```text
True
```

The sample wraps the registered sink in `Filter` and excludes `PS0411` and `PS0530`. The log gets the other two entries:

<!-- output: scenario 4 -->
```text
Warning     PS0404 (id 404) PowerSharp.Diagnostics: [ppt/slides/slide1.xml] No theme color for the slot accent5 in this context; black used.
            Code=PS0404; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide1.xml; XmlPath=/p:sld/p:cSld/p:spTree/p:sp; SlideIndex=0; ElementRef=slide:256/shape:4; Location=ppt/slides/slide1.xml; {OriginalFormat}=[{Location}] {Message}
Error       PS0511 (id 511) PowerSharp.Diagnostics: [ppt/slides/slide7.xml] The limit MaxShapesPerSlide of 5000 was exceeded by 120.
            Code=PS0511; Category=Limits; Occurrences=1; PartName=ppt/slides/slide7.xml; Location=ppt/slides/slide7.xml; {OriginalFormat}=[{Location}] {Message}
summary: 4 codes delivered, 0 dropped
```

The reporter counts the four as delivered, because the filter sits behind the reporter. Only the options remove a diagnostic before the reporter counts it.

### 5.4 By code, in your log provider

A provider receives the `EventId`, so it can drop or route by code. This is how a back end that has its own filter language, such as a structured-log pipeline, selects codes. The sample's provider shows the check in its smallest form:

<!-- compile: provider -->
```csharp
using Microsoft.Extensions.Logging;

internal sealed class MutingLogger(ILogger inner, HashSet<string> mutedCodes) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return inner.BeginScope(state);
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return inner.IsEnabled(logLevel);
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        // The event name is the full code; the id is only its four digits.
        if (eventId.Name is { } code && mutedCodes.Contains(code))
        {
            return;
        }

        inner.Log(logLevel, eventId, state, exception, formatter);
    }
}
```

The sample's provider mutes `PS0411` this way. The other three entries are logged:

<!-- output: scenario 5 -->
```text
Warning     PS0404 (id 404) PowerSharp.Diagnostics: [ppt/slides/slide1.xml] No theme color for the slot accent5 in this context; black used.
            Code=PS0404; Category=MinorFormattingLoss; Occurrences=1; PartName=ppt/slides/slide1.xml; XmlPath=/p:sld/p:cSld/p:spTree/p:sp; SlideIndex=0; ElementRef=slide:256/shape:4; Location=ppt/slides/slide1.xml; {OriginalFormat}=[{Location}] {Message}
Information PS0530 (id 530) PowerSharp.Diagnostics: The external resource https://example.com/logo.png was denied: the default resolver denies every external resource.
            Code=PS0530; Category=Security; Occurrences=1; {OriginalFormat}={Message}
Error       PS0511 (id 511) PowerSharp.Diagnostics: [ppt/slides/slide7.xml] The limit MaxShapesPerSlide of 5000 was exceeded by 120.
            Code=PS0511; Category=Limits; Occurrences=1; PartName=ppt/slides/slide7.xml; Location=ppt/slides/slide7.xml; {OriginalFormat}=[{Location}] {Message}
summary: 4 codes delivered, 0 dropped
```

A provider-level filter does not stop PowerSharp from building the message, and the reporter counts the diagnostic as delivered. Prefer the options or `DiagnosticsSinks.Filter` when you want a code gone.

## 6. Rules to follow

1. Register one sink and one category for the application. Filter on that category.
2. Use the logging configuration for levels, `DiagnosticsOptions` for codes that nobody wants, and `DiagnosticsSinks.Filter` for codes that only the log does not want.
3. Treat the log as text that comes from documents. A message carries only truncated and escaped document text (FR-DIA-007), but it can still name a part, a font or a file, so keep the retention of these logs in line with the documents.
4. Do not expect the sink to stop an operation. It always answers `Continue`. Set `AbortAt` in the options to abort on a severity, or use `DiagnosticsOptions.Strict`.
5. Log a diagnostic once. If you also keep a `CollectingDiagnosticsSink`, combine the two sinks with `DiagnosticsSinks.Composite` and wrap only the logger sink in a filter, as in section 5.3.

## 7. Run the sample

The sample builds a generic host, registers the sink as in section 2, and reports four findings in five set-ups: no filter, a category filter, code filters in the options, a `DiagnosticsSinks.Filter` around the logging sink, and a muting provider. It writes its own log lines, so the transcript is the same on every machine. It adds no package: the `Microsoft.AspNetCore.App` shared framework supplies the host and the logging implementation, and the sample never starts a web server.

```shell
dotnet run --project samples/Diagnostics/AspNetCoreLogging -c Release
```

The expected transcript is `samples/Diagnostics/AspNetCoreLogging/AspNetCoreLogging.expected.txt`. A run must print exactly that text, apart from the line ending. The sections above quote it, and every code sample of this article was compiled and run to produce the output shown.

## References

- Spec 05 §3.1 (types), §4.2 (sinks), §6.1 (reporter pipeline).
- Requirement IDs: IR-DIA-004, FR-DIA-020, FR-DIA-049, FR-DIA-062, FR-DIA-007.
- ADR-0011, the logging bridge package.
