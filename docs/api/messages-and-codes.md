# Messages and codes

Status: in force, API review sign-off pending · Task: [T35.14.06](../backlog/E35-nfr-performance.md) · Spec: NFR-NFR-234, [05](../spec/05-diagnostics-limits-resources.md) (FR-DIA-001, FR-DIA-006, FR-DIA-080..089) · Decision: D-022 (pending; this is its default) · Related: [code catalog](../reference/codes.md)

## 1. Policy for 1.0

1. Messages of diagnostics, exceptions, operation errors and lint findings are **English**, and do not depend on the culture of the thread or the process. PowerSharp ships no translated resources and no satellite assemblies.
2. Every diagnostic (`PS`), operation error (`PSA`) and lint finding (`PSL`) is identified by a **stable code**. A code is never removed, reused or given another meaning; a code that is no longer raised stays in the catalog as retired (FR-DIA-082).
3. **The code is the contract, the message is not.** The wording of a message may change in any release. Callers, tests of callers and agents must branch on the code and must not parse or compare message text.
4. A code is added to `eng/diagnostics/registry.json` first, with a message template that has named placeholders and with remediation text. The generated catalogs come from that file.

## 2. Localizing in a host

A host that shows messages to people in another language keys its own translations by code.

| Where the code arrives | Code | Values for the placeholders |
|---|---|---|
| `Diagnostic` (sinks, load and save results) | `Code` | `Arguments`, as name and value pairs; also `Location` and `ElementRef` |
| `PowerSharpException` and its subtypes | `Code` | none on the exception; `Location` says where. The diagnostic with the same code, when a sink receives it, has the arguments |
| `OpError` of the agent interface | `Code` | `Expected`, `Found`, `Target` and `JsonPointer`; not named placeholders |
| Lint findings | `RuleId` | none by name |

`CodeCatalog.TryGet(code, out CodeInfo info)` gives the English `MessageTemplate`, with its placeholder names, and the `Remediation` text of a code. A translation of the template uses the same names.

A host should:

1. Look up its translation by the code alone, and replace each `{name}` with the argument of that name.
2. Fall back to the English `Message` when it has no translation or when a placeholder has no argument, so that a code added by a later release still shows.
3. Keep the code visible next to the translated text, so that a report can be searched.
4. Treat argument values as text taken from the document: they are already shortened and have control characters escaped (FR-DIA-007), but they are not trusted markup.

`Name`, `Remediation` and argument names are English. Argument values are formatted culture-invariantly; a host that wants local number formats has to parse them knowing that.

## 3. Outside this policy

Text that goes into documents and output (field values, chart labels, placeholder prompts) is not a message: see NFR-NFR-235 and the chapters that define it. Messages of .NET exceptions for wrong arguments (`ArgumentException` and the like) have no PowerSharp code and are meant for developers.
