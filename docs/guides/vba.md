# VBA macros

PowerSharp reads and writes the VBA project of a macro-enabled deck. It never runs a macro. To remove macros from a deck that you do not trust, see [inspect and sanitize](inspect-and-sanitize.md).

<!-- snippet-context
using PowerSharp;
using PowerSharp.Vba;
static Presentation presentation = null!;
static Stream output = null!;
-->

## Add a module

```csharp
VbaProject project = presentation.EnsureVbaProject();
VbaStandardModule module = project.Modules.AddStandardModule("Module1");
module.SourceCode = "Sub Hello()\r\nEnd Sub\r\n";
presentation.Save(output, DocumentFormat.Pptm);
```

## Read and remove

```csharp
foreach (VbaModule item in presentation.VbaProject?.Modules ?? Enumerable.Empty<VbaModule>())
{
    Console.WriteLine($"{item.Name}: {item.SourceCode.Length} characters");
}

_ = presentation.RemoveVbaProject();
```

The tests are in [tests](../../tests/PowerSharp.Tests).
