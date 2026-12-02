<div align="center">

<img src="STranslate.Plugin.Translate.IndexTranslate/icon.png" alt="Index-Translate" width="72" height="72" />

# STranslate.Plugin.Translate.IndexTranslate

适用于 [STranslate](https://github.com/STranslate/STranslate) 的 **Index-Translate** 翻译插件

[![CI](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/actions/workflows/ci.yml/badge.svg)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

简体中文 | [English](./README_EN.md)

</div>

基于哔哩哔哩开源多语言翻译大模型 [Index-Translate](https://index-translate.bilibili.com/site/home.html)（[GitHub](https://github.com/bilibili/Index-Translate)）。默认免 API Key 直连官方免费公网接口，也可以修改接口地址接入本地部署（`vLLM` / `SGLang` / `llama.cpp`）或任意 OpenAI 兼容网关。

## 界面预览

### 翻译效果

<p align="center">
  <img src="docs/assets/translate-demo.png" alt="翻译效果" width="520" />
</p>

### 设置页

<p align="center">
  <img src="docs/assets/settings.png" alt="设置页" width="760" />
</p>

## 功能

- 流式输出译文，默认关闭思考过程并自动过滤 `<think>` 标签
- 默认免 Key 直连官方免费公网 API，留空不发送 `Authorization` 请求头
- 内置三类专精文本模型（日常翻译、超长文档、配音控长），支持一键拉取 `/v1/models` 并自动过滤纯语音 `Index-Echo-*` 模型
- 预置 4 套贴合官方指令格式的中文提示词模板（标准翻译、保留格式、热梗口语、长文连贯），支持自定义编辑
- 折叠式术语表：仅在原文命中时注入提示词；目标术语留空或与原文相同即锁定保留原文不翻译；支持 JSON 导入导出
- 选中 `Index-Homura-*` 模型时自动显示「目标音节数」控制项
- 网络瞬时故障、超时、限流（429）与 5xx 错误自动重试，校验结果按绿/红区分并展示脱敏错误原因
- 界面语言：简体中文、English

## 安装

1. 前往 [Releases](https://github.com/Aliesz-I/STranslate.Plugin.Translate.IndexTranslate/releases) 下载最新的 `STranslate.Plugin.Translate.IndexTranslate.spkg`
2. 打开 STranslate，进入 **设置 > 插件**，导入或拖入 `.spkg` 文件
3. 在 **翻译服务** 中添加 **Index-Translate**
4. 使用官方免费接口时无需填写密钥，直接点击「校验」确认连通即可开始翻译

## 配置说明

### 内置模型

| 模型 | 定位 | 适用场景 |
| :--- | :--- | :--- |
| `Index-Translate-35B-A3B`（默认） | 通用主力 | 日常划词、段落翻译、网络热梗与口语 |
| `Index-Translate-9B` / `2B` | 通用轻量 | 追求更快首字响应或本地轻量化部署 |
| `Index-Nailong-9B` / `2B` | 超长文档（256K） | 整章文章、长报告翻译，保持上下文称呼一致 |
| `Index-Homura-9B` / `2B` | 配音控长 | 按目标音节数控制译文长度，适合视频配音对口型 |

### 接口地址

输入框下方会实时显示最终请求地址，补全规则如下：

| 填写内容 | 实际请求地址 |
| :--- | :--- |
| 留空 | `https://index-translate.bilibili.com/v1/chat/completions` |
| `https://index-translate.bilibili.com/v1` | `https://index-translate.bilibili.com/v1/chat/completions` |
| `http://127.0.0.1:8000` | `http://127.0.0.1:8000/v1/chat/completions` |
| `http://127.0.0.1:8000/v1/chat/completions` | 原样使用 |
| `https://example.com/custom/chat#` | `https://example.com/custom/chat`（末尾 `#` 强制不补全） |

> 点击「获取模型」时会请求与聊天接口同级的 `/models`（如 `.../v1/models`）。

### 模型参数

| 参数 | 默认值 | 说明 |
| :--- | :--- | :--- |
| 思考模式 | 关闭 | 关闭时发送 `chat_template_kwargs.enable_thinking = false`；开启后模型先推理再输出，`<think>` 标签会自动隐藏 |
| 温度控制 | `0.0` | 范围 `0.0–2.0`，数值越低译文越稳定，官方推荐 `0.0` |
| Max Tokens | 关闭 | 默认不发送该字段，由服务端决定；使用长文模型时建议保持关闭 |
| 目标音节数 | 关闭（`15`） | 仅选中 `Index-Homura-*` 模型时显示，范围 `1–500` |

### 术语表

默认折叠且关闭。开启后，仅当待翻译文本中**实际出现**某条原始术语时，才会将其注入本次请求。目标术语留空或与原始术语相同时，会要求模型保留原文不翻译。

导入导出支持以下两种 JSON 格式：

```json
[
  { "SourceText": "碳纤维", "TargetText": "carbon fiber" },
  { "SourceText": "STranslate", "TargetText": "" }
]
```

也兼容简写键值对象导入：

```json
{
  "碳纤维": "carbon fiber",
  "STranslate": ""
}
```

### 提示词占位符

可在「提示词配置 > 编辑」中修改或新增模板，支持以下变量：

| 占位符 | 含义 |
| :--- | :--- |
| `$source` | 源语言（源语言为「自动」时，中文模板会自动省略该词组，避免语句生硬） |
| `$target` | 目标语言 |
| `$content` | 待翻译文本 |

## 常见问题

- **提示 HTTP 429 或偶发超时**：官方免费公网接口存在并发限流，插件已内置瞬时故障重试；若频繁触发可稍候再试，或切至本地部署。
- **为什么「获取模型」结果里没有 `Index-Echo-*`**：`Index-Echo` 系列属于语音输入/输出模型，不支持纯文本对话翻译，插件会自动过滤。
- **如何接入本地部署**：将「接口」改为本地 OpenAI 兼容服务地址（例如 `http://127.0.0.1:8000/v1`），如有鉴权再填「密钥」，点击「获取模型」和「校验」即可。

## 从源码构建与测试

需要 Windows 环境与 [.NET 10 SDK](https://dotnet.microsoft.com/download)：

```powershell
# 编译 Release 并自动生成 .spkg
dotnet build STranslate.Plugin.Translate.IndexTranslate.sln -c Release

# 运行单元测试
dotnet test STranslate.Plugin.Translate.IndexTranslate.sln -c Release --no-build
```

构建完成后，插件包输出在：

```text
.artifacts/plugins/STranslate.Plugin.Translate.IndexTranslate.spkg
```

## 参与贡献与更新日志

- 贡献流程与提交规范见 [CONTRIBUTING.md](CONTRIBUTING.md)
- 版本更新记录见 [CHANGELOG.md](CHANGELOG.md)

## 相关链接

- [STranslate](https://github.com/STranslate/STranslate)
- [Index-Translate 官网](https://index-translate.bilibili.com/site/home.html)
- [bilibili/Index-Translate](https://github.com/bilibili/Index-Translate)

## 许可证

[MIT](LICENSE)
