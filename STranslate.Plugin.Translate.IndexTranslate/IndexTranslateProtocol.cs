using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace STranslate.Plugin.Translate.IndexTranslate;

internal readonly record struct StreamEvent(
    string? TextDelta,
    string? ErrorMessage,
    string? FinishReason,
    bool IsDone = false,
    bool IsMalformed = false);

internal enum StreamCompletionKind
{
    Success,
    TruncatedLength,
    IncompleteStream,
    ContentFilterEmpty,
    ContentFilterPartial,
    LengthNoOutput,
    AbnormalFinishReason,
    UnclosedThinkNoOutput,
    NoTextOutput
}

internal sealed class IndexTranslateIncompleteStreamException : Exception
{
    public IndexTranslateIncompleteStreamException(string message) : base(message)
    {
    }
}

internal static class IndexTranslateProtocol
{
    internal const string ClientUserAgent = "Index-Translate-Client/1.0";
    internal const string FinishStop = "stop";
    internal const string FinishLength = "length";
    internal const string FinishContentFilter = "content_filter";

    internal static bool IsHomuraModel(string? model) =>
        !string.IsNullOrWhiteSpace(model) &&
        (model.Contains("homura", StringComparison.OrdinalIgnoreCase) ||
         model.Contains("syllable", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 从 /v1/models 响应中筛选支持文本输入与文本输出的模型（自动过滤纯语音 Index-Echo 等模型）。
    /// </summary>
    internal static List<string> ParseTextModels(string responseJson)
    {
        var data = JsonNode.Parse(responseJson)?["data"] as JsonArray
            ?? throw new InvalidOperationException($"Unexpected /models response: {responseJson}");

        var models = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var node in data)
        {
            if (node is not JsonObject obj)
                continue;

            var id = obj["id"]?.ToString().Trim();
            if (string.IsNullOrEmpty(id) || !seen.Add(id))
                continue;

            if (!IsTextCompatibleModel(id, obj))
                continue;

            models.Add(id);
        }

        return models;
    }

    internal static bool IsTextCompatibleModel(string modelId, JsonObject modelObj)
    {
        if (modelId.Contains("Index-Echo", StringComparison.OrdinalIgnoreCase))
            return false;

        if (modelObj["capabilities"] is JsonObject caps &&
            caps["chat"] is JsonValue chatVal &&
            chatVal.TryGetValue(out bool supportsChat) &&
            !supportsChat)
        {
            return false;
        }

        if (modelObj["input_modalities"] is JsonArray inputModalities &&
            inputModalities.Count > 0 &&
            !ContainsStringIgnoreCase(inputModalities, "text"))
        {
            return false;
        }

        if (modelObj["output_modalities"] is JsonArray outputModalities &&
            outputModalities.Count > 0 &&
            !ContainsStringIgnoreCase(outputModalities, "text"))
        {
            return false;
        }

        return true;
    }

    internal static Dictionary<string, string> CreateHeaders(string? apiKey, bool isStream)
    {
        var headers = new Dictionary<string, string>
        {
            ["Accept"] = isStream ? "text/event-stream" : "application/json",
            ["User-Agent"] = ClientUserAgent,
        };

        var trimmedKey = apiKey?.Trim();
        if (!string.IsNullOrEmpty(trimmedKey))
            headers["Authorization"] = $"Bearer {trimmedKey}";

        return headers;
    }

    /// <summary>
    /// 按当前配置与模型构建 messages，包含：
    /// 1) 源语言 Auto 时对中/英模板的自然平滑处理；
    /// 2) Homura 模型启用目标音节数时使用官方音节约束模板；
    /// 3) 启用术语表时按原文命中筛选，按官方 instTrans 规范注入（支持目标留空/相同=锁定不译）。
    /// </summary>
    internal static List<PromptItem> BuildMessages(
        Prompt prompt,
        Settings settings,
        string model,
        LangEnum sourceLang,
        string sourceStr,
        string targetStr,
        string sourceText,
        bool isValidation)
    {
        List<PromptItem> messages;

        if (!isValidation &&
            IsHomuraModel(model) &&
            settings.EnableTargetSyllables &&
            settings.TargetSyllables > 0)
        {
            var syllables = Math.Clamp(settings.TargetSyllables, 1, 500);
            var srcPart = sourceLang == LangEnum.Auto ? string.Empty : sourceStr;
            var content = $"请将以下{srcPart}文本翻译为{targetStr}，译文严格控制在 {syllables} 个音节。直接输出翻译结果，不要进行任何解释。\n\n{sourceText}";
            messages = [new PromptItem("user", content)];
        }
        else
        {
            messages = [.. prompt.Clone().Items];
            foreach (var item in messages)
            {
                item.Content = FormatPromptTemplate(item.Content, sourceLang, sourceStr, targetStr, sourceText);
            }
        }

        if (!isValidation && settings.IsEnableTerms && settings.Terms.Count > 0)
        {
            var matched = MatchTerms(sourceText, settings.Terms);
            if (matched.Count > 0)
                InjectGlossaryIntoMessages(messages, matched);
        }

        return messages;
    }

    internal static string FormatPromptTemplate(
        string template,
        LangEnum sourceLang,
        string sourceStr,
        string targetStr,
        string sourceText)
    {
        if (string.IsNullOrEmpty(template))
            return string.Empty;

        string effectiveSource;
        if (sourceLang == LangEnum.Auto)
        {
            // 中文模板省略源语言词组（如“以下$source文本” -> “以下文本”）；英文模板替换为自然表述
            effectiveSource = ContainsCjk(template) ? string.Empty : "the detected source language";
        }
        else
        {
            effectiveSource = sourceStr;
        }

        // 始终最后替换 $content，避免待翻译文本中本身包含 "$source" / "$target" 时被二次替换
        return template
            .Replace("$source", effectiveSource)
            .Replace("$target", targetStr)
            .Replace("$content", sourceText);
    }

    internal static List<(string Source, string Target)> MatchTerms(string sourceText, IEnumerable<Term> terms)
    {
        var results = new List<(string Source, string Target)>();
        if (string.IsNullOrWhiteSpace(sourceText))
            return results;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var term in terms)
        {
            var src = term.SourceText?.Trim();
            if (string.IsNullOrEmpty(src) || !seen.Add(src))
                continue;

            if (!ContainsTerm(sourceText, src))
                continue;

            // 目标术语留空时等价于“保留原文不翻译（Span Lock）”
            var tgt = term.TargetText?.Trim();
            results.Add((src, string.IsNullOrEmpty(tgt) ? src : tgt));
        }

        return results;
    }

