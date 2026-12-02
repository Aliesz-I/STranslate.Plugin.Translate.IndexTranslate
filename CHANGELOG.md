# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0] - 2026-12-02

### Added
- Initial release of `STranslate.Plugin.Translate.IndexTranslate` built on `STranslate.Plugin` 1.0.15 (`net10.0-windows`).
- Keyless access to the official free Index-Translate public API (`https://index-translate.bilibili.com/v1`), with custom endpoint and optional API Key support for self-hosted deployments (`vLLM`, `SGLang`, `llama.cpp`, etc.).
- Support for all three text model families (`Index-Translate`, `Index-Nailong`, `Index-Homura`), plus one-click `/v1/models` fetching that automatically excludes audio-only `Index-Echo-*` models.
- Four built-in Chinese prompt templates (`标准翻译`, `保留格式`, `热梗口语`, `长文连贯`) aligned with Index-Translate instruction formatting and natural `Auto` source language smoothing.
- Collapsible Model Parameters card: Thinking mode toggle (off by default via `chat_template_kwargs.enable_thinking = false`), Temperature slider (default `0.0`), optional Max Tokens, and conditional Target Syllables control shown only for `Index-Homura-*` models.
- Collapsible Glossary card with add/delete/clear and JSON import/export (supports both array and key-value formats), hit-only injection, and span-lock (empty or identical target keeps source term untranslated).
- Streaming SSE parser with cross-chunk `<think>...</think>` filtering, transient error retry, `finish_reason` handling (`length` / `content_filter`), API key redaction, and green/red validation status feedback.
- Bilingual UI localization (`zh-cn` and `en`).

[Unreleased]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/releases/tag/v1.0.0
