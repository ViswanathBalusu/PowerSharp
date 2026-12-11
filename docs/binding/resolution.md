# Binding path resolution and scopes

This document defines how a parsed path (see [grammar.md](grammar.md)) finds its value (FR-ENH-042 in [spec 40](../spec/40-enhancements.md)). It is implemented by `PathResolver`, `BindingScope` and `BindingValue` in `PowerSharp.Binding.Expressions` (T40.06.02).

Data is a `System.Text.Json.JsonElement`. Resolution never reflects over CLR objects, never evaluates anything and never throws for missing data.

## Scopes

- The **root scope** holds the whole data document.
- Every iteration of `{{#each path}}` pushes one **item scope** whose data is the current array item, and which knows its zero-based position and the length of the array.
- `{{#if}}` and `{{else}}` do not introduce a scope.

## Rules

1. **Start scope.** A path begins in the scope reached by its leading `../` steps (one scope up per step); without steps it begins in the current scope. A path that walks above the root scope is unresolved.
2. **First segment, nearest scope.** The first segment is looked up in the start scope's data, then in each parent scope in turn. The nearest scope whose data has that segment is chosen.
3. **Shadowing.** The remaining segments resolve in the chosen scope only. A key in a nearer scope therefore hides the same key in a parent completely, even when the rest of the path would exist in the parent. `../` is how a template reaches the hidden value: `{{../name}}`.
4. **`../` then fallback.** `../` only moves the start. If the first segment is not in that scope, lookup continues in the scopes above it as in rule 2.
5. **Segment kinds.** A key segment applies to a JSON object and is case-sensitive; an index segment applies to a JSON array. Any other combination, a missing key and an index at or beyond the array length are unresolved. If an object has duplicate keys the last one wins.
6. **Null.** JSON `null` is a resolved value (it shadows parents). Truthiness of `null` and of every other value is defined in [filters.md](filters.md#truthiness) (T40.06.04); `null` is false there. Filters and plain rendering of resolved values are defined in the same document (T40.06.03).
7. **Loop variables.** `@index` (zero-based), `@first` and `@last` belong to the start scope. They are unresolved unless the start scope is an `#each` item scope. `../@index` is the position in the enclosing `#each`. Loop variables are not data keys: a data key named `@index` is written `{{["@index"]}}`.

## Result

`PathResolver.Resolve` returns a `BindingValue`: unresolved, a JSON element, an index (`@index`) or a boolean (`@first`, `@last`). Unresolved is an ordinary value. The binder maps it to `BindOptions.Unresolved` (`Keep`, `Blank` or `Error`) and reports `PSA4003` for `Error` (FR-ENH-050); the resolver itself raises no diagnostics.
