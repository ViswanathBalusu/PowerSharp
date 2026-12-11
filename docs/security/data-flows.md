# PowerSharp data-flow diagrams

Status: **Draft, pending owner review** · Task: `docs/security/data-flows.md` ([T35.11.01](../backlog/E35-nfr-performance.md#t351101--threat-model-document)) · Companion: [threat-model.md](threat-model.md) · Requirements: [FR-NFR-110](../spec/35-nfr-performance.md#46-threat-model-process) · Last updated: 2026-12-11

These diagrams support the STRIDE tables of [threat-model.md](threat-model.md). Each diagram is a Mermaid flowchart. A dashed rectangle (subgraph) is a **trust boundary region**: everything inside shares one trust level, and an edge that leaves a subgraph crosses a trust boundary. Boundary identifiers (TB1–TB10) are defined in [35 §8.1](../spec/35-nfr-performance.md#81-threat-model-summary) and in section 3 of the threat model; TB9 and TB10 are proposed additions (gap G-20).

## Notation

- Rectangle: a process or component. Cylinder: a store. Parallelogram: external data. Rounded box: an external actor.
- Edge labels name the data. Labels starting with `TBn` name the boundary the edge crosses.
- Component IDs in brackets (for example `C01`) point to the STRIDE table in the threat model.
- Library code never opens a network connection (rule R1). Where an edge reaches the network, a host-supplied callback, a host application or a tool outside the library makes the request.

| Diagram | Subject | Boundaries | Threat-model components |
|---|---|---|---|
| DF-0 | System context | TB1–TB10 | all |
| DF-1 | Load and save pipeline | TB1, TB4, TB9 | [C01](threat-model.md#c01--zip-and-opc-package-layer), [C02](threat-model.md#c02--xml-parsing-stack), [C03](threat-model.md#c03--cfb-ppt-binary-ole-and-vba-structures), [C04](threat-model.md#c04--odf-and-odp-reader), [C05](threat-model.md#c05--images-metafiles-svg-and-media), [C06](threat-model.md#c06--fonts-and-text-shaping), [C07](threat-model.md#c07--pdf-html-markdown-and-workbook-import), [C10](threat-model.md#c10--resource-resolution-and-host-callbacks), [C11](threat-model.md#c11--source-access-blob-store-temporary-files-and-file-output) |
| DF-2 | Encrypted load, signatures and provenance | TB1, TB4 | [C08](threat-model.md#c08--cryptography-protection-signatures-and-labels), [C09](threat-model.md#c09--provenance-inspection-and-sanitization) |
| DF-3 | Render and export, native boundary | TB3, TB9 | [C13](threat-model.md#c13--rendering-and-scene-construction-managed), [C14](threat-model.md#c14--native-rust-core-and-the-pinvoke-boundary), [C15](threat-model.md#c15--exporters-pdf-xps-svg-emf-html-markdown-xaml-images) |
| DF-4 | AI services and agent loop | TB2, TB4, TB10 | [C12](threat-model.md#c12--operations-engine-and-agent-interface), [C16](threat-model.md#c16--ai-services-powersharpai-prompts-tool-calls-and-model-output) |
| DF-5 | MCP server | TB5, TB2, TB9 | [C17](threat-model.md#c17--mcp-server-and-powersharp-mcp-tool) |
| DF-6 | Agent server (AG-UI, REST, A2A, MCP door) | TB7, TB2, TB9, TB10 | [C18](threat-model.md#c18--agent-host-ag-ui-and-a2a-doors-agent-server) |
| DF-7 | Web app and MCP Apps viewer | TB7, TB8 | [C19](threat-model.md#c19--svelte-web-app-and-mcp-apps-viewer) |
| DF-8 | Command-line interface | TB1, TB9 | [C20](threat-model.md#c20--cli-and-conversion) |
| DF-9 | Build, release and supply chain | TB6, TB8 | [C21](threat-model.md#c21--build-release-and-supply-chain) |

## DF-0 System context

```mermaid
flowchart TB
  subgraph UNTRUSTED["Untrusted input (A1, A2, A3, A5)"]
    DOC[/"Document files and uploads<br/>PPTX, PPT, ODP, PDF, HTML, Markdown, images, fonts"/]
    NETC(["Network clients<br/>browsers, A2A agents, MCP clients"])
    DECKTXT[/"Deck text, notes, alt text<br/>(may contain injected instructions)"/]
  end

  subgraph HOSTPROC["Host process (managed, trusted code)"]
    subgraph LIB["PowerSharp library L0 to L6"]
      READ["Readers and importers<br/>(C01 to C07)"]
      MODEL["Deck model and<br/>operations engine (C12)"]
      REND["Rendering and exporters<br/>(C13, C15)"]
      SEC["Crypto, signatures, labels<br/>(C08, C09)"]
    end
    AIS["AI services (C16)"]
    HOSTCB["Host callbacks (TB4)<br/>resolvers, font providers,<br/>approval, secrets, chat client"]
  end

  subgraph NATIVEB["Native boundary (TB3)"]
    RUST["Rust core<br/>(C14), optional"]
  end

  subgraph SERVERS["Network-facing hosts (TB5, TB7)"]
    MCP["MCP server (C17)"]
    AGENT["Agent server<br/>AG-UI, REST, A2A (C18)"]
    WEBAPP["Svelte web app (C19)<br/>runs in the browser"]
  end

  subgraph OSB["File system and OS (TB9, proposed)"]
    FS[("Files, temp dir,<br/>data root, output dirs")]
  end

  subgraph EGRESS["Outbound egress (TB10, proposed)"]
    LLM(["Model provider endpoint"])
    EXTRES(["External resources<br/>fetched by host resolvers"])
  end

  subgraph SUPPLY["Build and release (TB6, TB8)"]
    CI["CI, release workflows,<br/>NuGet, Cargo, npm"]
  end

  DOC -- "TB1 bytes" --> READ
  READ --> MODEL
  DECKTXT -.-> MODEL
  MODEL --> REND
  MODEL --> SEC
  REND -- "TB3 display list" --> RUST
  RUST -- "TB3 pixels, status" --> REND
  READ -- "TB4 resource requests" --> HOSTCB
  HOSTCB -- "TB10 requests" --> EXTRES
  MODEL --> AIS
  AIS -- "TB10 prompts" --> LLM
  LLM -- "TB2 model output" --> AIS
  NETC -- "TB5 / TB7 requests" --> MCP
  NETC -- "TB7 requests" --> AGENT
  WEBAPP -- "TB7 bearer requests" --> AGENT
  MCP --> MODEL
  AGENT --> MODEL
  AGENT --> AIS
  READ -- "TB9 reads" --> FS
  REND -- "TB9 writes" --> FS
  CI -- "TB6 signed packages, SBOM" --> HOSTPROC
```

## DF-1 Load and save pipeline

Loading never requests an external resource. External targets are recorded and listed (`GetExternalResources`); a fetch happens only when content is needed and only through the resolution service.

```mermaid
flowchart LR
  subgraph B1["Untrusted bytes (TB1)"]
    SRC[/"Source stream or path<br/>file, upload, spooled stream"/]
  end

  subgraph B9["File system (TB9)"]
    FSR[("Input files, spool files")]
    FSW[("Output files")]
  end

  subgraph LIBR["Library parsing region (limits R3 apply to every box)"]
    SNIFF["Format detector<br/>and source guard (C11)"]
    ZIP["ZIP pre-scan, overlap and<br/>ratio checks (C01)"]
    CFB["CFB, PPT records,<br/>OLE, VBA (C03)"]
    OPC["OPC parts, relationships,<br/>content types (C01)"]
    XML["Hardened XML reader,<br/>MCE reader (C02)"]
    ODF["ODF reader (C04)"]
    IMG["Image, metafile, SVG,<br/>media decoders (C05)"]
    FNT["Font parsers (C06)"]
    IMP["PDF, HTML, Markdown,<br/>workbook importers (C07)"]
    MDL["Deck model<br/>unknown content preserved"]
    SAVE["Writers and atomic save<br/>(C11)"]
  end

  subgraph B4["Host callbacks (TB4, data is untrusted)"]
    RES["IResourceResolver<br/>default DenyAll (C10)"]
    FP["Font provider"]
  end

  subgraph B10["External world (TB10)"]
    EXT(["Remote hosts, UNC shares,<br/>files outside roots"])
  end

  SRC --> SNIFF
  FSR --> SRC
  SNIFF --> ZIP
  SNIFF --> CFB
  SNIFF --> IMP
  ZIP --> OPC
  OPC --> XML
  OPC --> ODF
  OPC --> IMG
  OPC --> FNT
  CFB --> MDL
  XML --> MDL
  ODF --> MDL
  IMG --> MDL
  FNT --> MDL
  IMP --> MDL
  MDL -. "external targets recorded,<br/>never dereferenced (FR-PKG-155)" .-> RES
  RES -- "TB4 scheme deny-list, roots,<br/>size and time limits" --> EXT
  FP -- "TB4 font bytes" --> FNT
  MDL --> SAVE
  SAVE -- "temp file, then move on success" --> FSW
```

## DF-2 Encrypted load, signatures and provenance

```mermaid
flowchart LR
  subgraph B1["Untrusted bytes (TB1)"]
    ENC[/"Encrypted package<br/>EncryptionInfo, EncryptedPackage"/]
    SIGP[/"Signature parts,<br/>labels, C2PA manifests"/]
  end

  subgraph B4["Host callbacks (TB4)"]
    PW["ISecretProvider<br/>passwords and key references"]
    STORE["Certificate stores, trust policy,<br/>timestamp client"]
  end

  subgraph SECR["Security region (C08, C09)"]
    LIM["Limit checks<br/>spin count, sizes (FR-SEC-230)"]
    KDF["Key derivation,<br/>pinned SecretValue (IR-SEC-002)"]
    HMAC["HMAC over ciphertext,<br/>fixed-time compare"]
    DEC["Streaming decrypt<br/>into blob store"]
    VER["Signature verification<br/>no XSLT, XPath, external refs"]
    C2["C2PA verification<br/>bounded boxes and CBOR"]
    SAN["Inspection and sanitization"]
  end

  subgraph MOD["Library parsing region (DF-1)"]
    RD["Format reader"]
  end

  subgraph B9["File system (TB9)"]
    SPILL[("Owner-only spill files<br/>deleted on dispose")]
  end

  ENC --> LIM --> KDF
  PW -- "TB4 password by reference" --> KDF
  KDF --> HMAC
  HMAC -- "valid only" --> DEC
  DEC -. "policy allows spill" .-> SPILL
  DEC --> RD
  SIGP --> VER
  STORE -- "TB4 chains, no network I/O" --> VER
  VER -- "valid, untrusted, or invalid<br/>(never shown as trusted)" --> RD
  SIGP --> C2
  RD --> SAN
```

## DF-3 Render and export, native boundary

```mermaid
flowchart LR
  subgraph MODR["Managed region (trusted, validated model)"]
    MDL["Deck model"]
    SCENE["Layout and display-list builder<br/>(C13)"]
    MBACK["Managed raster backend"]
    EXP["Exporters<br/>PDF, XPS, SVG, EMF, HTML, images (C15)"]
    TPL["SafeTemplateEngine<br/>closed language, escaping"]
    OUT["IExportOutput<br/>rejects rooted, .., colon, NUL"]
  end

  subgraph TB3["Native boundary TB3 (C ABI)"]
    LOAD["NativeLibraryLoader<br/>probe order, ABI check"]
    CB["Callbacks UnmanagedCallersOnly<br/>catch all exceptions"]
    RUST["Rust core ps-*<br/>validates pointers, lengths, handles"]
  end

  subgraph B4["Host callbacks (TB4)"]
    OR["IExportOutputResolver"]
    SR["IExportSecretResolver"]
  end

  subgraph B9["File system (TB9)"]
    DIR[("Output directory<br/>or stream")]
  end

  MDL --> SCENE
  SCENE --> MBACK
  SCENE -- "display-list bytes<br/>TB3, treated as untrusted" --> RUST
  LOAD --> RUST
  RUST -- "pixels, status codes" --> MBACK
  RUST -. "resource and font requests" .-> CB
  CB --> SCENE
  MBACK --> EXP
  MDL --> EXP
  TPL --> EXP
  SR -- "passwords, signing keys<br/>by reference only" --> EXP
  EXP --> OUT
  OR --> OUT
  OUT -- "temp name, then move" --> DIR
```

## DF-4 AI services and agent loop

Document content reaches a model only as delimited data. A model changes a deck only through validated operations, applied by host code. Approval decisions are made by host code from a dry run, never from model output.

```mermaid
flowchart TB
  subgraph UNTR["Untrusted content (A1, A2)"]
    DECK[/"Slide text, notes, alt text,<br/>comments, metadata, OLE labels,<br/>uploads, images"/]
  end

  subgraph TRUSTED["Host code (trusted)"]
    VIEW["DeckView and prompt builder<br/>delimited data blocks, escaping<br/>(FR-AIX-014, SAF1)"]
    LOOP["Agent loop and budget<br/>(SAF6)"]
    TOOLS["Tool set: operations only<br/>no file, network or code tools<br/>(SAF2)"]
    VAL["Operation validator<br/>whole-batch, atomic, IfMatchVersion"]
    APPR["Approval policy<br/>dry run, impact, digest binding"]
    ENG["Operations engine<br/>deck model (C12)"]
    RED["Optional redactor (SAF4)"]
  end

  subgraph TB4["Host callbacks (TB4)"]
    CHAT["IChatClient"]
    HAP["IApprovalHandler<br/>or client elicitation"]
  end

  subgraph TB10["Outbound egress (TB10, proposed)"]
    LLM(["Model provider"])
  end

  PERSON(["Person"])

  DECK --> VIEW
  VIEW --> RED
  RED -- "prompt: static prefix, then data blocks" --> CHAT
  CHAT -- "TB10 request" --> LLM
  LLM -- "TB2 text and tool calls<br/>untrusted" --> CHAT
  CHAT --> LOOP
  LOOP --> TOOLS
  TOOLS -- "TB2 operation batch" --> VAL
  VAL --> APPR
  APPR -- "destructive or high impact" --> HAP
  HAP --> PERSON
  PERSON -- "structured response" --> HAP
  HAP --> APPR
  APPR -- "approved or low impact" --> ENG
  ENG -- "results, DeckView patches" --> VIEW
```

## DF-5 MCP server

```mermaid
flowchart LR
  subgraph CLIENTS["MCP clients"]
    STDIOC(["Local client<br/>spawns stdio process"])
    HTTPC(["HTTP client<br/>browser page, tool, agent"])
  end

  subgraph TB5["MCP transports (TB5)"]
    STDIO["stdio transport<br/>stdout is protocol only"]
    HTTP["Streamable HTTP<br/>POST only, loopback default<br/>Origin check, headers match body"]
    AUTH["OAuth 2.1 resource server<br/>JWT, audience, scopes (FR-AIS-123)"]
  end

  subgraph SRV["MCP server process (trusted code)"]
    DISP["Dispatcher, schemas,<br/>isError results"]
    LIMITS["Limits: decks, file size,<br/>pixels, timeout, Untrusted preset"]
    SESS["Per-principal decks<br/>128-bit handles"]
    ELIC["Elicitation or IApprovalHandler<br/>requestState HMAC"]
    SBX["Path sandbox --allow-root<br/>canonicalize, links resolved"]
    ENG["Library and operations engine"]
  end

  subgraph TB9["File system (TB9)"]
    ROOT[("Files under allow-roots")]
  end

  STDIOC --> STDIO
  HTTPC -- "TB5 requests, no cookies" --> HTTP
  HTTP --> AUTH
  AUTH --> DISP
  STDIO --> DISP
  DISP --> LIMITS --> SESS
  SESS --> ELIC
  ELIC --> ENG
  DISP -- "paths from tool arguments" --> SBX
  SBX -- "TB9 open, save, export" --> ROOT
  ROOT -- "TB1 document bytes" --> ENG
```

## DF-6 Agent server (AG-UI, REST, A2A, MCP door)

```mermaid
flowchart TB
  subgraph CLIENTS["Clients (untrusted until authenticated)"]
    BROWSER(["Web app in browser"])
    A2AC(["A2A agent client"])
    MCPC(["MCP client"])
    ATT(["Hostile page (A5)"])
  end

  subgraph TB7["Agent server HTTP surface (TB7)"]
    EDGE["Request filters<br/>Origin and Host allow-lists, no cookies,<br/>body and rate limits, JSON depth limits"]
    AUTHN["Authentication<br/>bearer JWT or loopback token<br/>scopes, principal"]
    DOORS["Doors: /agui, /api/v1, A2A, MCP<br/>strict parsers, bounded queues"]
  end

  subgraph HOST["Agent host (trusted code)"]
    PRIN["Principal scoping<br/>same error for missing and foreign IDs"]
    RUN["Run engine: server-owned thread and state,<br/>run budget, tool set, interactions"]
    INT["Interaction store<br/>single-use, digest-bound, structured"]
    UP["Upload handling<br/>content typing, size and count limits"]
    LIB["Library with Untrusted preset (proposed)"]
  end

  subgraph STORES["Stores (TB9)"]
    FSS[("File-system stores<br/>decks, threads, uploads, artifacts<br/>atomic writes, data-root lock")]
  end

  subgraph TB10["Outbound egress (TB10, proposed)"]
    CHATC["Chat client factory<br/>built-in OpenAI-compatible client"]
    LLM(["Model provider"])
    IDP(["Identity provider (JWKS)"])
  end

  BROWSER -- "TB7 bearer requests, SSE" --> EDGE
  A2AC -- "TB7" --> EDGE
  MCPC -- "TB7" --> EDGE
  ATT -. "blocked: Origin, Host, no ambient credentials" .-> EDGE
  EDGE --> AUTHN
  AUTHN -- "keys" --> IDP
  AUTHN --> DOORS
  DOORS --> PRIN
  PRIN --> RUN
  PRIN --> UP
  RUN --> INT
  RUN --> LIB
  UP -- "TB1 uploaded bytes" --> LIB
  RUN -- "prompts, delimited data" --> CHATC
  CHATC -- "TB10" --> LLM
  LLM -- "TB2 output" --> RUN
  RUN --> FSS
  UP --> FSS
```

## DF-7 Web app and MCP Apps viewer

```mermaid
flowchart LR
  subgraph BROWSERB["Browser origin of the web app (strict CSP, no inline code)"]
    subgraph FIRST["First-party code"]
      STORE["State store<br/>server snapshots and patches only"]
      MD["Markdown renderer<br/>DOM nodes, never innerHTML"]
      CANVAS["Canvas: raster images<br/>and plain text only"]
      AUTHC["Auth: OIDC code flow with PKCE,<br/>tokens in memory, or loopback token<br/>from URL fragment"]
      INTC["Interaction components<br/>host-built summaries"]
    end
    subgraph TB8["Third-party npm code (TB8)"]
      AGUI["@ag-ui/client behind AgentTransport"]
      A2UI["@a2ui renderers"]
      SVELTE["Svelte runtime"]
    end
  end

  subgraph TB7["Agent server (TB7)"]
    API["REST, AG-UI stream, event stream,<br/>images and artifacts"]
  end

  subgraph VIEWER["MCP Apps viewer sandbox (iframe of an MCP host)"]
    VW["Single-file viewer<br/>no external domains, text nodes only,<br/>read-only tools"]
  end

  subgraph MCPH["MCP host application"]
    MH["Relays tools/call and resources/read"]
  end

  AUTHC -- "bearer header" --> API
  STORE -- "TB7 requests with version guard" --> API
  API -- "events, blob images" --> STORE
  AGUI --> STORE
  STORE --> MD
  STORE --> CANVAS
  STORE --> INTC
  A2UI --> INTC
  SVELTE -.-> INTC
  VW -- "postMessage JSON-RPC" --> MH
  MH -- "tool results (untrusted)" --> VW
```

## DF-8 Command-line interface

```mermaid
flowchart LR
  subgraph USERB["User context (trusted operator)"]
    ARGS["Arguments, options file,<br/>environment, stdin"]
  end

  subgraph TB9["File system (TB9)"]
    IN[("Input files and directories<br/>(may be hostile)")]
    OUTD[("Output directory")]
  end

  subgraph CLI["CLI process (trusted code)"]
    PARSE["Option parser<br/>passwords only from env or stdin"]
    BATCH["Batch driver<br/>--recursive, --parallel"]
    NAMER["Output namer<br/>NamePattern tokens, name checks"]
    LIBX["Library with chapter 05 limits,<br/>no network, no macros"]
  end

  ARGS --> PARSE
  PARSE --> BATCH
  IN -- "TB1 document bytes" --> BATCH
  BATCH --> LIBX
  LIBX --> NAMER
  NAMER -- "reject separators, .., roots, reserved names<br/>no overwrite unless --overwrite<br/>temp name then move" --> OUTD
```

## DF-9 Build, release and supply chain

```mermaid
flowchart LR
  subgraph SRCB["Source (reviewed)"]
    REPO["Repository<br/>central versions, lock files"]
  end

  subgraph TB6["Build and release pipeline (TB6)"]
    CIW["CI workflows<br/>least-privilege permissions,<br/>actions pinned by SHA"]
    AUD["Audits: allow-list, cargo-deny,<br/>vulnerability gate, npm policy"]
    BUILD["Locked, reproducible builds<br/>managed, native per RID, web"]
    SBOM["SBOM, provenance attestations"]
    SIGN["Signing (D-005)"]
    PUB["Publish with short-lived OIDC credentials"]
  end

  subgraph TB8["Third-party dependencies (TB8)"]
    NUGET(["nuget.org (single source)"])
    CRATES(["crates.io"])
    NPM(["registry.npmjs.org"])
    TOOLS(["Toolchains and CI tools<br/>Rust, Node.js, Playwright, scanners"])
  end

  subgraph REL["Published artifacts"]
    PKG[/"NuGet packages, native binaries,<br/>web bundle, MCP viewer file"/]
  end

  subgraph CONS["Consumers"]
    USER(["Applications and hosts"])
  end

  NUGET -- "TB6 allow-listed packages" --> AUD
  CRATES -- "TB6 audited crates" --> AUD
  NPM -- "TB6 allow-listed closure" --> AUD
  TOOLS -- "TB6 pinned versions" --> CIW
  REPO --> CIW
  CIW --> AUD --> BUILD --> SBOM --> SIGN --> PUB --> PKG
  PKG -- "verify signature, provenance, SBOM" --> USER
```

## Reading the diagrams with the threat model

- DF-1 explains why the library is safe to run on hostile files: every parser sits inside the limits region, external targets leave it only through the resolver, and writers produce files only through temporary names. Rows C01 to C07, C10 and C11 detail it.
- DF-4 to DF-6 contain the main network-facing surface. The edges labelled TB2 are the ones where untrusted data (model output or client input) meets the operations engine; rows C12, C16, C17 and C18 detail the controls.
- The dashed edge from the hostile page in DF-6 is the CSRF and DNS-rebinding path: it is blocked by Origin and Host allow-lists and by the absence of ambient credentials (rows C18.2 and C19.2).
- Gaps found while drawing the diagrams are in section 9 of the threat model: G-01 and G-02 (default limits on the TB1 edges), G-03 to G-05 (TB5 authentication, roots and approvals), G-06 (outbound links as an exfiltration path in DF-4), G-08 and G-09 (TB3), G-10 (TB10 response size) and G-11 (TB9 data root).

## Review log

| Date | Reviewer | Scope | Status | Notes |
|---|---|---|---|---|
| 2026-12-11 | claude (draft) | DF-0 to DF-9 | Draft, pending owner review | Mermaid syntax checked by hand only; render check pending |
