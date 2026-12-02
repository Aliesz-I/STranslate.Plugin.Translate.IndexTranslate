<div align="center">

<img src="STranslate.Plugin.Translate.IndexTranslate/icon.png" alt="Index-Translate" width="72" height="72" />

# STranslate.Plugin.Translate.IndexTranslate

**Index-Translate** translation plugin for [STranslate](https://github.com/STranslate/STranslate)

[![CI](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/actions/workflows/ci.yml/badge.svg)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

[简体中文](./README.md) | English

</div>

Powered by Bilibili's open-source multilingual translation models [Index-Translate](https://index-translate.bilibili.com/site/home.html) ([GitHub](https://github.com/bilibili/Index-Translate)). Works out of the box with the free official public API without an API key, and supports self-hosted deployments (`vLLM`, `SGLang`, `llama.cpp`) or any OpenAI-compatible gateway.

## Screenshots

### Translation

<p align="center">
  <img src="docs/assets/translate-demo.png" alt="Translation" width="520" />
</p>

### Settings

<p align="center">
  <img src="docs/assets/settings.png" alt="Settings" width="760" />
</p>

## Features

- Streaming SSE output with thinking mode disabled by default and automatic cross-chunk `<think>` tag stripping
- Keyless access to the free official public endpoint (omits `Authorization` header when API Key is blank)
- Built-in support for all three text model families (general, long-document, dubbing syllable control), plus one-click `/v1/models` fetching that automatically excludes audio-only `Index-Echo-*` models
- Four built-in Chinese prompt templates (`标准翻译`, `保留格式`, `热梗口语`, `长文连贯`) aligned with Index-Translate instruction formatting, fully editable
- Collapsible glossary: injected only when matched in the source text; leaving the target blank (or identical to source) locks the term untranslated; supports JSON import/export
- Conditional **Target Syllables** option shown automatically when an `Index-Homura-*` model is selected
- Automatic retry on transient network errors, timeouts, HTTP 429, and 5xx responses; clear green/red validation status with redacted error details
- UI languages: Simplified Chinese (`zh-cn`) and English (`en`)

## Installation

1. Download the latest `STranslate.Plugin.Translate.IndexTranslate.spkg` from [Releases](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/releases)
2. Open STranslate, go to **Settings > Plugins**, and import or drag the `.spkg` file
3. Add **Index-Translate** under **Translation Services**
4. For the official public API, leave API Key empty and click **Validate** to verify connectivity

## Configuration

### Built-in Models

| Model | Focus | Best For |
| :--- | :--- | :--- |
| `Index-Translate-35B-A3B` (default) | General flagship | Everyday selection, paragraphs, slang, and colloquial expressions |
| `Index-Translate-9B` / `2B` | General lightweight | Lower latency or lightweight local deployments |
| `Index-Nailong-9B` / `2B` | Long documents (256K) | Chapters and long articles with consistent terminology |
| `Index-Homura-9B` / `2B` | Syllable control | Controlling output syllable count for dubbing lip-sync |

### API URL

The resolved request URL is previewed beneath the input field:

| Input | Resolved Request URL |
| :--- | :--- |
| *(blank)* | `https://index-translate.bilibili.com/v1/chat/completions` |
| `https://index-translate.bilibili.com/v1` | `https://index-translate.bilibili.com/v1/chat/completions` |
| `http://127.0.0.1:8000` | `http://127.0.0.1:8000/v1/chat/completions` |
| `http://127.0.0.1:8000/v1/chat/completions` | Used as-is |
| `https://example.com/custom/chat#` | `https://example.com/custom/chat` (trailing `#` disables completion) |

> **Fetch Models** queries the sibling `/models` endpoint (e.g. `.../v1/models`).

### Model Parameters

| Parameter | Default | Description |
| :--- | :--- | :--- |
| Thinking Mode | Off | Sends `chat_template_kwargs.enable_thinking = false` when off; strips `<think>` blocks automatically when on |
| Temperature | `0.0` | Range `0.0–2.0`; lower values yield more deterministic translations (`0.0` recommended) |
| Max Tokens | Off | Omitted by default (server-decided); keep off when translating long documents |
| Target Syllables | Off (`15`) | Shown only for `Index-Homura-*` models, range `1–500` |

### Glossary

Collapsed and disabled by default. When enabled, only terms matched in the current source text are injected into the request. Leaving `TargetText` empty (or identical to `SourceText`) instructs the model to keep the original term untranslated.

Both JSON formats are supported on import:

```json
[
  { "SourceText": "碳纤维", "TargetText": "carbon fiber" },
  { "SourceText": "STranslate", "TargetText": "" }
]
```

Or a flat key-value object:

```json
{
  "碳纤维": "carbon fiber",
  "STranslate": ""
}
```

### Prompt Placeholders

Templates can be customized via **Prompt > Edit** using:

| Placeholder | Meaning |
| :--- | :--- |
| `$source` | Source language (smoothed automatically when set to Auto) |
| `$target` | Target language |
| `$content` | Text to translate |

## FAQ

- **HTTP 429 or occasional timeout**: The free public endpoint enforces rate limits. Transient failures are retried automatically; for heavy usage, consider waiting briefly or pointing to a self-hosted instance.
- **Why are `Index-Echo-*` models not listed**: `Index-Echo` models are speech-to-text / speech-to-speech models rather than text translation models and are filtered out automatically.
- **Using a self-hosted deployment**: Point **API URL** to your local OpenAI-compatible server (e.g. `http://127.0.0.1:8000/v1`), fill in **API Key** if required, then click **Fetch Models** and **Validate**.

## Build & Test from Source

Requires Windows and [.NET 10 SDK](https://dotnet.microsoft.com/download):

```powershell
# Build Release and package .spkg
dotnet build STranslate.Plugin.Translate.IndexTranslate.sln -c Release

# Run unit tests
dotnet test STranslate.Plugin.Translate.IndexTranslate.sln -c Release --no-build
```

The built package is written to:

```text
.artifacts/plugins/STranslate.Plugin.Translate.IndexTranslate.spkg
```

## Contributing & Changelog

- Workflow, commit conventions, and release checklist: [CONTRIBUTING.md](CONTRIBUTING.md)
- Version history: [CHANGELOG.md](CHANGELOG.md)

## Links

- [STranslate](https://github.com/STranslate/STranslate)
- [Index-Translate Website](https://index-translate.bilibili.com/site/home.html)
- [bilibili/Index-Translate](https://github.com/bilibili/Index-Translate)

## License

[MIT](LICENSE)
