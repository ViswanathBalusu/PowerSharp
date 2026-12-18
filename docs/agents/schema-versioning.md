# Schema versioning

The JSON schemas of the agent interface are versioned so that a client written for one release keeps working with the next, or learns from a version number that it will not. This page is the policy (spec 38, FR-AIX-202) and describes what CI checks. The list of schemas and their addresses is in [Published schemas](schemas/README.md).

## Versions

Every schema document has a version `major.minor`, and the version is part of its `$id`:

```text
https://schemas.powersharp.dev/agent/{name}/{major}.{minor}/{last segment of name}.schema.json
```

A new document starts at `1.0`. The generated documents take their version from the `Versions` of `SchemaSources.Default` in `tools/PowerSharp.SchemaGen/SchemaGen.cs` (a document that is not listed is at `1.0`); the `$id` of a hand-written schema carries its version in the file.

## Which change needs which version

A schema describes both what a client may send and what the library returns, so the rules look at what the schema accepts and at what it promises.

| Change | Needs |
|---|---|
| Text for people changes: `title`, `description`, `$comment`, `examples`, `default`, `deprecated`, `readOnly`, `writeOnly` | No new version |
| An optional member is added (`properties`) | Minor |
| An allowed value is added (`enum`, an alternative in `anyOf` or `oneOf`) | Minor |
| A definition is added (`$defs`) | Minor |
| A limit is loosened, or a restriction is dropped (`minimum` lowered, `maxLength` raised, `pattern`, `const`, `enum` or `format` removed, `required` entry removed, `additionalProperties: false` removed, `uniqueItems` dropped) | Minor |
| A new document is added | Minor, and the document starts at `1.0` |
| A member is removed (`properties`), or a definition is removed | Major |
| An allowed value is removed (`enum`, an alternative of `anyOf` or `oneOf`) | Major |
| The `type` changes in any way, also when it only widens (`"string"` to `["string", "null"]`) | Major |
| A limit is tightened or added (`minimum` raised, `maxLength` lowered, a new `pattern`, `const`, `enum`, `format`, `multipleOf`, `uniqueItems`, `additionalProperties: false`, an `anyOf` or `allOf`) | Major |
| A member becomes required, or a new member is required (`required` entry added) | Major |
| A `$ref` points somewhere else | Major |
| A keyword the policy does not know changes | Major |
| A document is removed | Major, and it cannot be satisfied inside one release line (see below) |

The spec text says "additions are minor, removals and type changes are major". Three points go beyond it:

- An addition that makes values invalid that were valid before is not an addition. A new required member and a new limit are major, because a client written for the old schema would send a value that the new schema rejects.
- A new `enum` value or `anyOf` alternative is an addition (minor), as the spec asks. A client that reads results with an exhaustive `switch` can meet the new value, so the notes of the release have to mention such an addition.
- Several changes in one document need the highest version any of them needs, once. Two breaking changes need `2.0`, not `3.0`.

A version never goes down. Raising a version when nothing changed is allowed.

## How it is checked

`PowerSharp.SchemaGen compat` compares every `*.schema.json` below `schemas/agent` with the file of the same path below the baseline directory `schemas/baseline/agent`, which holds the schemas of the previous release. For each document it classifies every change (the classification is `SchemaDiff` in `tools/PowerSharp.SchemaGen/CompatibilityCheck.cs`), derives the version increase that the changes need, and fails with exit code 4 when the document's `$id` does not carry at least that increase. The error lists the document, the version it needs and every change with its JSON Pointer:

```text
The schemas in schemas/agent break the version policy against the baseline in schemas/baseline/agent (FR-AIX-202):
  deck-view.schema.json: 1 breaking change(s) since 1.0 need a major version; the document is at 1.0, it must be at least 2.0.
    /properties/etag: property 'etag' removed (breaking)
```

To fix it, raise the version of the document (`SchemaSources.Default.Versions`, or the `$id` of a hand-written schema) and regenerate with `dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate`.

The check also runs in `dotnet test` (`tools/PowerSharp.SchemaGen.Tests`, `CompatibilityCheckTests`), next to the drift test that compares `schemas/agent` with a fresh generation, so a change that has neither the regenerated file nor the version fails on a developer machine as well as in CI.

### The baseline

The baseline is the content of `schemas/agent` at the previous release, checked in as `schemas/baseline/agent`. It does not exist before the first release, and without it `compat` has nothing to compare and succeeds.

When a release is made, replace `schemas/baseline/agent` with a copy of `schemas/agent` (the same files, the same versions) in the release change, so that the next development cycle is compared with that release. The baseline is never edited for any other reason: editing it would hide a breaking change from the check.

### Removing a document

A document of the previous release that is gone is a breaking change, and `compat` reports it as a problem. A removal is therefore only possible in a release that is allowed to break clients, and the release change that replaces the baseline is also where the removal is accepted. The versioned address of the removed document stays published (see [Published schemas](schemas/README.md)).

## What clients can rely on

- The address of a published version never changes its content.
- Within one major version, a document only grows: what a client could send under `1.0` is still accepted under `1.3`.
- A client can pin the `$id` it was written against and read the newer document when it wants to adopt additions.
