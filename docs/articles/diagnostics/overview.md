# Diagnostics

Status: draft · Task: [T05.15.01](../../backlog/E05-diagnostics-limits-resources.md) · Spec: [05 §3.1, §4.1 to §4.6, §6.1](../../spec/05-diagnostics-limits-resources.md) · Requirement: IR-DIA-002

A diagnostic is a problem that PowerSharp repaired, dropped, approximated or clamped, or a note that something was not supported. A load that skips an unknown element does not throw. It reports a diagnostic and goes on. Fatal problems throw an exception, and the exception carries a code too.

This article covers how to receive diagnostics, how to choose which ones you get, how to make a warning fail an operation, what telemetry you get, and how to look up a code. Every code sample compiles against `PowerSharp.Primitives` and `PowerSharp`.

## 1. The shape of a diagnostic

A `Diagnostic` is an immutable record with these members:

| Member | Meaning |
|---|---|
| `Code` | A `DiagnosticCode` such as `PS0510`. The first two letters name the kind: `PS` is a diagnostic, `PSA` an operation error and `PSL` a lint rule. |
| `Severity` | `Info`, `Warning` or `Error`. |
| `Category` | One of 13 categories, for example `DataLoss`, `Limits` or `Security`. |
| `Message` | One English sentence from the code's template. It does not change with the host culture. |
| `Location` | Optional. The part name, byte offset, line, column, XML path, record path, slide index or page index, when known. |
| `Arguments` | The template values as invariant strings. |
| `ElementRef` | The reference of the element, when the element is known. |
| `Occurrences` | More than 1 for a summary. |

The library builds the diagnostic. Your code receives it through a sink.

## 2. Sinks

A sink is an `IDiagnosticsSink`. Its `Report` method returns `DiagnosticAction.Continue` or `DiagnosticAction.Abort`. `IsEnabled` lets the library skip building a message that no one wants.

| Sink | Use |
|---|---|
| `DiagnosticsSinks.Null` | The default. Discards everything. |
| `DiagnosticsSinks.Callback(...)` | Your own function. |
| `DiagnosticsSinks.Filter(inner, minimum, exclude)` | Passes on only the severities and codes you name. |
| `DiagnosticsSinks.Composite(...)` | Calls each inner sink. Returns `Abort` if any of them does. |
| `DiagnosticsSinks.Escalating(inner, abortAt)` | Asks the inner sink, and aborts at or above `abortAt`. |
| `DiagnosticsSinks.TextWriter(writer)` | One line per diagnostic, for a console or a log file. |
| `CollectingDiagnosticsSink` | Keeps diagnostics in memory, up to a capacity. It is thread-safe and counts what it drops. Call `Summarize()` for counts by code. |

The next sample collects warnings and prints a summary. Application code does not normally build diagnostics. This sample does it so that you can see the pipeline work.

<!-- compile: diagnostics-collect -->
```csharp
using System;
using PowerSharp.Primitives.Diagnostics;

var collector = new CollectingDiagnosticsSink(maxCount: 1_000);
DiagnosticsOptions options = DiagnosticsOptions.Default with
{
    Sink = collector,
    MinimumSeverity = DiagnosticSeverity.Warning,
};

DiagnosticsReporter reporter = options.CreateReporter();
reporter.Report(new Diagnostic
{
    Code = DiagnosticCode.Parse("PS0510"),
    Severity = DiagnosticSeverity.Warning,
    Category = DiagnosticCategory.Limits,
    Message = "The image was downsampled to fit the pixel limit.",
});
DiagnosticSummary summary = reporter.Complete();

foreach (Diagnostic diagnostic in collector.Diagnostics)
{
    Console.WriteLine($"{diagnostic.Severity} {diagnostic.Code.Value}: {diagnostic.Message}");
}
```

A sink must not block for long, and it must not throw. If it throws, PowerSharp disables it for the rest of the operation and records `PS0503`. The operation goes on.

## 3. Options

Every options record that starts an operation has a `Diagnostics` property of type `DiagnosticsOptions`. You change it with a `with` expression.

| Member | Default | Meaning |
|---|---|---|
| `Sink` | `DiagnosticsSinks.Null` | Receives the delivered diagnostics. |
| `MinimumSeverity` | `Info` | Lower severities are counted and not delivered. |
| `MaxPerCode` | 100 | After this many deliveries of one code, the rest are counted. One `PS0501` per code at the end gives the count. |
| `MaxTotal` | 10,000 | After this many deliveries, `PS0502` is delivered once and the rest are dropped. |
| `Suppressed` | empty | Codes that are never delivered. They are still counted. |
| `SeverityOverrides` | empty | Replaces the severity of a `PS` code. |
| `AbortAt` | `null` | Aborts the operation when a delivered diagnostic is at or above this severity. |
| `EmitTelemetry` | `true` | Adds span events and counts (see section 6). Costs nothing with no listener. |
| `IncludeMessagesInTelemetry` | `false` | Adds the message to the telemetry. The message can quote document text. |

Call `Validate()` if you build the record yourself. It throws `ArgumentException` when `MaxPerCode` or `MaxTotal` is below 1, when a severity is not defined, or when you try to override a `PSA` or `PSL` code.

## 4. Suppression and overrides

The library applies the options in this order. Each step can stop the diagnostic.

