# Jarvis Cloud Router Module (`modules/cloud-router`)

Standalone, dual-engine cloud LLM routing microservice for **Jarvis-Automation-Fabric** and any headless/agentic consumer.

## Dual Engines Included

1. **Built-in Cloud Router (`builtin-router/CloudRouterProxy.cs` -> `:11437`)**
   - Zero-dependency `.NET 4.0` C# router supporting custom `/route/<slug>` endpoints (`chat`, `coding`, `embeddings`, `rerank`, `tts`, `transcription`, `video`, `fusion`, and custom slugs).
   - Inbound protocol surfaces: OpenAI `/v1/chat/completions`, OpenAI Responses `/v1/responses`, Anthropic `/v1/messages`, Native Gemini `/v1beta/models/*`, minimal Ollama `/api/*`, and multipart/JSON `/v1/audio/transcriptions`.
   - Resilience: Concurrency-429 micro-cooldown, provider-wide infra circuit breaker, dead-model auto-retirement, intra-attempt `400/422` parameter self-healing, fidelity-gated RTK compaction, loop deadlock guard, and deterministic response cache.

2. **FreeLLMAPI Gateway (`freellmapi/` -> `:3001`)**
   - Node/TypeScript multi-provider gateway with SQLite WAL tracking (`freeapi.db`), sliding-window RPM/TPM/RPD quotas, early SSE keepalives, response caching, and built-in Streamable HTTP MCP (`POST /mcp`).

## Quick Commands
- `SETUP.bat` — Compiles `bin/cloud-router.exe` & `bin/router-mcp.exe`, builds FreeLLMAPI, and seeds SQLite keys/models from `config/cloud_tiers.json`.
- `START.bat` — Starts both Built-in Router (`:11437`) and FreeLLMAPI (`:3001`).
- `CLOUD_CONFIG.bat` — Opens the live monochrome dashboard (`http://127.0.0.1:11437/`).
- `CHECK.bat` — Audits binaries and live daemon status.
- `STOP.bat` — Cleanly stops both router daemons.
- `MCP_SERVER.bat` — Stdio MCP server (`bin/router-mcp.exe`) exposing `router_status`, `route_chat`, `route_coding`, `route_embeddings`, `route_rerank`, `route_audio`, `route_fusion`, `route_invoke`, and `freellmapi_mcp` with `router: "builtin" | "freellmapi" | "auto"`.
