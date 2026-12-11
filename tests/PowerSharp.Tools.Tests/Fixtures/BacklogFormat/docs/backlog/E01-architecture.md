# E01 — Architecture

- Status: todo
- Milestones: M1, M2
- Priority: P1
- Spec: [01-architecture.md](../spec/01-architecture.md)
- Depends on: E00
- Goal: Every format rule broken once.

## Scope

Fixture only.

## Exit criteria

1. The tests fail as intended.

## Stories

### S01.01 — Story with format errors

- Status: started
- Milestone: M9
- Priority: P0
- Depends on: none
- Spec: FR-ARC-010..012
- Story: As a tester, I want broken fields, so that each rule fires.
- Acceptance criteria:
  1. Every rule fires.

#### T01.01.01 — Task with a bad estimate and an unknown field

- Status: todo
- Estimate: XL
- Owner: someone
- Depends on: T01.09.09, nonsense
- Spec: FR-ARC-099, FR-ARC-010..019, FR-ARC-012..010, not-a-requirement
- Files: a.txt
- Done when: Done.
- Tests: None.

#### T01.01.01 — Duplicate ID

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-ARC-011
- Files: b.txt
- Done when: Done.

#### T01.01.03 - Hyphen instead of an em dash

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-ARC-011
- Files: c.txt
- Done when: Done.
- Tests: None.

### S01.02 — Second story

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: none
- Spec: FR-ARC-001
- Story: As a tester, I want a misplaced task, so that nesting is checked.
- Acceptance criteria:
  1. The misplaced task is reported.

#### T01.03.01 — Task under the wrong story

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-ARC-001
- Files: d.txt
- Done when: Done.
- Tests: None.
