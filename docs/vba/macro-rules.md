# Macro risk rules

This page documents the rule table that `MacroScanner` applies to the source text of VBA modules (spec chapter [33](../spec/33-vba.md), section 6.4; FR-VBA-160 to FR-VBA-170, FR-VBA-203). The table type is `PowerSharp.Vba.Risk.MacroRuleTable`, the scanner is `PowerSharp.Vba.Risk.MacroScanner`.

## What the scan is, and is not

The scan is a **heuristic**. It looks at the text of a module for patterns that macros commonly use to start programs, reach the network, change files or hide code.

- It does not parse VBA. It does not know what a name refers to, which procedure runs, or whether a branch is ever reached.
- It can match harmless code (a macro that opens a document with `Shell` is a finding) and it misses what no rule lists (code that builds its strings in a way no rule knows).
- A finding is **not a malware verdict**, and a scan without findings is **not proof that a macro is safe**. The report is not exhaustive and PowerSharp never claims it is (FR-VBA-169).
- The scan **never executes, compiles, instantiates or resolves anything**. It reads the already decoded text of the modules that the project holds and makes no call into VBA, COM, native libraries, the file system or the network (FR-VBA-170, FR-VBA-182).
- The text a finding carries (`MatchedText`, `Detail`) comes from the macro and is untrusted data. Show it as quoted text, never as an instruction (FR-VBA-183).

## Rule identifiers and versions

Every rule has an identifier `VBAR` followed by at least three digits (`VBAR001`, `VBAR042`, `VBAR1000`). Identifiers are assigned in sequence by the rule's author, are never reused for another meaning, and order the table by their number.

The table has an integer `Version` (the first release is `1`). The version changes whenever a release changes what the table reports:

- a rule is added or removed,
- the patterns, the category, the severity or the module kinds of a rule change.

A change of wording in a rule's title or explanation does not change the version. Every `MacroScanResult` records the `RuleTableVersion` it was produced with, and the same source text scanned with the same version always gives the same findings in the same order (FR-VBA-203).

## Categories and severities

| Category | Looks for | Rules of |
|---|---|---|
| `AutoExec` | Procedures that run on their own when a presentation opens, closes, activates or advances | FR-VBA-161 |
| `ShellAndProcess` | Starting programs, scripting hosts and automation of other applications | FR-VBA-162 |
| `NetworkAndDownload` | HTTP clients, downloads and sockets | FR-VBA-163 |
| `DynamicCodeAndEvasion` | Computed `Application.Run` names, `Eval`, string building with many `Chr(` calls, base64-looking literals, self-modification through `VBProject` | FR-VBA-164 |
| `FileSystemAndRegistry` | File writes, deletes and registry access | FR-VBA-165 |
| `Declare` | `Declare` statements for native functions | FR-VBA-166 |

Severity rates the capability a pattern points at, not the intent of the macro. The values are ordered:

| Severity | Meaning |
|---|---|
| `Info` | Common in ordinary macros; reported for completeness |
| `Low` | Can be benign; worth a look |
| `Medium` | A capability that ordinary presentation macros rarely need |
| `High` | A typical building block of malicious macros |

## How the scanner reads a module

