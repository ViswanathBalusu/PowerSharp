# Cancellation, time limits and progress

Status: draft · Task: [T05.15.04](../../backlog/E05-diagnostics-limits-resources.md) · Spec: [05 §3.4, §4.10, §4.11, §6.4 to §6.8](../../spec/05-diagnostics-limits-resources.md) · Requirement: IR-DIA-002, FR-DIA-190 to FR-DIA-217

A long operation, such as loading a large deck or exporting a long one, must be stoppable and must report how far it has got. This article covers three things: cancelling an operation with a `CancellationToken`, bounding its wall time with a time limit, and receiving progress. It also says what state you are left with after a cancelled or failed operation.

Read the status notes in section 6 first. The load and save entry points are not implemented yet, so the samples show the contract. They compile, and they fail at run time until the file readers and writers land.

## 1. Cancel with a token

Cancellation is a `CancellationToken` that you pass to the method. It is not an option. Two entry points take a token today: `Presentation.LoadAsync` and `Presentation.SaveAsync`. The synchronous `Load`, `Save` and `Inspect` methods do not take one yet. Use the asynchronous methods for any operation that can run longer than a moment.

```csharp
using System;
using System.IO;
using System.Threading;
using PowerSharp;

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
using FileStream stream = File.OpenRead("large-deck.pptx");

try
{
    await using Presentation deck = await Presentation.LoadAsync(stream, cancellationToken: cts.Token);
    Console.WriteLine("Loaded.");
}
catch (OperationCanceledException exception) when (exception.CancellationToken == cts.Token)
{
    Console.WriteLine("The load was cancelled.");
}
```

When your token is cancelled, the operation throws `OperationCanceledException`, and that exception carries your token. It is not a `ResourceLimitExceededException`, and it is not a diagnostic. A time limit behaves differently (section 3).

The stream is still yours. PowerSharp does not dispose a stream that you pass in (FR-DIA-292). With `SourceAccess.KeepOpen`, which is the default, the stream must stay open until the presentation is disposed.

## 2. Checkpoints

The library checks the token at checkpoints: per part, per slide, per rendered page, per 64 KiB of decompressed data and before each external request (FR-DIA-191). Code that you write for a format or a tool can use the same check. `CancellationCheckpoint` is a struct. `Tick` looks at the token on every `interval`-th call, so a hot loop pays almost nothing.

```csharp
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Progress;

static long Sum(IEnumerable<int> items, CancellationToken cancellationToken)
{
    var checkpoint = new CancellationCheckpoint(cancellationToken, interval: 256);
    long total = 0;
    foreach (int item in items)
    {
        checkpoint.Tick();
        total += item;
    }

    return total;
}
```

`Check()` looks at the token at once. Use it at the start of a step that is slow by itself.

## 3. Time limits

`ResourceLimits.MaxDuration` is the wall time that one operation may take. The clock is the operation's `TimeProvider`. The preset `Untrusted` allows 60 seconds. `Server` and `TrustedDesktop` allow no time.

When the time runs out, the operation delivers `PS0512` and throws `ResourceLimitExceededException`. It does not throw `OperationCanceledException`, so a caller can tell a time limit from a cancellation. Your own token still wins when both happen.

```csharp
using System;
using PowerSharp.Primitives.Limits;

ResourceLimits limits = ResourceLimits.Untrusted with { MaxDuration = TimeSpan.FromSeconds(10) };
limits.Validate();
```

A time budget is an object with a timer, and format code uses it with a checkpoint. It is public for those authors.

```csharp
using System;
using System.Threading;
using PowerSharp.Primitives.Limits;

using var budget = new TimeBudget(TimeSpan.FromSeconds(10), TimeProvider.System, CancellationToken.None);
var checkpoint = budget.CreateCheckpoint(diagnostics: null);
checkpoint.Check();
Console.WriteLine(budget.IsExpired);
```

Today no public load or save call creates a time budget. The limit is defined and tested in the library, and the entry points will apply it when the limits are wired in (see section 6).

## 4. What is left after a cancelled or failed operation

The rules below are the contract. Some of them are already true in the code, and the rest apply once the format readers and writers exist.

