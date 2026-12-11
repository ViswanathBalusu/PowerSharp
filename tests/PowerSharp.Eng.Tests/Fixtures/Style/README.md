# Style fixture

`Violations.cs` contains exactly one violation per rule configured in the root `.editorconfig`
(FR-PLT-023, T02.01.04). `EditorConfigTests.cs` (T02.01.06) runs `dotnet format --verify-no-changes`
on it and asserts the diagnostics below. The comment on each violating line starts with `VIOLATION`
and names the expected ID.

## Never compile this file

The file breaks the style rules on purpose. `PowerSharp.Eng.Tests.csproj` must contain
`<Compile Remove="Fixtures/**" />` so the SDK glob does not pick it up, and the solution-wide
`dotnet format --verify-no-changes` therefore never sees it. The test copies the fixture (and the
repository `.editorconfig` files) into a temporary directory with a throwaway console project
(`net10.0`, nullable disabled, implicit usings disabled) and formats that project:

```bash
dotnet format Fx.csproj --verify-no-changes --report <dir> --include Fixtures/Style/Violations.cs
```

The exit code is 2 and `<dir>/format-report.json` lists the findings as `FileChanges[]` with
`LineNumber`, `CharNumber`, `DiagnosticId` and `FormatDescription`. Do not edit the file in an editor
that fixes BOM, tabs, trailing whitespace or the final newline; keep it byte-exact. The expected
results are the same under the root config alone and with `src/.editorconfig` or
`tests/.editorconfig` layered on top (verified for all three).

## Expected diagnostics

Analyzer IDs (`IDExxxx`) must match as exact (ID, line) pairs. Formatter IDs (`CHARSET`, `IMPORTS`,
`WHITESPACE`, `FINALNEWLINE`) are asserted by presence and, for `WHITESPACE`, by the lines listed.

| Line | ID | Rule (`.editorconfig` key) | Violation |
|---:|---|---|---|
| 1 | CHARSET | `charset = utf-8` | File starts with a UTF-8 BOM |
| 1 | IMPORTS | `dotnet_sort_system_directives_first = true` | `using Microsoft...` before `using System;` (line 4) |
| 7 | IDE0161 | `csharp_style_namespace_declarations = file_scoped` | Block-scoped namespace |
| 9 | IDE0065 | `csharp_using_directive_placement = outside_namespace` | `using System.Text;` inside the namespace |
| 11 | IDE1006 | naming: interface `I` prefix | `Walker` |
| 16 | IDE1006 | naming: types PascalCase | `badType` |
| 20 | IDE1006 | naming: type parameter `T` prefix | `Box<Item>` |
| 26 | IDE1006 | naming: constants PascalCase | `maxItems` |
| 27 | IDE1006 | naming: private static field `s_camelCase` | `_sharedCount` |
| 28 | IDE1006 | naming: private field `_camelCase` | `count` |
| 29 | IDE1006 | naming: non-private field PascalCase | `total` |
| 32 | IDE0021 | `csharp_style_expression_bodied_constructors = false` | Expression-bodied constructor |
| 34 | IDE1006 | naming: members PascalCase | property `badProperty` |
| 36 | IDE1006 | naming: members PascalCase | event `badEvent` |
| 38 | IDE0025 | `csharp_style_expression_bodied_properties = when_on_single_line` | Single-line property with block body |
| 40 | IDE0027 | `csharp_style_expression_bodied_accessors = when_on_single_line` | Single-line accessor with block body |
| 42 | IDE0026 | `csharp_style_expression_bodied_indexers = when_on_single_line` | Single-line indexer with block body |
| 44 | IDE0022 | `csharp_style_expression_bodied_methods = false` | Expression-bodied method |
| 46 | IDE0024 | `csharp_style_expression_bodied_operators = false` | Expression-bodied operator |
| 48 | IDE1006 | naming: members PascalCase | method `badMethod` |
| 53 | IDE1006 | naming: parameters camelCase | `Param` |
| 55 | IDE0011 | `csharp_prefer_braces = true` | `if` without braces |
| 57 | IDE0008 | `csharp_style_var_for_built_in_types = false` | `var number = 3;` |
| 58 | IDE0007 | `csharp_style_var_when_type_is_apparent = true` | `StringBuilder builder = new StringBuilder();` |
| 59 | IDE0008 | `csharp_style_var_elsewhere = false` | `var built = Make();` |
| 60 | IDE1006 | naming: locals camelCase | `LocalValue` |
| 61 | IDE1006 | naming: constants PascalCase | local constant `localConst` |
| 62 | IDE0061 | `csharp_style_expression_bodied_local_functions = false` | Expression-bodied local function |
| 63 | IDE1006 | naming: members PascalCase | local function `localFunction` |
| 67 | WHITESPACE | `indent_style = space` | Tab indentation (reported at 67:1 and 67:13) |
| 68 | WHITESPACE | `indent_size = 4` | Two-space indentation (68:3) |
| 70 | WHITESPACE | `trim_trailing_whitespace = true` | Three trailing spaces after `_value = 2;` (70:24) |
| 78 | FINALNEWLINE | `insert_final_newline = true` | No newline after the last `}` (78:2) |

Totals in the report: `CHARSET` 1, `IMPORTS` 1, `FINALNEWLINE` 1, `WHITESPACE` 4 (lines 67 twice, 68, 70),
`IDE0007` 1, `IDE0008` 2, `IDE0011` 1, `IDE0021` 1, `IDE0022` 1, `IDE0024` 1, `IDE0025` 1,
`IDE0026` 1, `IDE0027` 1, `IDE0061` 1, `IDE0065` 1, `IDE0161` 1, `IDE1006` 14.

## Rules that cannot live in the file

- `end_of_line = lf` (`ENDOFLINE`): `.gitattributes` normalizes line endings to LF, so a CRLF copy
  would not survive a commit. The test creates the violation by rewriting a copy of the fixture (or
  any clean file) with `\r\n`; `dotnet format` then reports `ENDOFLINE` ("Fix end of line marker")
  for every line.
- `CA1707` (underscores in externally visible names) is `warning` in `src/.editorconfig` and `none`
  in `tests/.editorconfig`, where this fixture lives. To check it, copy a file with a public
  `Parse_EmptyInput_ReturnsNothing()` method under a `src/` path; `dotnet format` reports `CA1707`.
- `CS1591` (missing XML documentation) is `warning` in `src/.editorconfig`, `suggestion` in the root
  and `none` in `tests/.editorconfig`. It is a compiler warning that needs
  `GenerateDocumentationFile` and shows up in `dotnet build`, not in `dotnet format`.
- `csharp_style_expression_bodied_lambdas = true:silent` is informational only, so it has no violation.
