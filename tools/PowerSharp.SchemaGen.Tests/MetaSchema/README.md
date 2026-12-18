# JSON Schema 2020-12 meta-schemas (test data)

`schema.json`, `core.json`, `applicator.json`, `unevaluated.json`, `validation.json`, `meta-data.json`, `format-annotation.json`
and `content.json` are the unmodified meta-schema documents of JSON Schema draft 2020-12, downloaded from
`https://json-schema.org/draft/2020-12/schema` and `https://json-schema.org/draft/2020-12/meta/<vocabulary>` (the file names are
the last segment of each URL). They are not shipped in any package; `tools/PowerSharp.SchemaGen.Tests` uses them to check that every
generated schema is a valid JSON Schema 2020-12 document (T38.10.01).

License: Copyright (c) 2022 JSON Schema Specification Authors, licensed under the BSD 3-Clause License or the Academic Free
License 3.0 (the choice is the user's); the full text is in `LICENSE.txt`, copied from
`https://github.com/json-schema-org/json-schema-spec/blob/main/LICENSE`.
