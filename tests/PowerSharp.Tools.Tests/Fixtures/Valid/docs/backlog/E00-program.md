# E00 — Program

- Status: todo
- Milestones: M0, M1, M2
- Priority: P0
- Spec: [00-overview.md](../spec/00-overview.md)
- Depends on: none
- Goal: A fixture epic with inheritance, overrides and readiness cases.

## Scope

Fixture only.

- Note: a bullet in prose is not a field.

## Exit criteria

1. The tests pass.

## Stories

### S00.01 — First story

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: none
- Spec: FR-GEN-001..003
- Story: As a tester, I want a first story, so that readiness can be checked.
- Acceptance criteria:
  1. Its tasks parse.
  2. Continuation lines join the field.

#### T00.01.01 — Finished task

- Status: done
- Estimate: XS
- Depends on: none
- Spec: FR-GEN-001
- Files: a.txt
- Done when: Done.
- Tests: None.

#### T00.01.02 — Ready task

- Status: todo
- Estimate: S
- Depends on: T00.01.01
- Spec: FR-GEN-002, FR-GEN-003
- Files: b.txt
- Done when: Done.
- Tests: None.

#### T00.01.03 — Ready task with a lower priority

- Status: todo
- Priority: P1
- Estimate: M
- Depends on: none
- Spec: FR-GEN-001..003
- Files: c.txt
- Done when: Done.
- Tests: None.

#### T00.01.04 — Blocked task

- Status: blocked (waiting on decision D-001)
- Estimate: XS
- Depends on: none
- Spec: TR-GEN-001
- Files: d.txt
- Done when: Done.
- Tests: None.

#### T00.01.05 — Second ready P0 task

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-GEN-002
- Files: e.txt
- Done when: Done.
- Tests: None.

### S00.02 — Second story

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S00.01
- Spec: FR-GEN-010
- Story: As a tester, I want a story dependency, so that inheritance can be checked.
- Acceptance criteria:
  1. Its tasks wait for S00.01.

#### T00.02.01 — Waits on its story's dependency

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-GEN-010
- Files: f.txt
- Done when: Done.
- Tests: None.

#### T00.02.02 — Late hardening step

- Status: in-progress (tester, 2026-01-01)
- Milestone: M2
- Priority: P2
- Estimate: XS
- Depends on: T00.02.01
- Spec: FR-GEN-010
- Files: g.txt
- Done when: Done.
- Tests: None.
