# Epic index

Epic `ENN` implements spec chapter `NN`. Story and task counts and progress are in the generated [STATUS.md](STATUS.md).

| Epic | Title | Spec | Milestones | Pri | Depends on |
|---|---|---|---|---|---|
| [E00](E00-program-setup.md) | Program setup and governance | [00](../spec/00-overview.md) | M0, M7 | P0 | none |
| [E01](E01-architecture-skeleton.md) | Architecture skeleton and API conventions | [01](../spec/01-architecture.md) | M0, M1 | P0 | E00 |
| [E02](E02-build-packaging-ci.md) | Build, packaging and CI | [02](../spec/02-platform-build-packaging.md) | M0–M3 | P0 | E00 |
| [E03](E03-display-list.md) | Display list and rendering contract | [03](../spec/03-display-list.md) | M2–M4 | P0 | E01, E04 |
| [E04](E04-core-primitives.md) | Core primitives | [04](../spec/04-core-primitives.md) | M0–M2 | P0 | E01, E02, E36 |
| [E05](E05-diagnostics-limits-resources.md) | Diagnostics, limits, cancellation, resource loading | [05](../spec/05-diagnostics-limits-resources.md) | M0–M3, M6 | P0 | E01, E04, E36 |
| [E06](E06-packaging.md) | Packaging: OPC, ZIP, CFB, MCE | [06](../spec/06-packaging.md) | M0–M2 | P0 | E04, E05, E36 |
| [E07](E07-document-model.md) | Presentation document model | [07](../spec/07-document-model.md) | M1–M3 | P0 | E01, E04, E05, E06 |
| [E08](E08-themes-styles.md) | Themes, color mapping and style matrix | [08](../spec/08-themes-styles.md) | M1, M2 | P0 | E04, E07, E21 |
| [E09](E09-shapes-geometry.md) | Shapes and geometry | [09](../spec/09-shapes-geometry.md) | M1, M2, M6 | P0 | E01, E04, E05, E06, E07, E08, E21, E38 |
| [E10](E10-fill-line-effects-3d.md) | Fill, line, effects and 3D | [10](../spec/10-fill-line-effects-3d.md) | M1, M2, M4 | P0 | E04, E07, E08, E09, E21, E38 |
| [E11](E11-text-model.md) | Text model | [11](../spec/11-text-model.md) | M1, M2, M6 | P0 | E01, E04, E05, E06, E07, E08, E09, E21, E36, E38 |
| [E12](E12-fonts-text-layout.md) | Fonts and text layout engine | [12](../spec/12-fonts-text-layout.md) | M1–M3, M6, M7 | P0 | E01, E02, E03, E04, E05, E11, E36, E38 |
| [E13](E13-tables.md) | Tables | [13](../spec/13-tables.md) | M1, M2 | P0 | E09, E10, E12, E21, E38 |
| [E14](E14-pictures-imaging.md) | Pictures and imaging | [14](../spec/14-pictures-imaging.md) | M1–M3, M6, M7 | P0 | E01, E03, E04, E05, E06, E07, E09, E10, E12, E21, E38 |
| [E15](E15-media-ole-ink-zoom.md) | Media, OLE, ActiveX, ink and zoom | [15](../spec/15-media-ole-ink-zoom.md) | M4, M6, M7 | P1 | E06, E07, E09, E14, E18, E21, E38 |
| [E16](E16-charts-model-data.md) | Charts: model, data, workbook | [16](../spec/16-charts-model-data.md) | M4 | P0 | E06, E07, E08, E09, E10, E11, E21, E36, E38 |
| [E17](E17-charts-rendering.md) | Charts: layout and rendering | [17](../spec/17-charts-rendering.md) | M4, M7 | P0 | E16, E24, E03, E10, E12, E25, E29, E36, E38 |
| [E18](E18-smartart.md) | SmartArt | [18](../spec/18-smartart.md) | M4, M6, M7 | P1 | E01, E05, E07, E08, E09, E10, E11, E12, E14, E21, E24, E36, E38 |
| [E19](E19-math.md) | Math (OMML) | [19](../spec/19-math.md) | M4, M6 | P1 | E01, E06, E11, E12, E21, E36, E38 |
| [E20](E20-animation-transitions.md) | Animation, timing and transitions | [20](../spec/20-animation-transitions.md) | M4, M6 | P1 | E07, E09, E11, E12, E15, E16, E17, E18, E21, E24, E38 |
| [E21](E21-pptx-io.md) | PPTX / PresentationML I/O | [21](../spec/21-pptx-io.md) | M1, M2, M5–M7 | P0 | E01, E04, E05, E06, E07 |
| [E22](E22-ppt-binary-io.md) | PPT binary I/O | [22](../spec/22-ppt-binary-io.md) | M5–M7 | P1 | E06, E07, E08, E09, E10, E11, E13, E14, E15, E20, E21, E32, E33, E38 |
| [E23](E23-odp-io.md) | OpenDocument presentation I/O | [23](../spec/23-odp-io.md) | M5–M7 | P1 | E06, E07, E08, E09, E10, E11, E13, E14, E15, E16, E19, E20, E21, E22, E32, E38 |
| [E24](E24-scene-construction.md) | Scene construction and page layouts | [24](../spec/24-scene-construction.md) | M2–M4, M7 | P0 | E03, E07, E08, E09, E11, E12, E14, E25 |
| [E25](E25-raster-backend.md) | Managed raster backend and image outputs | [25](../spec/25-raster-backend.md) | M2, M3, M6, M7 | P0 | E03, E05, E12, E14 |
| [E26](E26-native-core.md) | Rust native rendering core | [26](../spec/26-native-core.md) | M3–M7 | P1 | E02, E03, E25, E36 |
| [E27](E27-pdf-export.md) | PDF export | [27](../spec/27-pdf-export.md) | M3, M4 | P0 | E03, E05, E07, E12, E14, E24, E25, E38 |
| [E28](E28-xps-export.md) | XPS export | [28](../spec/28-xps-export.md) | M3 | P1 | E03, E06, E12, E14, E24, E25, E27 |
| [E29](E29-svg-emf-export.md) | SVG and EMF export | [29](../spec/29-svg-emf-export.md) | M3 | P1 | E03, E12, E14, E24, E25, E27 |
| [E30](E30-web-exports.md) | HTML, HTML5, Markdown, XAML, GIF and frame player | [30](../spec/30-web-exports.md) | M6 | P1 | E11, E12, E15, E19, E20, E24, E25, E27, E28, E29, E38 |
| [E31](E31-import.md) | Import: PDF, HTML, Excel | [31](../spec/31-import.md) | M6, M7 | P1 | E03, E05, E06, E07, E09, E10, E11, E12, E13, E14, E16, E25, E32, E36, E38 |
| [E32](E32-security.md) | Security: encryption, protection, signatures, labels | [32](../spec/32-security.md) | M5–M7 | P0 | E06, E07, E15, E21, E33, E38, E39 |
| [E33](E33-vba.md) | VBA projects | [33](../spec/33-vba.md) | M5, M7 | P1 | E06, E21, E22, E32, E38, E39 |
| [E34](E34-convenience-apis.md) | Convenience APIs and utilities | [34](../spec/34-convenience-apis.md) | M6, M7 | P1 | E07, E21, E25, E27, E38 |
| [E35](E35-nfr-performance.md) | Non-functional requirements and performance | [35](../spec/35-nfr-performance.md) | M1–M7 | P0 | E02, E36 |
| [E36](E36-testing-conformance.md) | Testing and conformance infrastructure | [36](../spec/36-testing-conformance.md) | M0–M3, M5–M7 | P0 | E00, E02 |
| [E37](E37-compat-out-of-scope.md) | Compatibility facade and out-of-scope list | [37](../spec/37-compat-out-of-scope.md) | M4, M6, M7 | P1 | E00, E01, E16, E34, E38 |
| [E38](E38-ai-agent-interface.md) | AI-first agent interface | [38](../spec/38-ai-agent-interface.md) | M1, M2, M4 | P0 | E01, E07, E21 |
| [E39](E39-ai-services-mcp.md) | AI services and MCP server | [39](../spec/39-ai-services-mcp.md) | M3, M6, M7 | P1 | E38, E24, E27, E41 |
| [E40](E40-enhancements.md) | Enhancements beyond parity | [40](../spec/40-enhancements.md) | M2–M7 | P1 | E38, E21, E24, E27 |
| [E41](E41-agent-host-web-app.md) | Agent host, protocol adapters and web app | [41](../spec/41-agent-host-web-app.md) | M3, M6, M7 | P0 | E01, E02, E05, E14, E27, E35, E36, E38, E39, E40 |

