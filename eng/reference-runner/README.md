# The PowerPoint reference runner

The Windows computer on which PowerPoint makes the truth baselines and opens the round-trip outputs every night (spec 36 section 4.8, FR-TST-170, FR-TST-172, FR-TST-504, decision D-010). Until one exists, the nightly job `powerpoint` is skipped, and the visual harness reports "truth skipped" (FR-TST-175).

## Setting it up

1. A person installs Windows and PowerPoint, activates PowerPoint with a license that allows this use, and starts it once to answer its first questions. No script does that.
2. As administrator: `powershell -File eng/reference-runner/Provision.ps1 -Step Account`. It creates an account without administrator rights and asks for its password.
3. Sign in with that account, start PowerPoint once, close it, and run `powershell -File eng/reference-runner/Provision.ps1 -Step Profile -ImageVersion 2026.12-1`. With `-RunnerFolder` and `-RepositoryUrl` it also registers the GitHub runner with the label `powerpoint`; GitHub's program asks for the token.
4. Sign out and in, then `powershell -File eng/reference-runner/Provision.ps1 -Step Verify`. Put its output into the pull request. It has no names of people.
5. Start the runner in the signed-in session (`run.cmd`). PowerPoint needs a desktop, so the runner is not a service.
6. Set the repository variable `REFERENCE_RUNNER` to `true`. The nightly job starts then.

Give the image a new version whenever Windows, PowerPoint, a font or a setting changes; the baselines name it. After a new build of PowerPoint run `powersharp-reference-render regenerate` ([tools/reference-render](../../tools/reference-render/README.md)).

The nightly job has no corpus files yet. `powersharp-corpus fetch` downloads every file, the hostile ones too, and those must not come to a computer with a network (FR-TST-500). Before step 6 the tool needs a way to leave the group `hostile` out, and the job a step that uses it. Until then the job fails with "PowerPoint was not asked".

## Rules

- The account processes files of the corpus store only, and nobody uses it for anything else.
- A self-hosted runner must never run code of a fork. The job runs for the default branch only, and only on the schedule or by hand.
- Only the bundled test fonts are installed beside those of Windows and Office. `Verify` fails for any other font of the account.
