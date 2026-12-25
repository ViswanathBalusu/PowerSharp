# Compression and command-line error codes PSA3401

The operation errors of the convenience APIs (spec 34 section 12). The full entries are in [the code reference](../../reference/codes.md).

## PSA3401

- Name: `ScopeRefNotASlide`
- Meaning: A scope ref is not a slide.
- Severity: error

Remediation: No operation raises this code any more; it stays reserved. The compression operations take refs of slides, layouts, masters, notes or shapes as their scope.
