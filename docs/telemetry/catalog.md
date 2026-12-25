# Telemetry catalog

The spans, metrics and attributes of PowerSharp (NFR-NFR-271). All of them go to one `ActivitySource` and one `Meter`, both named `PowerSharp`: `AddSource("PowerSharp")` and `AddMeter("PowerSharp")` in OpenTelemetry, or an `ActivityListener` and a `MeterListener`. The library writes no logs of its own and sends nothing anywhere. With no listener attached, no span is started and nothing is recorded: a benchmark holds the cost to 0.5% of a load or a render, and to 3% with listeners (`telemetry.load.*`, `telemetry.render.*`).

`PowerSharp.Integration.Tests` compares this page with the instruments that the libraries register and with the names in their source.

Names follow the OpenTelemetry style. PowerSharp's own names start with `powersharp.`; the calls of models and agents use the names of the OpenTelemetry semantic conventions for generative AI (`gen_ai.`), and errors use `error.` and `exception.`.

## Spans

| Span | Started by | Meaning |
|---|---|---|
| `powersharp.load` | `Presentation.Load`, `LoadAsync` | Loading one presentation, with its format and its number of pages |
| `powersharp.save` | `Presentation.Save`, `SaveAsync` | Saving one presentation, with its format and its number of pages |
| `powersharp.decrypt` | loading | Checking the password of an encrypted file and decrypting it; inside the span of the load |
| `powersharp.font.resolve` | text layout | Finding a font for a request that was not asked before |
| `powersharp.render.page` | rendering | Rendering one page to pixels |
| `powersharp.export.page` | exporters | Exporting one page |
| `powersharp.ai.<feature>` | `PowerSharp.Ai` | One AI feature; `<feature>` is its name |
| `chat <model>`, `embeddings <model>` | `PowerSharp.Ai`, agents | One call of a model |
| `invoke_agent powersharp.deck_agent` | agents | One run of the deck agent |
| `execute_tool <tool>` | agents | One tool call of a run |

The span of a load or a save starts when the arguments are checked. An operation that fails has the status `Error`, `error.type` and an `exception` event. Loads inside the library, such as that of the default template, have no span.

## What is never recorded by default

No span, event or metric has text of the document, a password, a path of the computer or a file name. So `powersharp.font.resolve` has no family: the name comes from the document. Messages of diagnostics and exceptions can hold document text, and they are recorded only with `DiagnosticsOptions.IncludeMessagesInTelemetry`.

## Span events

| Event | Meaning | Attributes |
|---|---|---|
| `powersharp.diagnostic` | A diagnostic was delivered | `powersharp.diagnostic.code`, `powersharp.diagnostic.severity`, `powersharp.diagnostic.category`, `powersharp.diagnostic.part`, `powersharp.diagnostic.message` (only when the caller opts in) |
| `exception` | An operation ended with an exception | `exception.type`, `powersharp.diagnostic.code`, `exception.message` and `exception.stacktrace` (only when the caller opts in) |
| `powersharp.cleanup.failure` | A cleanup step failed | `exception.type`, `powersharp.cleanup.step` |
| `powersharp.buffers.leaked` | Pooled buffers were not returned | `powersharp.buffers.count`, `powersharp.buffers.bytes` |

## Metrics

An instrument exists once the library that owns it is used. Only operations that succeed have a duration.

