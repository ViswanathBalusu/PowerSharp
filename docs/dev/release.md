# Releasing

The workflow that ties the stages together (`release.yml`, T02.08.01) does not exist yet. These parts do.

## Tags and versions

A release tag is `vMAJOR.MINOR.PATCH`, `vMAJOR.MINOR.PATCH-preview.N` or `vMAJOR.MINOR.PATCH-rc.N` on a commit of `main` or of a
`release/*` branch. `powersharp-eng release-version <tag>` checks both and prints version, prerelease flag and channel
(`.github/workflows/_release-version.yml`). After a stable release the same workflow opens a pull request that sets
`eng/ReleaseBaseline.props`; the repository must allow GitHub Actions to create pull requests.

## Release notes

`powersharp-eng release-notes <from-tag> <to-tag>` groups the merged pull requests by the epic of the task ID in their titles, lists the
breaking changes of the API baselines and package-validation suppressions, and states that the artifacts are unsigned unless `--signed` is
given. It needs a checkout with the history between the tags.

## Provenance

`.github/workflows/_attest.yml` creates SLSA build-provenance attestations for every package, symbol package, binary archive, checksum file
and SBOM of a release. Anyone can verify a downloaded file with the GitHub CLI:

`gh attestation verify <file> --repo <owner>/<repo>`

The command fails when the file was not built by a workflow of that repository, or was changed afterwards. nuget.org adds its own repository
signature to a package it serves, which changes the file: verify the copy of the package attached to the GitHub release, not the one from
the feed.

## After publishing

`.github/workflows/_verify-release.yml` restores `PowerSharp.All` from nuget.org into a new project, installs both tools, checks a binary
archive against `SHA256SUMS`, sends it `server/discover` and verifies the attestations. The release workflow must attach the packages, the
archives and `SHA256SUMS` to the GitHub release.