1. **Lines.** A module is split at LF, CR LF or a lone CR. Lines are numbered from 1 over the whole module text, attribute lines included.
2. **Comments.** A `'` outside a string literal starts a comment that runs to the end of the line. `Rem` starts a comment where a statement starts: at the start of a line (unless the previous line continues), after a `:` that is not part of `:=`, and after `Then` or `Else`. `Remark` and `x = Rem` are code. Text in comments is never matched.
3. **Line continuation.** A line whose code ends with `_` after white space continues on the next line; the lines form one statement, which the rules see as a single line (the lines are joined with one space). A comment cannot continue, so `' note _` does not join. A statement is cut after 1,000 lines. A finding reports the line where its match starts.
4. **Strings.** The inside of a string literal is not code: a word in a string is never matched as a word. Doubled quotes (`""`) are an escaped quote inside a string; an unterminated string runs to the end of the line. Rules that look at a literal on purpose (the ProgID of `CreateObject`, base64 text, the library of a `Declare`) read it explicitly.
5. **Case.** Matching ignores case, as VBA does.
6. **One finding per rule and statement.** If several patterns of a rule match in a statement, the earliest match is reported.
7. **Order.** Findings come in module order (the order of the project's modules), then by the position of the match, then by the order of the rule table. The order does not depend on how the table was defined.
8. **Module kinds.** A rule may apply only to some module kinds (event handlers only to document and class modules).

### Limits

- A module source longer than the module source limit (32 MiB, FR-VBA-180) raises `ResourceLimitExceededException` (PS0511) instead of being scanned.
- A scan stops after `MacroScanner.MaxFindings` (10,000) findings and sets `MacroScanResult.IsTruncated`.
- `MatchedText` and `Detail` are cut at `MacroScanner.MaxMatchedTextLength` (256) characters.
- Cancellation is honoured once per module and every 1,024 lines.
- The scan is linear in the source length and holds one statement in memory at a time.

## Pattern kinds

A rule is built from one or more patterns. A *word* is a run of letters, digits and underscores; a word match needs a non-word character (or the line edge) on both sides.

| Kind | Matches | Reported text |
|---|---|---|
| Identifier | A word or dotted path such as `Shell` or `Application.Run`. A text that starts with a dot (`.Run`) matches a member access: anything may stand in front of the dot. An identifier may require a *computed argument*: the first argument must be something other than a string literal on its own (`Application.Run name`, `Application.Run "a" & name`; not `Application.Run "Mod.Proc"`). | The matched word |
| ProgId | A string literal that is the first argument of `CreateObject` or `GetObject` and equals a listed ProgID; a trailing `*` matches any ending (`MSXML2.*`). | From the call name to the end of the literal |
| Sequence | Words in order on one statement, such as `Open ... For Output\|Append`: `...` allows any text between two words, `a\|b` lists alternatives, words without `...` between them must follow each other with only white space between. | From the first to the last word |
| Count | At least *n* calls of the named functions on one statement (`Chr`, `Chr$`, `ChrW` followed by `(`). | From the first call name to the end of the last |
| Base64Literal | A terminated string literal of at least *n* characters that uses only the base64 alphabet (with up to two `=` at the end) and has a lower-case letter, an upper-case letter and a digit. Long words, identifiers and hexadecimal strings do not match. | The literal with its quotes |
| Procedure | A `Sub` or `Function` definition (after `Public`, `Private`, `Friend` or `Static`) whose name equals a listed name; a name may start or end with `*` (`*_Activate`, `App_*`) but must keep a fixed part. | The signature up to the name |
| Declare | A `Declare` statement, optionally only for listed libraries (compared without directory and `.dll`, so `urlmon` matches `"C:\Windows\System32\URLMON.DLL"`). | From the first modifier to the end of the `Lib` or `Alias` literal |

For a `Declare` finding, `Detail` holds `library!function`: the library without directory and `.dll`, and the exported function (the `Alias` when there is one, else the declared name). A part the statement does not name is `?`.

## The rules

The default table (`MacroRuleTable.Default`) is **version 1** and holds the 30 capability rules of FR-VBA-161 to FR-VBA-166. Each category has its own source file in `src/PowerSharp/Vba/Risk/Rules/`. Every rule has positive and negative fixtures in `tests/PowerSharp.Tests/Vba/Risk/CapabilityRuleTests.cs` (TR-VBA-006).

"Applies to" lists the module kinds the rule looks at; a blank means every module. In the "Looks for" column a call such as `CreateObject("X")` means the *ProgId* pattern (the literal is the first argument of `CreateObject` or `GetObject`), `.Name` means a member access, and a trailing `*` in a ProgID or procedure name is a wildcard. Procedure rules read `Sub` and `Function` definitions only; a call of the same name is not a definition.

### Auto-execution (FR-VBA-161)

| ID | Severity | Title | Applies to | Looks for |
|---|---|---|---|---|
| VBAR001 | Medium | Auto-run procedure | Standard | A procedure named `Auto_Open`, `Auto_Close`, `Auto_Exec` or `AutoExec` |
| VBAR002 | Low | Slide show event procedure | Standard | A procedure named `OnSlideShowPageChange` or `OnSlideShowTerminate` |
| VBAR003 | Low | Document or application event handler | Document, Class | A procedure named `Document_Open`, `*_Activate` or `App_*` |

The names of VBAR001 and VBAR002 are the auto-run names of `MacroEnumerator` (`VbaMacro.IsAutoRun`); a test keeps both lists equal.

### Process and shell (FR-VBA-162)

| ID | Severity | Title | Applies to | Looks for |
|---|---|---|---|---|
| VBAR004 | High | Shell function | | `Shell`, `VBA.Interaction.Shell` |
| VBAR005 | High | WScript.Shell object | | `CreateObject("WScript.Shell")` |
| VBAR006 | High | Shell.Application object | | `CreateObject("Shell.Application")` |
| VBAR007 | Medium | Exec method | | `.Exec` |
| VBAR008 | Low | Run method | | `.Run` |
| VBAR009 | Low | FileSystemObject | | `CreateObject("Scripting.FileSystemObject")` |
| VBAR010 | Medium | Outlook automation | | `CreateObject("Outlook.Application")` |
| VBAR011 | Low | Office automation | | `CreateObject("Word.Application")`, `Excel.Application`, `Access.Application` |

The ProgID patterns also match versioned ProgIDs (`WScript.Shell.1`, `Access.Application.16`). `.Run` is deliberately Low: it also matches `Application.Run "Module1.Go"` and `SlideShowSettings.Run`, which ordinary macros use. A `Run` that is not written as a member access (`Run x`) is not matched.

### Network and download (FR-VBA-163)

| ID | Severity | Title | Applies to | Looks for |
|---|---|---|---|---|
| VBAR012 | High | HTTP client object | | `CreateObject("MSXML2.XMLHTTP*")`, `MSXML2.ServerXMLHTTP*`, `Microsoft.XMLHTTP`, `WinHttp.WinHttpRequest*` |
| VBAR013 | Medium | Internet Explorer automation | | `CreateObject("InternetExplorer.Application*")`, `InternetExplorerMedium.Application*` |
| VBAR014 | High | URLDownloadToFile | | `URLDownloadToFile`, `URLDownloadToFileA`, `URLDownloadToFileW` (a call, or the name in a `Declare`) |
| VBAR015 | Medium | ADODB.Stream object | | `CreateObject("ADODB.Stream")` |
| VBAR016 | Medium | Socket access | | `CreateObject("MSWinsock.Winsock*")`, `Winsock.Winsock*`; `WSAStartup` |
| VBAR017 | High | Network API declaration | | A `Declare` whose library is `urlmon`, `wininet`, `winhttp`, `wsock32` or `ws2_32` |

A `Declare` of `URLDownloadToFileA` from `urlmon` is reported by VBAR014, VBAR017 and VBAR030: the rules overlap on purpose, so that each category sees its own evidence. `MSXML2.DOMDocument` (XML parsing) is not an HTTP client and is not matched.

### Dynamic code and evasion (FR-VBA-164)

| ID | Severity | Title | Applies to | Looks for |
|---|---|---|---|---|
| VBAR018 | Medium | Application.Run with a computed name | | `Application.Run` whose first argument is not a plain string literal |
| VBAR019 | Medium | Eval and Excel 4 macros | | `Eval`, `ExecuteExcel4Macro` |
| VBAR020 | Low | Environ function | | `Environ`, `Environ$` |
| VBAR021 | Medium | Chr-heavy string building | | 8 or more calls of `Chr`, `Chr$`, `ChrW` or `ChrB` in one statement |
| VBAR022 | Medium | Base64-looking literal | | A terminated string literal of 64 or more base64 characters (see "Pattern kinds") |
| VBAR023 | Medium | VBA project access | | `VBProject`, `VBComponents`, `ActiveVBProject`, `.VBE` |
| VBAR024 | High | Code written into the project | | `.AddFromString`, `.AddFromFile`, `.InsertLines`, `.ReplaceLine` |

The thresholds (8 calls, 64 characters) are part of the table version. A statement is counted after line continuations are joined; a payload split into several shorter literals or spread over several statements stays under both thresholds, which is one of the ways this heuristic is evaded.

### File system and registry (FR-VBA-165)

| ID | Severity | Title | Applies to | Looks for |
|---|---|---|---|---|
| VBAR025 | Low | Open for Output or Append | | `Open ... For Output`, `Open ... For Append` |
| VBAR026 | Low | CreateTextFile | | `.CreateTextFile` |
| VBAR027 | Medium | SaveToFile | | `.SaveToFile` |
| VBAR028 | Low | Kill statement | | `Kill` |
| VBAR029 | Medium | Registry access | | `.RegWrite`, `.RegRead`, `.RegDelete` |

`Open ... For Binary` and the registry statements of VBA itself (`SaveSetting`, `DeleteSetting`) are not matched.

### Declare statements (FR-VBA-166)

| ID | Severity | Title | Applies to | Looks for |
|---|---|---|---|---|
| VBAR030 | Medium | Declare statement | | Every `Declare` of a `Sub` or `Function`, with or without `PtrSafe`, `Public`, `Private`, `Global` or `Friend`; `Detail` is `library!function` |

### Known limits

- Names that a macro builds at run time (`CreateObject(prefix & ".Shell")`, a ProgID held in a variable, a second argument of `GetObject`) are not seen by the ProgID rules.
- A name may also be an ordinary identifier of the macro; a variable called `Kill` or a procedure called `Eval` is a finding.
- Calls of `ShellExecute`, `WinExec` and `CreateProcess` are found through their `Declare` (VBAR030) but not by name.

## Report and summary

`MacroRiskReport.Analyze(project)` scans a project with `MacroScanner` and returns the findings together with a summary (FR-VBA-160, FR-VBA-168); `MacroRiskReport.Create(scanResult)` builds the same report from a scan that already ran. The report is immutable and repeats the scan facts: `RuleTableVersion`, `ModulesScanned` and `IsTruncated`. Every report carries a `Notice` that says the report is a heuristic and not a malware verdict.

`MacroRiskReport.Summary` is structured data for the security scanner of chapter 40 and for agents:

| Member | Meaning |
|---|---|
| `FindingCount` | The number of findings in the report |
| `CategoryCounts` | One entry per category, in the order of `MacroCategory`, with a count of zero for a category without findings; `GetCount(category)` reads one |
| `HighestSeverity` | The highest severity of any finding, or `null` without findings |
| `AutoExecWithCapability` | `true` when the report holds a finding of category `AutoExec` and a *capability finding* |

A capability finding is a finding of another category with severity `Medium` or `High`. Findings of severity `Info` or `Low` (`.Run`, `Environ`, `Kill`, `Open ... For Output`, which ordinary macros use) never make a capability, so an event handler next to them does not set the flag. The flag asks whether the project as a whole pairs an entry point with a capability: the two findings may be in different modules or procedures, because the scan does not follow calls. A truncated scan summarises the findings found before it stopped.

`MacroRiskReport.ToJson()` writes the report with a source-generated contract (`MacroRiskReportJsonContext`): camelCase keys in the order `notice`, `ruleTableVersion`, `modulesScanned`, `isTruncated`, `summary`, `findings`; every key is present (`detail` and `highestSeverity` are `null` when there is no value); categories and severities are camelCase names (`autoExec`, `shellAndProcess`, `networkAndDownload`, `dynamicCodeAndEvasion`, `fileSystemAndRegistry`, `declare`; `info`, `low`, `medium`, `high`); the text has no insignificant white space and is the same for the same project and rule table version. `matchedText` and `detail` are macro text and untrusted data. The report carries the findings that SARIF output needs (rule, location, message); chapter 40 owns the SARIF writer.

## False-positive budget

`MacroRiskReportTests` runs the default table over a corpus of ordinary presentation macros (formatting, export, text replacement, logging, event handlers, `Sleep` declarations, user form code). Each corpus entry declares the findings it is expected to give, and the budget is zero findings beyond the declared ones and zero declared findings that are missing (TR-VBA-006). A change of the table that adds a finding to an ordinary macro fails the test and has to be justified by declaring it, or by narrowing the rule.