| Instrument | Kind | Unit | Attributes | Recorded | Meaning |
|---|---|---|---|---|---|
| `powersharp.io.bytes_read` | counter | `By` | `powersharp.format` | loading, pictures, media | Bytes read from the files and streams of the caller. The library sets no format, because it reads before it knows it. A source that is copied counts once, and the decrypted copy of an encrypted file counts again |
| `powersharp.io.bytes_written` | counter | `By` | `powersharp.format` | saving, PDF export | Bytes written to destinations and streams |
| `powersharp.blobs.bytes_read` | counter | `By` | `powersharp.blobs.backing` | blob stores | Blob payload bytes handed out |
| `powersharp.blobs.spills` | counter | `{spill}` | | blob stores | Blobs moved from memory to a temporary file |
| `powersharp.cache.hits` | counter | `{hit}` | `powersharp.cache.name` | caches | Cache lookups that found an entry |
| `powersharp.cache.misses` | counter | `{miss}` | `powersharp.cache.name` | caches | Cache lookups that found no entry |
| `powersharp.cache.evictions` | counter | `{eviction}` | `powersharp.cache.name` | glyph cache | Entries removed from a cache |
| `powersharp.render.pages` | counter | `{page}` | `powersharp.render.backend` | rendering | Pages rendered |
| `powersharp.render.native_fallbacks` | counter | `{fallback}` | `powersharp.render.requested_kind`, `powersharp.render.fallback_reason` | rendering | Renders that used the managed backend although the native one was asked for |
| `powersharp.render.fallbacks` | counter | `{fallback}` | `powersharp.render.fallback.capability`, `powersharp.render.fallback.backend` | backends | Features a backend replaced by a fallback |
| `powersharp.export.pages` | counter | `{page}` | `powersharp.format` | PDF export | Pages written by an exporter |
| `powersharp.export.raster_islands` | counter | `{island}` | `powersharp.format` | PDF export | Parts of exported pages drawn as pixels |
| `powersharp.export.fonts_embedded` | counter | `{font}` | `powersharp.format` | PDF export | Fonts embedded in exported documents |
| `powersharp.diagnostics` | counter | `{diagnostic}` | `powersharp.diagnostic.code`, `powersharp.diagnostic.severity` | diagnostics | Diagnostics delivered, and those a cap left out |
| `powersharp.operation.duration` | histogram | `s` | `powersharp.operation`, `powersharp.format` | loading, saving, rendering, exporters, text layout | Duration of load, save, render, export, font and decryption operations; `powersharp.operation` is the name of the span |
| `gen_ai.client.operation.duration` | histogram | `s` | `gen_ai.operation.name`, `gen_ai.provider.name`, `gen_ai.request.model`, `error.type` | AI features, agents | How long an operation with a model took |
| `gen_ai.client.token.usage` | histogram | `{token}` | `gen_ai.operation.name`, `gen_ai.provider.name`, `gen_ai.request.model`, `gen_ai.token.type` | AI features, agents | Tokens a call of the model used |

## Attributes

| Attribute | Unit or values |
|---|---|
| `powersharp.format` | A format token: `pptx`, `pptm`, `ppsx`, `ppsm`, `potx`, `potm`, `pptx_flat_xml`, `ppt`, `pps`, `pot`, `ppt95`, `odp`, `otp`, `fodp`, or that of an exporter such as `pdf` or `png` |
| `powersharp.page_count` | pages |
| `powersharp.page_index` | zero-based index |
| `powersharp.render.backend` | `managed` or `native` |
| `powersharp.render.requested_kind` | `native` or `auto` |
| `powersharp.render.fallback_reason` | `unavailable` or `no_factory` |
| `powersharp.render.fallback.capability` | The name of the missing capability |
| `powersharp.render.fallback.backend` | The name of the backend |
| `powersharp.render.simd_width` | lanes; 0 for the native backend |
| `powersharp.font.family` | A font family name, for hosts and extensions; the library does not set it |
| `powersharp.cache.name` | The name of the cache, for example `glyph` |
| `powersharp.operation` | A span name |
| `powersharp.blobs.backing` | `package_range`, `memory` or `temporary_file` |
| `powersharp.islands` | parts of the page drawn as pixels |
| `powersharp.ai.feature` | The name of an AI feature |
| `powersharp.agent.run.id`, `powersharp.agent.workspace.id` | IDs |
| `powersharp.agent.channel`, `powersharp.agent.run.state` | Short tokens |
| `powersharp.diagnostic.code`, `powersharp.diagnostic.severity`, `powersharp.diagnostic.category` | A code; `info`, `warning` or `error`; a category name |
| `powersharp.diagnostic.part` | The name of a part inside the package, not a path of the computer |
| `powersharp.diagnostic.message`, `exception.message`, `exception.stacktrace` | Text; only when the caller opts in, it can hold document text |
| `powersharp.cleanup.step` | A short token |
| `powersharp.buffers.count`, `powersharp.buffers.bytes` | buffers, bytes |
| `error.type`, `exception.type` | A type name or a cause token |
| `gen_ai.operation.name`, `gen_ai.provider.name`, `gen_ai.request.model`, `gen_ai.response.model` | Tokens and model names |
| `gen_ai.request.seed`, `gen_ai.embeddings.dimension.count` | numbers |
| `gen_ai.output.type`, `gen_ai.response.finish_reasons`, `gen_ai.token.type` | Short tokens |
| `gen_ai.usage.input_tokens`, `gen_ai.usage.output_tokens` | tokens |
| `gen_ai.agent.name`, `gen_ai.agent.version`, `gen_ai.conversation.id` | Name (of the deck agent `powersharp.deck_agent`), version, ID |
| `gen_ai.tool.name`, `gen_ai.tool.type`, `gen_ai.tool.call.id` | Name, type, ID |
| `gen_ai.system_instructions`, `gen_ai.input.messages`, `gen_ai.output.messages`, `gen_ai.tool.call.arguments`, `gen_ai.tool.call.result` | Content; only when the host opts in |
