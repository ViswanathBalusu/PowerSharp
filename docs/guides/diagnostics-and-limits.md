# Diagnostics and limits

A problem has a stable code (`PS1203`, for example). A problem that stops the work is a `PowerSharpException` with that code; the others go to a sink of your choice. Untrusted files are limited in size, time and depth.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
static string path = null!;
static Presentation loaded = null!;
-->

## Errors

```csharp
try
{
    using var presentation = Presentation.Load(path);
}
catch (PowerSharpException exception)
{
    Console.WriteLine($"{exception.Code}: {exception.Message}");
}
```

## Collect diagnostics and set limits

```csharp
var sink = new CollectingDiagnosticsSink();
var options = new LoadOptions
{
    Diagnostics = new DiagnosticsOptions { Sink = sink },
    Limits = ResourceLimits.Untrusted,
};
using var presentation = Presentation.Load(path, options);
foreach (Diagnostic diagnostic in sink.Diagnostics)
{
    Console.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
}
```

The codes are listed in [the registry](../../eng/diagnostics/registry.json). The sample [AspNetCoreLogging](../../samples/Diagnostics/AspNetCoreLogging/Program.cs) writes them into the logs of an application with `PowerSharp.Extensions.Logging`.
