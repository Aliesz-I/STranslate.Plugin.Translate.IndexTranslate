# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.2] - 2026-12-15

### 修复 / Fixed
- 分离长度截断警告与译文输出：触发 `finish_reason=length` 时不再将 `[输出已达到最大长度限制...]` 拼接到译文正文末尾，改为通过 STranslate 内置 `Snackbar` 弹出警告提示，避免污染复制、回译与语音朗读内容。
- 补充 `Main.TranslateAsync` 端到端单元测试，覆盖长度截断警告分离与流提前中断自动重试链路。

---

- Separate length-truncation warnings from translated text: when `finish_reason=length` occurs, display the warning via STranslate's built-in `Snackbar` instead of appending `[...]` to `result.Text`, preventing warning text from polluting copy, back-translation, and TTS output.
- Add end-to-end `Main.TranslateAsync` unit tests covering clean output on length truncation and automatic retry on premature stream cutoffs.

## [1.0.1] - 2026-12-11

### 修复 / Fixed
- 校验 SSE 流式响应是否正常结束（`data: [DONE]` 或合法的 `finish_reason`），防止半路断流时把截断译文当成成功返回；断流时自动触发瞬时故障重试，重试失败后给出明确的双语错误提示。
- 不再静默跳过损坏或被截断的 SSE JSON 数据帧，改按可重试流错误处理，并将流中途 `IOException` 断连纳入瞬时故障重试。
- 即使已流式输出部分译文，触发 `finish_reason=content_filter` 或其他异常终止原因时也不再忽略并明确报错；因 `finish_reason=length` 或思考标签未闭合导致无正文输出时给出更准确的提示。
- 将 `ThinkTagFilter` 收紧为仅剥离正文开始前的前导 `<think>...</think>` 思考块（仅在开启思考模式时兼容孤立 `</think>`），避免误吞译文正文中本身包含的 `<think>` / `</think>` 字面量。

---

- Validate SSE stream completion (`data: [DONE]` or a valid `finish_reason`) so premature stream cutoffs no longer return truncated translations as successful; incomplete streams now trigger transient retry and surface a localized error if retries fail.
- Treat malformed or truncated SSE JSON frames as retryable stream errors instead of silently skipping them, and classify mid-stream `IOException` resets as transient failures.
- Handle `finish_reason=content_filter` and other unexpected abnormal finish reasons even after partial text has been streamed, and provide a dedicated error when `finish_reason=length` or an unclosed thinking block leaves no visible translation.
- Restrict `ThinkTagFilter` to leading `<think>...</think>` blocks before visible output begins (and gate stray `</think>` stripping on thinking mode) so literal `<think>` / `</think>` tags in translated content are preserved intact.

## [1.0.0] - 2026-12-02

### 新增 / Added
- 首次发布 `STranslate.Plugin.Translate.IndexTranslate`（基于 `STranslate.Plugin` 1.0.15，`net10.0-windows`）。
- 默认免 API Key 直连官方免费 Index-Translate 公网接口（`https://index-translate.bilibili.com/v1`），同时支持自定义接口地址与可选 API Key 接入本地自托管部署（`vLLM`、`SGLang`、`llama.cpp` 等）。
- 内置三大文本模型系列（`Index-Translate`、`Index-Nailong`、`Index-Homura`），支持一键拉取 `/v1/models` 并自动过滤纯语音 `Index-Echo-*` 模型。
- 预置 4 套贴合官方指令格式的中文提示词模板（`标准翻译`、`保留格式`、`热梗口语`、`长文连贯`），并对源语言为「自动」的模板语句做自然平滑处理。
- 可折叠模型参数面板：思考模式开关（默认通过 `chat_template_kwargs.enable_thinking = false` 关闭）、温度滑块（默认 `0.0`）、可选 Max Tokens，以及仅在选中 `Index-Homura-*` 模型时显示的目标音节数控制。
- 可折叠术语表面板：支持增删清空与 JSON 导入导出（兼容数组与键值对象格式）、仅命中注入，以及目标留空或与原文相同时的不译锁定（Span Lock）。
- 内置流式 SSE 解析、跨分块 `<think>...</think>` 过滤、瞬时故障重试、`finish_reason` 处理（`length` / `content_filter`）、密钥日志脱敏与绿/红校验状态反馈。
- 中英双语界面本地化（`zh-cn` / `en`）。

---

- Initial release of `STranslate.Plugin.Translate.IndexTranslate` built on `STranslate.Plugin` 1.0.15 (`net10.0-windows`).
- Keyless access to the official free Index-Translate public API (`https://index-translate.bilibili.com/v1`), with custom endpoint and optional API Key support for self-hosted deployments (`vLLM`, `SGLang`, `llama.cpp`, etc.).
- Support for all three text model families (`Index-Translate`, `Index-Nailong`, `Index-Homura`), plus one-click `/v1/models` fetching that automatically excludes audio-only `Index-Echo-*` models.
- Four built-in Chinese prompt templates (`标准翻译`, `保留格式`, `热梗口语`, `长文连贯`) aligned with Index-Translate instruction formatting and natural `Auto` source language smoothing.
- Collapsible Model Parameters card: Thinking mode toggle (off by default via `chat_template_kwargs.enable_thinking = false`), Temperature slider (default `0.0`), optional Max Tokens, and conditional Target Syllables control shown only for `Index-Homura-*` models.
- Collapsible Glossary card with add/delete/clear and JSON import/export (supports both array and key-value formats), hit-only injection, and span-lock (empty or identical target keeps source term untranslated).
- Streaming SSE parser with cross-chunk `<think>...</think>` filtering, transient error retry, `finish_reason` handling (`length` / `content_filter`), API key redaction, and green/red validation status feedback.
- Bilingual UI localization (`zh-cn` and `en`).

[Unreleased]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/compare/v1.0.2...HEAD
[1.0.2]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/releases/tag/v1.0.0
