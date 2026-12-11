# Binding filters, truthiness and conditionals

This document defines the formatting filters of `{{path | filter(arg) | …}}` (FR-ENH-046) and the truthiness rule behind `{{#if}}` and `{{else}}` (FR-ENH-043) in [spec 40](../spec/40-enhancements.md). Syntax is in [grammar.md](grammar.md), path resolution in [resolution.md](resolution.md). The filters are implemented by `BindingFilters` and `BindingFilterException`, the conditionals by `Truthiness` and `BindingBranch`, all in `PowerSharp.Binding.Expressions` (T40.06.03, T40.06.04).

## Formatting filters

A value tag resolves its path (see resolution.md) and applies its filters from left to right. Each filter receives the output of the previous one, which is text after the first filter. The result is the text the binder inserts.

### Culture and determinism

- **The culture is explicit.** The filters take a `CultureInfo` from the caller, which the binder passes from `BindOptions.Culture` (default `CultureInfo.InvariantCulture`). They never read the current culture, the clock or the time zone, and never ask the operating system for anything else. The output depends only on the value, the arguments and the given culture.
- **Plain numbers are invariant.** A number without `number(format)` is written with the shortest digits that round-trip (`InvariantFormat`, FR-CORE-302/303), for example `1234.5`, `42`, `1E300`. `number` without a format replaces only the decimal point and the minus sign with those of the culture.
- **Plain rendering.** A value tag without filters renders a string as it is, a number in the invariant form above, a boolean as `true` or `false` and JSON `null` as the empty string. An array or an object is a binding error (it has no text form).
- **ICU.** With a real culture, the names, separators and patterns come from the platform's culture data (ICU or NLS), so they can differ between platform versions. Output that must not change should use the invariant culture or a format that avoids culture text (`0.00`, `yyyy-MM-dd`).

### Filters

| Filter | Arguments | Input | Result |
|---|---|---|---|
| `number` | optional format string | number, or a string in invariant number form | The number. Without a format: invariant digits with the culture's decimal separator and minus sign, no grouping. With a format: a .NET standard or custom numeric format string interpreted with the culture (`N2` is `1,234.57` in invariant and `1.234,57` in de-DE; `0.00`, `#,##0`) |
| `percent` | optional whole number of decimals, 0 to 20, default 0 | number (a ratio) | The value times 100 with that many decimals in the culture's percent pattern (`0.256 \| percent(1)` is `25.6 %` in invariant, `25,6 %` in de-DE) |
| `currency` | required ISO 4217 code, three ASCII letters | number | The amount with the minor-unit digits of the currency (0 for JPY, 3 for KWD, 2 unless listed in ISO 4217). If the code is the currency of the culture's region, the culture's own symbol and patterns apply (`$1,234.50` in en-US). Any other code is written as its upper-case code set off by a space (`USD 1,234.50`, `1.234,50 USD` in de-DE). The invariant culture has no region and writes `USD 1,234.50` and `-USD 5.00` |
| `date` | optional format string | ISO 8601 string | The date or date and time, formatted with a .NET standard or custom date format string and the culture's names, calendar and patterns. Default `yyyy-MM-dd` in the Gregorian calendar whatever the culture |
| `upper` | none | any scalar | Upper-case with the culture's casing rules (`i` is `I` in invariant, `İ` in tr-TR) |
| `lower` | none | any scalar | Lower-case with the culture's casing rules |
| `truncate` | required whole number of characters, 0 or more | any scalar | The text cut after that many Unicode scalar values (so an emoji counts as one and a surrogate pair is never split). No ellipsis is added. Shorter text is unchanged |

Filter names are lower case and case sensitive.

### Inputs

- A **number** is a JSON number, the loop variable `@index`, or a string in the invariant JSON number form (`-12.5`, `1.2e3`; no spaces, no group separators, no `NaN`). Formatted text from another culture such as `1,5` is not a number.
- Numbers are read as `decimal` when they fit (so `0.1` is exact and `1.50` formats like `1.5`), else as `double`. A number that does not fit a double is an error.
- **`date` input** must be a string in ISO 8601 extended format: `yyyy-MM-dd`, or `yyyy-MM-ddTHH:mm`, `yyyy-MM-ddTHH:mm:ss` or `yyyy-MM-ddTHH:mm:ss.f…` (up to seven fraction digits), each optionally followed by `Z` or an offset `±hh:mm`. A value without an offset is read as UTC, so the result never depends on the machine's time zone; an explicit offset is kept (`zzz` prints it). Week dates, ordinal dates and basic format without separators are not accepted.
- **Booleans** are accepted by `upper`, `lower` and `truncate` (as `true` or `false`) and rejected by the numeric and date filters.
- **JSON `null`** gives the empty string through any chain of filters, with no error.
- An **unresolved** path has no text: `Apply` returns `null` and the binder decides by `BindOptions.Unresolved` (FR-ENH-050). The filters of an unresolved path are still checked, so a template with a bad filter fails the same way for every data set.
- An **array or object** is a binding error at the position of the path.

### Format strings

Format arguments are passed to .NET number and date formatting with the given culture, so every .NET standard and custom format string is available. To keep formatting bounded and portable:

- A format has 1 to 64 UTF-16 code units.
- A standard numeric format (a letter followed by digits, such as `F2`) has a precision of at most two digits.
- A format that .NET rejects for the value (for example `x` for a number, `%` for a date) is a binding error at the format argument.
- No format string can run code or read data other than the value; the language still has no operators or calls.

### Errors

Every filter error is a `BindingFilterException` with the zero-based UTF-16 offset of the offending token, the filter name (empty when the error is not about one filter) and the reason. Spec 40 names no diagnostic code for filter errors (`PSA4003` is for unresolved paths, `PSA4002` for generation bounds), so none is assigned here; the binder reports the exception through the operation error of the call.

| Situation | Offset points at |
|---|---|
| Unknown filter (the message lists the known ones) | the filter name |
| Wrong number of arguments | the filter name |
| Argument of the wrong type or outside its range (`truncate("3")`, `percent(1.5)`, `currency("US")`, an invalid format) | the argument |
| Value that the filter cannot format (`number` of `"abc"` or `true`, `date` of a non-ISO string) | the filter name |
| Value that is an array or object | the path |

## Truthiness

One rule decides `{{#if path}}` for text, for shapes (`bind:if`) and for slides, so they cannot disagree (`Truthiness.IsTrue`).

| Value | Truthiness |
|---|---|
| Unresolved path | false |
| JSON `null` | false |
| `false` | false |
| Number zero (`0`, `0.0`, `-0`, `0e5`) | false |
| Empty string `""` | false |
| Empty array `[]` | false |
| `true` | true |
| Any other number (`1`, `-1`, `0.1`, `1e-400`) | true |
| Any other string, including `" "`, `"0"` and `"false"` | true |
| Non-empty array (`[0]`, `[null]`) | true |
| Any object, including `{}` | true |
| `@index` | false at position 0, true after |
| `@first`, `@last` | their boolean value |

The decision for a number reads the digits of the JSON text, not a converted value, so `1e-400` (which a `double` cannot hold) is still true. A resolved `null` shadows a parent's value (resolution rule 6) and is therefore false.

## `#if` and `else`

`{{#if path}}A{{else}}B{{/if}}` keeps `A` when the path is truthy and `B` otherwise; without `else` a false condition keeps nothing. `#if` does not introduce a scope. `Truthiness.SelectBranch(nodes, ifIndex, scope)` finds, in the flat node list of a parse, the range of nodes to keep and the index of the matching `{{/if}}`; an `else` or close tag of a nested block belongs to that block.
