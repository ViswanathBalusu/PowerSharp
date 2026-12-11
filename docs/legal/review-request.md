# Legal review request: PowerSharp clean-room process and Aspose.Slides research

Status: draft for the owner to send to counsel. Decision record: [D-011](../decisions.md) (legal review, pending). Related: [D-098](../decisions.md) (compatibility facade, pending).

## 1. Purpose

PowerSharp is a new, MIT-licensed .NET library for creating, reading, editing, converting and rendering presentations. It is being built clean-room. Aspose.Slides for .NET is used only as a feature-parity reference, and only through a feature inventory that records names, signatures and counts, not code.

The project asks counsel to review three things before the first public package ships (FR-GEN-006, [ADR-0006](../spec/adr/0006-clean-room-process.md) item 6):

1. Whether the Aspose.Slides EULA bears on how the research catalog was produced and on how it is used.
2. Whether the project may keep and use the catalog for coverage checks.
3. Whether an optional compatibility facade that mirrors Aspose.Slides type and member names is acceptable, and anything else the ADRs flag.

No legal conclusion is drawn in this brief. Counsel's answers decide the outcome.

## 2. What was inspected and how

The full method, evidence and limits are in the [research README](../research/aspose-slides-inspection/README.md). In short:

- Static metadata reading only. The inspection read assembly identity, references, embedded resources, the type inventory and public member signatures from the metadata tables of five Aspose.Slides builds. It also listed native engine exports and imports.
- No IL method bodies were read, nothing was decompiled, and no Aspose code was executed. The README states that the tool's call-edge, field-access and string collections were not used.
- The outputs are a summary of 1,193 exposed public types, member signatures, enum values, P/Invoke names, and dependency facts. The README describes the catalog as "names, signatures, counts and dependency facts, not code."
- The inspection used a reverse-engineering analysis tool (REA 6.8.0) in static mode. Counsel should note this, because the tool category is what the EULA question concerns.

## 3. Clean-room process

[ADR-0006](../spec/adr/0006-clean-room-process.md) sets the rules that implementers follow:

- The research folder is the only place Aspose-derived facts live.
- Implementers work from the PowerSharp spec and public standards (ECMA-376, ISO 32000, ODF, Microsoft open specifications and others). They do not open, decompile or execute Aspose binaries, and they do not read Aspose documentation while implementing.
- Built-in content that no standard publishes is authored by the team, with authorship recorded in commit history.
- Every pull request carries a clean-room attestation checkbox.
- Counsel reviews the EULA and this process before the first public release, and again before any compatibility facade ships.

The same rules appear in the research README ("Clean-room rules") and in [spec 37](../spec/37-compat-out-of-scope.md) (FR-CMP-040, FR-CMP-042, FR-CMP-073).

## 4. Planned license

PowerSharp will be released under the MIT License ([ADR-0009](../spec/adr/0009-mit-license.md), decision [D-001](../decisions.md)). Every package will carry `PackageLicenseExpression` = `MIT`, and the repository will have a `LICENSE` file. ADR-0009 states that the license choice does not change the clean-room process or the legal review.

## 5. Questions for counsel

1. **EULA reverse-engineering clause.** Does the Aspose.Slides EULA's reverse-engineering or decompilation clause bear on how the research catalog was produced (the static metadata inspection described in section 2) or on its use?
2. **Use of the research catalog.** May the project keep and use the research catalog (type names, API surface inventory, enum values, signatures) for coverage checks, that is, to record whether PowerSharp covers each Aspose.Slides feature? The catalog is not to be used as an API to copy.
3. **Compatibility facade.** Is a compatibility facade acceptable? [Spec 37](../spec/37-compat-out-of-scope.md) (section 3.2 and section 4.5) describes an optional package, `PowerSharp.Compat.AsposeSlides`, whose types and members use Aspose.Slides names and forward to PowerSharp. A namespace-identical shim is excluded unless counsel approves it in writing (FR-CMP-073). The owner has not decided whether the facade is wanted at all ([D-098](../decisions.md); default: tier 0 and tier 1 only).
4. **Anything else the ADRs flag.** The ADRs, the research README and spec 37 point counsel to these items: the EULA as a whole (ADR-0006 item 6); the trademark use of "Aspose" in documentation and in any facade (spec 37 lists trademarks among the legal risks); and the team-authored built-in content (SmartArt layouts, animation templates, themes, icons), whose provenance rests on the commit history. Counsel should say whether other items require review.

## 6. What the project will do with each answer

| Question | If counsel approves | If counsel objects or asks for changes |
|---|---|---|
| 1. EULA clause | Record the approval in [D-011](../decisions.md) and keep the research folder as is. | Stop using the research folder for new work and record the required changes in D-011. Re-scope the inspection with counsel before any further reading. |
| 2. Catalog use | Keep the catalog for coverage checks only (ADR-0006 rule 3). | Limit the catalog to the names needed for coverage, or remove it from the repository and do coverage checks another way. Record the change in D-011. |
| 3. Facade | Owner decides whether to build tier 2 ([D-098](../decisions.md)) and records the scope in `docs/migration/facade-scope.md` (FR-CMP-050). Counsel re-reviews before the facade ships (FR-CMP-040). | Default stands: tier 0 (migration docs) and tier 1 (analyzers) only. No tier 2 or tier 3 code is written. The planned release gate in [E00](../backlog/E00-program-setup.md) (T00.05.01) will refuse to publish while D-011 is pending. |

Until D-011 is recorded as approved, the release gate blocks publishing. The license decision (D-001) does not depend on these answers.

## 7. Materials enclosed

- [Research README](../research/aspose-slides-inspection/README.md): inspection method, findings and clean-room rules.
- [ADR-0006 Clean-room process](../spec/adr/0006-clean-room-process.md).
- [ADR-0009 MIT license](../spec/adr/0009-mit-license.md).
- [Spec 37 Compatibility facade and out-of-scope list](../spec/37-compat-out-of-scope.md), sections 3 and 4.
- [Decision log](../decisions.md): D-001, D-011 and D-098.
- [E00 program setup backlog](../backlog/E00-program-setup.md): story S00.02 and task T00.05.01 (release gate).

Counsel is not sent the Aspose.Slides folder or its contents. Counsel should review the Aspose.Slides EULA from its own copy, which the owner supplies.