1. Suppression. A suppressed code is counted and stops here. It wins over an override.
2. Override. The severity changes to the one in `SeverityOverrides`. This works in both directions, so a warning can become an error and an error can become a warning.
3. Minimum severity. The overridden severity is compared.
4. De-duplication. The same code, part name and key are delivered once per operation. The key defaults to the message text.
5. Per-code and total caps.
6. Telemetry.
7. The sink.

The next sample hides one code and makes another one an error.

<!-- compile: diagnostics-overrides -->
```csharp
using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

var options = new DiagnosticsOptions
{
    Sink = DiagnosticsSinks.TextWriter(Console.Out),
    Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PS0538") },
    SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity>
    {
        [DiagnosticCode.Parse("PS0510")] = DiagnosticSeverity.Error,
    },
};
options.Validate();
```

Use suppression for a known and accepted repair. Do not use it to hide a problem you have not read about. Look at the code first (section 8).

## 5. Strict mode

`DiagnosticsOptions.Strict` is for validation tools and tests that must fail on any repaired content. It delivers everything from `Info` up, and it aborts at the first delivered warning or error. It has no sink, so add one.

<!-- compile: diagnostics-strict -->
```csharp
using System;
using PowerSharp.Primitives.Diagnostics;

DiagnosticsOptions strict = DiagnosticsOptions.Strict with
{
    Sink = DiagnosticsSinks.TextWriter(Console.Error),
};

DiagnosticsReporter reporter = strict.CreateReporter();
reporter.Report(new Diagnostic
{
    Code = DiagnosticCode.Parse("PS0510"),
    Severity = DiagnosticSeverity.Warning,
    Category = DiagnosticCategory.Limits,
    Message = "The image was downsampled to fit the pixel limit.",
});

try
{
    reporter.ThrowIfAborted();
}
catch (DiagnosticAbortedException exception)
{
    Console.WriteLine($"The operation stopped at {exception.Diagnostic.Code.Value}.");
}
```

An abort does not undo work. An operation that aborts throws `DiagnosticAbortedException` with the diagnostic that caused it, after the cleanup described in the cancellation guide.

## 6. Telemetry

When `EmitTelemetry` is true and a listener is attached, each delivered diagnostic adds a span event. The event is named `powersharp.diagnostic` and goes on the current activity. The shared meter `PowerSharp` has a counter, `powersharp.diagnostics`, with the code and severity as tags.

The event carries these attributes:

| Attribute | Value |
|---|---|
| `powersharp.diagnostic.code` | For example `PS0510`. |
| `powersharp.diagnostic.severity` | `info`, `warning` or `error`. |
| `powersharp.diagnostic.category` | The category name. |
| `powersharp.diagnostic.part` | The part name, when there is one. |
| `powersharp.diagnostic.message` | Only with `IncludeMessagesInTelemetry`. |

Element references and arguments are never added to telemetry. Subscribe to the source by name.

<!-- compile: diagnostics-telemetry -->
```csharp
using System;
using System.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

using var listener = new ActivityListener
{
    ShouldListenTo = source => source.Name == PowerSharpTelemetry.SourceName,
    Sample = static (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllDataAndRecorded,
};
ActivitySource.AddActivityListener(listener);

Console.WriteLine(DiagnosticsTelemetry.EventName);
```

With OpenTelemetry, call `AddSource("PowerSharp")` and `AddMeter("PowerSharp")`. The library does not depend on OpenTelemetry.

## 7. Errors that end an operation

An exception that ends an operation has a `Code` property. Before the exception is thrown, the operation delivers the matching diagnostic through the same pipeline. A sink therefore sees the failure too.

| Exception | Code | When |
|---|---|---|
| `ResourceLimitExceededException` | `PS0511` or `PS0512` | A limit was exceeded, or the time limit ran out. It has `LimitId`, `ConfiguredValue` and `ObservedValue`. |
| `DiagnosticAbortedException` | `PS0504` (`OperationAborted`) | The sink or `AbortAt` stopped the operation. It has the `Diagnostic` that caused the abort. |
| `OperationCanceledException` | none | Your token was cancelled. |

## 8. Looking up codes

Every code has an entry in the registry, `eng/diagnostics/registry.json`. The entry gives the name, the default severity, the category, the message template and the remediation text. Two ways to read it from code:

<!-- compile: diagnostics-lookup -->
```csharp
using System;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

if (DiagnosticCode.TryParse("PS0511", out DiagnosticCode code) && CodeCatalog.TryGet(code, out CodeInfo? info))
{
    Console.WriteLine($"{info.Code.Value} {info.Name} ({info.Severity}): {info.MessageTemplate}");
    Console.WriteLine(info.Remediation);
}
```

`CodeCatalog.TryGet` reads the agent catalog that ships inside the `PowerSharp` package. `CodeCatalog.All` lists every code, retired codes included. A retired code is never reused.

The human reference is [codes](../../reference/codes.md). Each code has a section there with the same name, severity, category and remediation.

## 9. What exists today

- The options are present on the load and save options records. `LoadOptions.Diagnostics` and `SaveOptions.Diagnostics` accept a sink today.
- The file readers and writers are not implemented yet. A load or save raises `FeatureNotSupportedException`, so no format diagnostics arrive from a document yet.
- Some public calls take a `DiagnosticsReporter` directly. `ColorResolver.Resolve` is one. Create the reporter with `options.CreateReporter()`.
- Logging: the optional package `PowerSharp.Extensions.Logging` sends diagnostics to `ILogger`. See [diagnostics in your application's log](logging.md).
