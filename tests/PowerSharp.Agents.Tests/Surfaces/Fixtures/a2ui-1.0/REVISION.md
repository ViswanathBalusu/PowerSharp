# A2UI 1.0 schemas

The published JSON Schemas of A2UI 1.0 and its basic catalog, unchanged. Repository: <https://github.com/google/A2UI>, commit `007636305526e1ede23008d0cca176aea0e33e6e` (2026-12-18). Taken on 2026-12-24.

| File | Taken from | Bytes | SHA-256 |
|---|---|---|---|
| `agent_to_renderer.json` | `specification/v1_0/json/agent_to_renderer.json` of the repository | 8,820 | `d15e9233bffd8a73f7e5b043a2b095eb5418d5779364b45db30a2f9ce70c3b61` |
| `agent_to_renderer_list.json` | `specification/v1_0/json/agent_to_renderer_list.json` of the repository | 368 | `3d3fef882fe5cc22932d3a91713defaeeb329126200954c06bf9f2c56df51c56` |
| `catalog.json` | <https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json> | 42,686 | `4d625000da803693b778473ccb72c85d5f975a84cab2c175b6117e8d27c123db` |
| `common_types.json` | `specification/v1_0/json/common_types.json` of the repository | 13,941 | `a0b7eba6314bc286b7e97164a7c024a81c79f351abb56937074fb65bad515754` |
| `renderer_capabilities.json` | `specification/v1_0/json/renderer_capabilities.json` of the repository | 1,436 | `2a47c1220216840eef5424b1876ce1341a26d8b0525e5e6f86ee1a3fbcc09921` |
| `renderer_to_agent.json` | `specification/v1_0/json/renderer_to_agent.json` of the repository | 6,345 | `37943270bac2435bf3c571ce88bf22d0905c0e3fd4a4bea7e5a1387759828931` |

The catalog is not a file of the repository: the site publishes what is generated there. `SurfaceConformanceTests.cs` checks the hashes, every generated surface and the actions of the tests against these files. `A2uiSchema.cs` is the validator; it fails for a keyword that it does not know.

To take a newer revision: replace the files, write the new values here, and run the tests of this project.

## License of the files

Copyright Google LLC and the A2UI authors, licensed under the Apache License, Version 2.0. The text of the license is at <https://www.apache.org/licenses/LICENSE-2.0>. The files are test data and are in no package.
