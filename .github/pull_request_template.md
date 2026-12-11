## Backlog tasks

<!-- Task IDs from docs/backlog, for example T04.02.01. One PR should normally close one task. -->

- Tasks:

## Requirements

<!-- Requirement IDs cited by the tasks, for example FR-TXT-042 or NFR-TST-009. Find them in the chapter tables under docs/spec. -->

- Requirements:

## Summary

<!-- What changed and why, in a few sentences. -->

## Test evidence

<!-- Commands run and their results, for example `dotnet test PowerSharp.slnx`, plus links to CI runs or golden files. -->

- [ ] `dotnet build PowerSharp.slnx -c Release` passes
- [ ] `dotnet test PowerSharp.slnx` passes
- [ ] Tests named in the task's "Tests" field exist and pass

Evidence:

## Checklist

- [ ] The task's Definition of Done in docs/backlog/README.md holds
- [ ] Operations, `DeckView` fields and lint rules exist for any feature (AGENTS.md rule 4)
- [ ] `powersharp-spec backlog validate` and `backlog status` run clean
- [ ] No file under `Aspose.Slides/` is opened, copied or committed
- [ ] If this PR fixes a security defect, it adds the regression test (unit test or fuzz reproducer) that reproduces it ([SECURITY.md](../SECURITY.md), NFR-NFR-184)

## API review

- [ ] This PR does not change any `PublicAPI.Unshipped.txt`, or the API review is complete: each item of the checklist in [docs/api/review-guide.md](../docs/api/review-guide.md) is checked and the sign-off is recorded in docs/decisions.md

## Clean-room attestation

- [ ] I did not open, decompile, run or copy anything in `Aspose.Slides/`, and I did not read Aspose documentation while implementing this change. The work is based on `docs/spec`, public standards and files the team created or observed ([ADR-0006](../docs/spec/adr/0006-clean-room-process.md)).
