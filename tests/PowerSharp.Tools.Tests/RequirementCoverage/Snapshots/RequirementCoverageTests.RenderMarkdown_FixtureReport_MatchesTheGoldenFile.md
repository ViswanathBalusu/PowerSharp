## Requirement coverage

3 of 7 requirements have tests (42.9%). 5 of 5 tests in 1 assembly name a requirement.

### Per chapter

Requirements with tests / requirements, by priority.

| Chapter | P0 | P1 | P2 | P3 | Total |
|---|---:|---:|---:|---:|---:|
| 01-alpha | 1 / 2 | 1 / 1 | 0 / 1 | - | 2 / 4 |
| 02-beta | 1 / 2 | - | - | 0 / 1 | 1 / 3 |
| **All** | 2 / 4 | 1 / 1 | 0 / 1 | 0 / 1 | 3 / 7 |

### P0 requirements without tests

2 P0 requirements have no test that names them with [Requirement].

**01-alpha**

- `FR-AAA-002` (M2, verify U)

**02-beta**

- `FR-BBB-002` (M5, verify C)

### Requirement IDs that the spec does not define

- `FR-ZZZ-999`: Fixture.Tests.AlphaTests.Test2

### Tests per requirement

**01-alpha**

- `FR-AAA-001`: Fixture.Tests.AlphaTests+Inner.NestedTest, Fixture.Tests.AlphaTests.Test1, Fixture.Tests.AlphaTests.Test2
- `FR-AAA-003`: Fixture.Tests.AlphaTests.Test2, Fixture.Tests.BetaTests.Custom

**02-beta**

- `NFR-BBB-001`: Fixture.Tests.BetaTests.AnnotatedHelper
