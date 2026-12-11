# Security policy

## Reporting a vulnerability

Report security issues privately. Do not open a public issue or pull request for them.

Use GitHub private vulnerability reporting: open the repository's **Security** tab and choose **Report a vulnerability**. Describe the affected component, the steps to reproduce, the impact, and the version or commit. A minimal reproducer (for example a crafted file or a fuzz input) helps the most.

## Supported versions

- Before the first stable release, only the default branch (`main`) receives security fixes.
- After 1.0, the latest published minor version of each package receives security fixes.

## Disclosure

We coordinate disclosure with the reporter. The disclosure window is at most 90 days from the report. We publish the fix and the advisory within that window, or earlier once a fix is available.

Every confirmed security fix comes with a regression test (a unit test or a fuzz reproducer) in the same change.

Requirements: [docs/spec/35-nfr-performance.md](docs/spec/35-nfr-performance.md) (NFR-NFR-183 and NFR-NFR-184).