## Critical path

E00 → E01/E02 → E04 → E05 → E06 → E07 → E21 + E38 core (M1 round-trip, refs, DeckView, operations) → E08/E09/E10/E11 (each with its AI surface) → E03 + E12 + E14 → E24 + E25 (M2 rendering, vision renders, layout lint) → E27 + E39 tools/MCP + E41 agent host, AG-UI adapter, agent server and web app (M3) → E16/E17, E18, E19, E20 (M4) → E22, E23, E32, E33 (M5) → E30, E31, E34, E39 features, E41 A2A adapter, A2UI surfaces and deck viewer (M6) → E26, E35, E41 load tests and release archive (M7).

AI-first rule: each area epic carries its own AI-surface stories (operations, `DeckView` fields, lint rules). E38 owns the shared engine (refs, envelope, validation pipeline, transactions, history, schemas); area epics plug into it.

Parallel tracks once M0 closes:

- Fonts and Unicode (E12) needs only E04 and the glyph-run types from E03, so it can start early.
- Imaging codecs (E14 codec stories) need only E04 and E03.
- The managed rasterizer (E25) needs only E03.
- The Rust core (E26) starts after the display-list binary encoding (S03 binary story) is frozen.
- Test infrastructure (E36) runs alongside everything.
- The web toolchain and its supply-chain checks (E41 S41.09) need only the CI and dependency-audit tasks of E02. The agent host (E41 S41.01 to S41.05) needs the operation engine of E38 and the tool functions of E39 (S39.01), not the MCP server.
