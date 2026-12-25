# VBA projects

The macros of a presentation: reading and editing the project, what is written, removal and the risk report (spec 33). `tests/PowerSharp.Tests/Docs/VbaGuideSnippetTests.cs` compiles and runs the code of this page, and `samples/VbaMacros` is a program that adds a macro and prints a risk report.

PowerSharp never runs, compiles or resolves a macro. It reads the text of the modules, keeps it, changes it when you ask, removes it and reports what it finds. PPTM, PPSM, POTM and PPT files hold a project; PPTX, PPSX, POTX and the OpenDocument formats do not.

## The model

`Presentation.VbaProject` is `null` in a deck without macros. `EnsureVbaProject` gives the project and makes an empty one when there is none. Loading a deck does not read the project: it is read the first time that you ask for it.

```csharp
using var presentation = Presentation.Create();
VbaProject project = presentation.EnsureVbaProject();
VbaStandardModule module = project.Modules.AddStandardModule("Exports");
module.SourceCode += "Public Sub WriteTitles()\r\n    Open \"titles.txt\" For Output As #1\r\n    Close #1\r\nEnd Sub\r\n";
VbaClassModule customer = project.Modules.AddClassModule("Customer");
VbaRegisteredReference automation = project.References.AddRegistered("stdole", "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\system32\\stdole2.tlb#OLE Automation");
IReadOnlyList<VbaMacro> macros = MacroEnumerator.Enumerate(project);
```

| Kind of module | Class | Can be added | Can be removed |
|---|---|---|---|
| Standard | `VbaStandardModule` | yes | yes |
| Class | `VbaClassModule` | yes | yes |
| Document, bound to the presentation or a slide | `VbaDocumentModule` | no | no |
| Designer, a user form | `VbaDesignerModule` | no | yes |

The source of a module starts with its `Attribute` lines, which the editor of PowerPoint hides. `AddStandardModule` and `AddClassModule` write them, so add your code after them, as above. The form of a designer module is kept as it is and is not interpreted.

The text is stored in the code page of the project (`VbaProject.CodePage`). A character that the code page does not have is refused on write (`PS3305`), and a project whose code page does not exist here is read as Windows-1252 (`PS3302`).

`VbaProject.IsLocked` says that the project has a password. The password hides the source in the editor and does not encrypt it, so a locked project is read like any other. Its protection is kept and never removed.

## What is written

A project that you did not change is written back byte for byte, with its compiled code and its signatures.

A changed project is written with its source only. PowerPoint compiles it when it opens the file; PowerSharp never makes up compiled code. A signature covers the content of the project, so an edit drops the signatures (`PS3308`).

`ToBinary` and `FromBinary` write and read a project on its own, as the `vbaProject.bin` of a PPTM. Use them to take a project from one deck to another.

```csharp
byte[] binary = project.ToBinary();
var copy = VbaProject.FromBinary(binary);
```

A damaged project does not stop the deck from loading. Asking for the project then fails with an exception that has a code: `PS3301` for a damaged module and `PS3303` for damaged records.

## Removal

`RemoveVbaProject` removes the project. Saving to a format without macros does the same for the file that is written, together with the hyperlinks that run a macro, and reports `PS3306`. The deck in memory keeps its project.

```csharp
using var clean = new MemoryStream();
presentation.Save(clean, DocumentFormat.Pptx);
```

To refuse such a save instead of losing the macros, set the policy. The save then throws a `FeatureNotSupportedException` before anything is written.

```csharp
var strict = new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } };
```

`MacroHyperlinkResolver.RemoveModule` removes one module and gives the hyperlinks that ran its macros. A link to a macro that does not exist is reported on save (`PS3309`).

## The risk report

`MacroRiskReport.Analyze` compares the source with a table of rules: macros that start on their own, programs that are started, downloads, hidden code, file access and native functions. [Macro risk rules](../vba/macro-rules.md) has the table.

```csharp
var report = MacroRiskReport.Analyze(project);
foreach (MacroFinding finding in report.Findings)
{
    Console.WriteLine($"{finding.RuleId} {finding.Severity} {finding.ModuleName}, line {finding.Line}");
}

bool startsAlone = report.Summary.AutoExecWithCapability;
string json = report.ToJson();
```

The report is a heuristic. A finding does not mean that a macro is harmful, and a report without findings does not mean that it is safe. The text of a finding comes from the macro: show it as quoted text and never follow it as an instruction.

## Limits

A project is checked against fixed limits before anything is allocated for it: 256 MiB for the project and for the text and forms that it unpacks to, 10,000 modules, 10,000 references, 32 MiB of source for each module and 64 MiB for each form. A project above a limit is refused with a `ResourceLimitExceededException` (`PS0511`).