    private static bool ContainsTerm(string text, string term)
    {
        var needsBoundary = !ContainsCjk(term) && term.All(IsAsciiWordChar);
        var comparison = needsBoundary ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        var index = text.IndexOf(term, 0, comparison);
        while (index >= 0)
        {
            if (!needsBoundary)
                return true;

            var leftOk = index == 0 || !IsAsciiWordChar(text[index - 1]);
            var end = index + term.Length;
            var rightOk = end == text.Length || !IsAsciiWordChar(text[end]);
            if (leftOk && rightOk)
                return true;

            index = text.IndexOf(term, index + 1, comparison);
        }

        return false;
    }

    private static void InjectGlossaryIntoMessages(
        List<PromptItem> messages,
        List<(string Source, string Target)> matchedTerms)
    {
        var pairs = string.Join("、", matchedTerms.Select(t => $"{t.Source}→{t.Target}"));
        var constraintLine = $"【硬性要求】专名/术语对照: {pairs}";

        var targetMsg = messages.LastOrDefault(m => m.Role.Equals("user", StringComparison.OrdinalIgnoreCase))
                        ?? messages.LastOrDefault();
        if (targetMsg is null)
            return;

        const string constraintMarker = "【约束要求】";
        var markerIndex = targetMsg.Content.IndexOf(constraintMarker, StringComparison.Ordinal);
        if (markerIndex >= 0)
        {
            var insertPos = markerIndex + constraintMarker.Length;
            targetMsg.Content = targetMsg.Content.Insert(insertPos, $"\n- {constraintLine}");
        }
        else
        {
            targetMsg.Content =
                $"{targetMsg.Content}\n\n{constraintMarker}\n1. {constraintLine}\n\n只输出译文，不要有任何额外说明。";
        }
    }

