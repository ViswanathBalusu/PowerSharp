# A2A 1.0 definitions

| What | Value |
|---|---|
| File | `a2a.proto` |
| Taken from | `specification/a2a.proto` of <https://github.com/a2aproject/A2A>, tag `v1.0.1`, commit `3303592588e388e62e0f69f701af531d2f4e3991` |
| Taken on | 2026-12-24 |
| Size | 35,844 bytes, unchanged |
| SHA-256 | `e195bf96ab630c69797851970203e1b2b6b19528f2e9803b7d904b91a5104016` |
| License | Apache-2.0, as the A2A protocol repository says |

| What | Value |
|---|---|
| File | `a2a.schema.json` |
| Taken from | <https://a2a-protocol.org/v1.0.0/spec/a2a.json>, the JSON Schema bundle of version 1.0 that the project generates from the definition |
| Taken on | 2026-12-24 |
| Size | 73,848 bytes, unchanged |
| SHA-256 | `6b6560c726289734799b7d5883be84e4cc0452600736db0f811341bac43b8d62` |
| License | Apache-2.0, as the A2A protocol repository says |

The definition is normative. Version 1.0.1 of it differs from 1.0.0 only in the comments on `tenant`. The schema has the names and types of the JSON form, and does not say which members are required or exclude each other. `ProtocolSchema.cs` takes both from the definition (`REQUIRED`, `oneof`). The order of the events of a stream is prose in the specification (sections 3.1.2, 3.1.6 and 11.7); `A2AStream` checks it.

To take a newer revision: replace the files, write the new values here, and run the tests of this project.

## License of the files

Copyright The A2A Authors, licensed under the Apache License, Version 2.0. The text of the license is at <https://www.apache.org/licenses/LICENSE-2.0>. The files are test data and are in no package.