| Operation | State afterwards |
|---|---|
| Load, cancelled or failed | No presentation is returned. Temporary files and pooled buffers of the operation are released (FR-DIA-193). |
| Save to a path (`Save(path)`) | The target file is unchanged. The data is written to a temporary file beside it, named `<target>.~1.tmp` (or the next free number), and that file is deleted on failure. The temporary file replaces the target only when it is complete. |
| Save to a stream (`SaveAsync(stream, ...)`) | The content of the stream is undefined. PowerSharp does not dispose or truncate the stream, so you should discard it. |
| Read-only operation on a loaded presentation (render, export) | The presentation stays usable (FR-DIA-199). |

A replaced target does not keep its file attributes or permissions. This is documented behavior.

```csharp
using PowerSharp;

using Presentation deck = Presentation.Create();
deck.Save("deck.pptx");
```

`Save(path)` has no token today, so it cannot be cancelled. A failure still leaves the target as it was.

## 5. Progress

Progress comes through `IProgress<ProgressInfo>`. Each report describes one phase of the operation.

| Member | Meaning |
|---|---|
| `Phase` | `ProgressPhase`: `Opening`, `Decrypting`, `Reading`, `Resolving`, `Writing`, `Compressing`, `Rendering`, `Exporting`, `Encrypting`, `Signing`, `Applying` or `Importing`. |
| `Fraction` | From 0 to 1. It never decreases. The first report is 0. On success, the last one is 1. |
| `Completed` and `Total` | The work done in the phase, and its size when it is known. |
| `Unit` | `ProgressUnit`: `Bytes`, `Parts`, `Slides`, `Pages`, `Operations` or `Items`. |
| `CurrentItem` | A part name, a file name or a slide number. Never document text. |
| `SlideIndex` | The slide, when the phase is about one slide. |

The library throttles reports. A phase change is always reported. Other reports come only when the fraction has grown by at least 0.01 and 50 ms have passed since the last report. The last report of a successful operation is never throttled.

The handler runs on the worker thread, synchronously. If it throws, the exception goes out of the operation and the operation is cancelled through the cleanup in section 4. Keep the handler fast.

The percentage adapter suits code that expects a number from 0 to 100. It keeps the values monotonic and clamped.

```csharp
using System;
using System.Globalization;
using PowerSharp.Primitives.Progress;

IProgress<ProgressInfo> progress = ProgressAdapters.FromPercent(percent =>
    Console.WriteLine(percent.ToString("0", CultureInfo.InvariantCulture) + " %"));
```

Do not use `new Progress<ProgressInfo>(...)` to receive the reports. The class posts each callback to the captured synchronization context, or to the thread pool. The reports then arrive later, and they can arrive out of order. Use `ProgressAdapters.FromPercent`, or write a class that implements `IProgress<ProgressInfo>` and handles the call directly.

```csharp
using System;
using System.Globalization;
using PowerSharp.Primitives.Progress;

internal sealed class ConsoleProgress : IProgress<ProgressInfo>
{
    public void Report(ProgressInfo value)
    {
        Console.WriteLine($"{value.Phase} {value.Fraction.ToString("P0", CultureInfo.InvariantCulture)} {value.CurrentItem}");
    }
}
```

## 6. Status of the options

- `LoadOptions` and `SaveOptions` do not have a `Progress` or a `Limits` property yet. They are planned to compose both, with `Resources` for external content (IR-DIA-002). No sample in this article sets them.
- The `ProgressReporter` and `ProgressScope` classes exist. They are public for format authors. A load or save does not report progress yet.
- The file readers and writers are not implemented. `LoadAsync` and `Save` raise `FeatureNotSupportedException`.
- `Save(path)` and `Load` have no cancellation token. Cancellation of those calls is planned.

## 7. Practical advice

- Pass a token to every call that can take more than a moment. Cancel it from a button, a request timeout or an agent's stop command.
- Set a time limit for documents from unknown sources. `Untrusted` sets 60 seconds per operation. That limit applies once the entry points use it (section 6), so a token is the safe choice until then.
- Use a progress handler that does little. Send the work to another thread if it must wait.
- After a failed save, trust the target file. It is the old one.