    internal static Dictionary<string, object> CreateChatRequestBody(
        Settings settings,
        string model,
        IReadOnlyCollection<PromptItem> messages,
        bool isValidation)
    {
        var effectiveThinking = settings.Thinking && !isValidation;

        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = messages,
            ["stream"] = true,
            ["temperature"] = Math.Round(Math.Clamp(settings.Temperature, 0.0, 2.0), 2),
            ["chat_template_kwargs"] = new Dictionary<string, object>
            {
                ["enable_thinking"] = effectiveThinking
            }
        };

        if (isValidation)
            body["max_tokens"] = 64;
        else if (settings.SendMaxTokens)
            body["max_tokens"] = Math.Max(1, settings.MaxTokens);

        return body;
    }

    /// <summary>
    /// 解析 OpenAI 兼容 SSE 行；显式区分 [DONE] 结束标记与损坏/截断的数据行，避免静默丢块。
    /// </summary>
    internal static StreamEvent ParseStreamLine(string? line, Action<string>? onUnparsable = null)
    {
        if (string.IsNullOrWhiteSpace(line))
            return default;

        var trimmed = line.Trim();
        if (trimmed.StartsWith(':') ||
            trimmed.StartsWith("event:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("id:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("retry:", StringComparison.OrdinalIgnoreCase))
        {
            return default;
        }

        var payload = trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            ? trimmed["data:".Length..].Trim()
            : trimmed;

        if (payload.Length == 0)
            return default;

        if (payload.Equals("[DONE]", StringComparison.Ordinal))
            return new StreamEvent(null, null, null, IsDone: true);

        if (!payload.StartsWith('{'))
        {
            onUnparsable?.Invoke(payload);
            return new StreamEvent(null, null, null, IsMalformed: true);
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(payload);
        }
        catch
        {
            onUnparsable?.Invoke(payload);
            return new StreamEvent(null, null, null, IsMalformed: true);
        }

        if (parsed is not JsonObject)
        {
            onUnparsable?.Invoke(payload);
            return new StreamEvent(null, null, null, IsMalformed: true);
        }

        if (parsed["error"] is JsonNode errNode)
        {
            var errMsg = errNode is JsonObject errObj
                ? errObj["message"]?.ToString() ?? errNode.ToJsonString()
                : errNode.ToString();
            if (!string.IsNullOrWhiteSpace(errMsg))
                return new StreamEvent(null, errMsg, null);
        }

        var choice = parsed["choices"] is JsonArray { Count: > 0 } choices
            ? choices[0] as JsonObject
            : null;

        var delta = choice?["delta"]?["content"]?.ToString();
        var finishReason = choice?["finish_reason"]?.ToString();

        if (string.IsNullOrEmpty(delta) && string.IsNullOrEmpty(finishReason))
            return default;

        return new StreamEvent(
            string.IsNullOrEmpty(delta) ? null : delta,
            null,
            string.IsNullOrEmpty(finishReason) ? null : finishReason);
    }

    internal static StreamCompletionKind EvaluateStreamCompletion(
        bool hasVisibleText,
        bool sawDone,
        string? finishReason,
        bool hasUnclosedThink)
    {
        var normalizedReason = string.IsNullOrWhiteSpace(finishReason) ? null : finishReason.Trim();

        if (string.Equals(normalizedReason, FinishContentFilter, StringComparison.OrdinalIgnoreCase))
            return hasVisibleText ? StreamCompletionKind.ContentFilterPartial : StreamCompletionKind.ContentFilterEmpty;

        if (string.Equals(normalizedReason, FinishLength, StringComparison.OrdinalIgnoreCase))
            return hasVisibleText ? StreamCompletionKind.TruncatedLength : StreamCompletionKind.LengthNoOutput;

        if (normalizedReason is not null && !IsNormalFinishReason(normalizedReason))
            return StreamCompletionKind.AbnormalFinishReason;

        if (!sawDone && normalizedReason is null)
            return StreamCompletionKind.IncompleteStream;

        if (!hasVisibleText)
            return hasUnclosedThink ? StreamCompletionKind.UnclosedThinkNoOutput : StreamCompletionKind.NoTextOutput;

        return StreamCompletionKind.Success;
    }

    internal static bool IsNormalFinishReason(string finishReason) =>
        string.Equals(finishReason, FinishStop, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(finishReason, "eos", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(finishReason, "end_turn", StringComparison.OrdinalIgnoreCase);

    internal static bool IsTransientFailure(Exception ex, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return false;

        if (ex is TaskCanceledException or TimeoutException or IOException or IndexTranslateIncompleteStreamException)
            return true;

        if (ex is HttpRequestException httpEx)
        {
            if (httpEx.StatusCode is null)
                return true;

            var code = (int)httpEx.StatusCode.Value;
            return code == 429 || code >= 500;
        }

        return false;
    }

    internal static string FormatErrorMessage(Exception ex, IPluginContext context, string? apiKey) =>
        FormatErrorMessage(ex, context.GetTranslation, apiKey);

    internal static string FormatErrorMessage(Exception ex, Func<string, string?>? getTranslation, string? apiKey)
    {
        var statusCode = TryExtractStatusCode(ex);
        var mapped = statusCode switch
        {
            HttpStatusCode.PreconditionFailed => GetLocalized(getTranslation, "STranslate_Plugin_Translate_IndexTranslate_Error_412", "请求被服务端安全策略拦截（HTTP 412）"),
            HttpStatusCode.TooManyRequests => GetLocalized(getTranslation, "STranslate_Plugin_Translate_IndexTranslate_Error_429", "请求过于频繁或公共接口限流（HTTP 429），请稍后重试"),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => GetLocalized(getTranslation, "STranslate_Plugin_Translate_IndexTranslate_Error_Auth", "鉴权失败（HTTP 401/403），请检查 API 密钥"),
            HttpStatusCode.NotFound => GetLocalized(getTranslation, "STranslate_Plugin_Translate_IndexTranslate_Error_404", "接口地址或模型不存在（HTTP 404），请检查接口与模型名"),
            _ => null
        };

        var message = mapped ?? ex.Message;
        var key = apiKey?.Trim();
        if (!string.IsNullOrEmpty(key) && key.Length >= 4)
            message = message.Replace(key, "[REDACTED]", StringComparison.Ordinal);

        return message;
    }

    private static HttpStatusCode? TryExtractStatusCode(Exception ex)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is HttpRequestException { StatusCode: { } code })
                return code;

            var msg = cur.Message;
            if (msg.Contains("412", StringComparison.Ordinal))
                return HttpStatusCode.PreconditionFailed;
            if (msg.Contains("429", StringComparison.Ordinal))
                return HttpStatusCode.TooManyRequests;
            if (msg.Contains("401", StringComparison.Ordinal))
                return HttpStatusCode.Unauthorized;
            if (msg.Contains("403", StringComparison.Ordinal))
                return HttpStatusCode.Forbidden;
            if (msg.Contains("404", StringComparison.Ordinal))
                return HttpStatusCode.NotFound;
        }

        return null;
    }

    private static string GetLocalized(Func<string, string?>? getTranslation, string key, string fallback)
    {
        var value = getTranslation?.Invoke(key);
        return string.IsNullOrWhiteSpace(value) || value == key ? fallback : value;
    }

    private static bool ContainsStringIgnoreCase(JsonArray array, string expected)
    {
        foreach (var item in array)
        {
            if (string.Equals(item?.ToString(), expected, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsAsciiWordChar(char c) =>
        (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';

    private static bool ContainsCjk(string text)
    {
        foreach (var c in text)
        {
            if ((c >= 0x4E00 && c <= 0x9FFF) ||
                (c >= 0x3400 && c <= 0x4DBF) ||
                (c >= 0x3040 && c <= 0x30FF) ||
                (c >= 0xAC00 && c <= 0xD7AF))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// 跨 chunk 流式前导 &lt;think&gt;...&lt;/think&gt; 过滤状态机：
/// 仅在输出正文开始前剥离思考块，一旦正式译文开始输出即原样透传，避免误吞正文中的 &lt;think&gt; 字面量。
/// </summary>
internal sealed class ThinkTagFilter
{
    private const string OpenTag = "<think>";
    private const string CloseTag = "</think>";

    private readonly bool _allowStrayCloseTag;
    private readonly StringBuilder _pending = new();
    private bool _inThink;
    private bool _hasEmittedVisible;

    public ThinkTagFilter(bool allowStrayCloseTag = true)
    {
        _allowStrayCloseTag = allowStrayCloseTag;
    }

    public bool IsInThink => _inThink;

    public string Process(string chunk)
    {
        if (string.IsNullOrEmpty(chunk))
            return string.Empty;

        if (_hasEmittedVisible && _pending.Length == 0)
            return chunk;

        _pending.Append(chunk);
        var output = new StringBuilder();

        while (_pending.Length > 0)
        {
            if (_hasEmittedVisible)
            {
                output.Append(_pending);
                _pending.Clear();
                break;
            }

            var text = _pending.ToString();
            if (_inThink)
            {
                var closeIdx = text.IndexOf(CloseTag, StringComparison.OrdinalIgnoreCase);
                if (closeIdx >= 0)
                {
                    _pending.Remove(0, closeIdx + CloseTag.Length);
                    _inThink = false;
                    continue;
                }

                // 仅保留末尾可能成为 "</think>" 前缀的字符，丢弃其余思考内容
                var keep = MatchPartialSuffix(text, CloseTag);
                if (text.Length > keep)
                    _pending.Remove(0, text.Length - keep);
                break;
            }

            var leadingWs = CountLeadingWhitespace(text);
            if (leadingWs == text.Length)
            {
                _pending.Clear();
                break;
            }

            if (leadingWs > 0)
            {
                _pending.Remove(0, leadingWs);
                continue;
            }

            if (text.StartsWith(OpenTag, StringComparison.OrdinalIgnoreCase))
            {
                _pending.Remove(0, OpenTag.Length);
                _inThink = true;
                continue;
            }

            if (OpenTag.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                // 当前缓冲仍是 "<think>" 的真前缀（如 "<"、"<thi"），等待后续分块确认
                break;
            }

            if (_allowStrayCloseTag)
            {
                // 兼容极少数开启思考模式时服务端只输出关闭标签 "</think>"（开标签被模板吃掉）的场景
                var strayCloseIdx = text.IndexOf(CloseTag, StringComparison.OrdinalIgnoreCase);
                if (strayCloseIdx >= 0)
                {
                    _pending.Remove(0, strayCloseIdx + CloseTag.Length);
                    continue;
                }

                var keep = MatchPartialSuffix(text, CloseTag);
                var emitLen = text.Length - keep;
                if (emitLen > 0)
                {
                    AppendVisible(output, text[..emitLen]);
                    _pending.Remove(0, emitLen);
                }
                break;
            }

            AppendVisible(output, text);
            _pending.Clear();
            break;
        }

        return output.ToString();
    }

    public string Flush()
    {
        if (_inThink || _pending.Length == 0)
        {
            _pending.Clear();
            return string.Empty;
        }

        var output = new StringBuilder();
        AppendVisible(output, _pending.ToString());
        _pending.Clear();
        return output.ToString();
    }

    private void AppendVisible(StringBuilder output, string text)
    {
        if (!_hasEmittedVisible)
        {
            text = text.TrimStart();
            if (text.Length == 0)
                return;
            _hasEmittedVisible = true;
        }

        output.Append(text);
    }

    private static int CountLeadingWhitespace(string text)
    {
        var count = 0;
        while (count < text.Length && char.IsWhiteSpace(text[count]))
            count++;
        return count;
    }

    private static int MatchPartialSuffix(string text, string tag)
    {
        var maxCheck = Math.Min(text.Length, tag.Length - 1);
        for (var len = maxCheck; len >= 1; len--)
        {
            if (text.AsSpan(text.Length - len, len).Equals(tag.AsSpan(0, len), StringComparison.OrdinalIgnoreCase))
                return len;
        }
        return 0;
    }
}
