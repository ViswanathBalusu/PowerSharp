# E01 — Architecture

- Status: todo
- Milestones: M1, M2
- Priority: P1
- Spec: [01-architecture.md](../spec/01-architecture.md)
- Depends on: E00
- Goal: A fixture epic with an epic-level dependency.

## Scope

Fixture only.

## Exit criteria

1. The tests pass.

## Stories

### S01.01 — Waits on an epic

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: E00
- Spec: FR-ARC-010..012
- Story: As a tester, I want an epic dependency, so that it blocks the story's tasks.
- Acceptance criteria:
  1. Its tasks wait for every task of E00.

#### T01.01.01 — Waits on E00

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-ARC-010..012
- Files: h.txt
- Done when: Done.
- Tests: None.

#### T01.01.02 — Abandoned task

- Status: wont-do (duplicate of T01.01.01)
- Estimate: XS
- Depends on: none
- Spec: FR-ARC-011
- Files: i.txt
- Done when: Done.
- Tests: None.

### S01.02 — Independent story

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: none
- Spec: FR-ARC-001, FR-ARC-002, SR-ARC-001
- Story: As a tester, I want a ready task in a later milestone, so that ordering can be checked.
- Acceptance criteria:
  1. Its task is ready.

#### T01.02.01 — Ready in a later milestone

- Status: todo
- Estimate: M
- Depends on: T01.02.02
- Spec: FR-ARC-001
- Files: j.txt
- Done when: Done.
- Tests: None.

#### T01.02.02 — Waits on T01.02.01

- Status: todo
- Estimate: S
- Depends on: T01.02.01
- Spec: FR-ARC-002
- Files: k.txt
- Done when: Done.
- Tests: None.
