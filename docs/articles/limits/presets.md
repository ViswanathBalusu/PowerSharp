# Resource limits and presets

Status: draft · Task: [T05.15.02](../../backlog/E05-diagnostics-limits-resources.md) · Spec: [05 §3.3, §4.8, §4.9, §8.1](../../spec/05-diagnostics-limits-resources.md) · Requirement: IR-DIA-002, FR-DIA-130 to FR-DIA-136

A limit caps how much work one operation may do: input bytes, slides, shapes, image pixels, time and so on. Limits protect your process from a document that is large, deeply nested or built to waste memory. This article explains the three presets, when to use each, how to change one value, and what happens when a limit is reached. The complete list of limits, with the values of each preset, is in the [generated limits reference](../../reference/limits.md).

## 1. The three presets

`ResourceLimits` has three named presets. Each one is a complete set of values.

| Preset | Use it for | Example limits |
|---|---|---|
| `ResourceLimits.Untrusted` | Documents from people you do not know: uploads, agents and MCP clients. | `MaxSlides` 2,000 · `MaxImagePixels` 64 Mi · `MaxExternalResources` 100 · `MaxDuration` 60 s |
| `ResourceLimits.Server` | Batch conversion of business documents. This is the default. | `MaxSlides` 10,000 · `MaxImagePixels` 256 Mi · `MaxExternalResources` 1,000 · no time limit |
| `ResourceLimits.TrustedDesktop` | Local files that the user owns. | `MaxSlides` 100,000 · `MaxImagePixels` 1 Gi · `MaxExternalResources` 10,000 · no time limit |

Each value of `Untrusted` is at most the value of `Server`, and each value of `Server` is at most the value of `TrustedDesktop`. The reference has the full table.

Choose the preset by the source of the document, not by its size. A file that you received from a user is `Untrusted`, even if it is small. A file that your own export job wrote last night is `Server` or `TrustedDesktop`.

```csharp
using System;
using PowerSharp.Primitives.Limits;

ResourceLimits limits = ResourceLimits.Untrusted;
Console.WriteLine($"Slides allowed: {limits.MaxSlides}");
```

The default of a new `ResourceLimits` is the `Server` preset. An options record should name the preset in its code, so that a reader can see the choice.

## 2. Change one value

`ResourceLimits` is an immutable record. Copy a preset with a `with` expression and change the members you need. Then call `Validate()`, which throws `ArgumentException` for a zero or negative value, a `MaxEntryUncompressedBytes` above `MaxTotalUncompressedBytes`, a `MaxXmlPartBytes` above `MaxEntryUncompressedBytes`, or a `MaxCompressionRatio` below 1.

```csharp
using System;
using PowerSharp.Primitives.Limits;

ResourceLimits limits = ResourceLimits.Untrusted with
{
    MaxSlides = 500,
    MaxDuration = TimeSpan.FromSeconds(30),
};
limits.Validate();

long slideLimit = limits.Get(LimitIds.MaxSlides);
Console.WriteLine(slideLimit);
```

Use `Get` with a `LimitId` when a tool needs the values by name. `LimitIds.All` lists every limit.

Raise a limit only for a source you trust. Raising `MaxSlides` on the `Untrusted` preset changes a safety setting, so keep the change near the code that receives the file, and say why in a comment.

## 3. Fail or clamp

Every limit has an action.

- `Fail` stops the operation. The library delivers `PS0511` and throws `ResourceLimitExceededException`. The exception has the limit name, the configured value and the observed value.
- `Clamp` reduces the work to the limit and goes on. The library delivers `PS0510`, a warning, and the result is smaller than the document.

Only some limits allow `Clamp`. The reference marks the default for each one. `MaxImagePixels` and `MaxImageDimension` clamp by default, so a large picture is downsampled. A limit that allows both actions and is not listed above fails by default. `MaxRasterIslandPixels` allows only `Clamp`. `ActionOverrides` switches a limit that allows both actions, and it refuses any other change.

```csharp
using System.Collections.Generic;
using PowerSharp.Primitives.Limits;

ResourceLimits limits = ResourceLimits.Server with
{
    ActionOverrides = new Dictionary<LimitId, LimitAction>
    {
        [LimitIds.MaxImagePixels] = LimitAction.Fail,
    },
};
limits.Validate();
```

## 4. Handle a limit failure

A failed limit throws `ResourceLimitExceededException`. The code is `PS0511`, or `PS0512` when the time limit ran out.

```csharp
using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

ResourceLimits limits = ResourceLimits.Untrusted with { MaxSlides = 500 };
var diagnostics = new DiagnosticsReporter(DiagnosticsSinks.Null);
using var budget = new ResourceBudget(limits, diagnostics, System.Threading.CancellationToken.None);

try
{
    budget.Check(LimitIds.MaxSlides, observed: 800);
}
catch (ResourceLimitExceededException exception)
{
    Console.WriteLine(
        $"{exception.Code.Value}: {exception.LimitId.Name} is {exception.ConfiguredValue}, found {exception.ObservedValue}.");
}
```

`ResourceBudget` is the helper that format code uses to check a limit. You rarely build one yourself. The sample shows what the check does.

Do not catch the exception and retry with a bigger limit in a loop. Ask the host to choose the preset, or reject the file.

## 5. What is enforced today

The limits and the presets are generated from one catalog, `eng/limits/limits.json`. Enforcement is still being added, chapter by chapter.

- `LoadOptions` and `SaveOptions` do not have a `Limits` property yet. A load or save does not read the limits today. The file readers are not implemented either (see [diagnostics](../diagnostics/overview.md#9-what-exists-today)).
- The raster image code in `PowerSharp.Imaging` already uses a `ResourceBudget` and the image limits.
- Planned: the options records compose `Limits` (IR-DIA-002), and each format chapter checks its own limits and the time limit.

When you read the code for a limit, check the "Enforced in" column of the reference. That column names the chapter that checks the limit.

## 6. Limits and the generated reference

The reference page [limits](../../reference/limits.md) is generated from the same catalog as `ResourceLimits`. Do not copy values from this article into your own configuration. Read the reference, or read the preset in code. Both come from the same catalog.
