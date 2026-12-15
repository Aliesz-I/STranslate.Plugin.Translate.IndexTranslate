using Microsoft.Extensions.Logging.Abstractions;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace STranslate.Plugin.Translate.IndexTranslate.Tests;

public class IndexTranslateProtocolTests
{
    [Theory]
    [InlineData("Index-Homura-9B", true)]
    [InlineData("Index-Homura-2B", true)]
    [InlineData("custom-syllable-model", true)]
    [InlineData("Index-Translate-35B-A3B", false)]
    [InlineData("Index-Nailong-9B", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void IsHomuraModel_MatchesExpectedModels(string? model, bool expected)
    {
        Assert.Equal(expected, IndexTranslateProtocol.IsHomuraModel(model));
    }

    [Fact]
    public void ParseTextModels_FiltersOutAudioOnlyAndDeduplicates()
    {
        const string json = """
        {
          "data": [
            { "id": "Index-Translate-35B-A3B", "input_modalities": ["text"], "output_modalities": ["text"] },
            { "id": "Index-Translate-35B-A3B" },
            { "id": "Index-Homura-9B" },
            { "id": "Index-Echo-S2TT-9B", "input_modalities": ["audio"], "output_modalities": ["text"] },
            { "id": "Index-Echo-S2ST-2B", "input_modalities": ["audio"], "output_modalities": ["audio"] },
            { "id": "Custom-NoChat", "capabilities": { "chat": false } },
            { "id": "Custom-AudioIn", "input_modalities": ["audio"], "output_modalities": ["text"] }
          ]
        }
        """;

        var models = IndexTranslateProtocol.ParseTextModels(json);

        Assert.Equal(["Index-Translate-35B-A3B", "Index-Homura-9B"], models);
    }

    [Fact]
    public void CreateHeaders_OmitsAuthorizationWhenApiKeyBlank()
    {
        var blankHeaders = IndexTranslateProtocol.CreateHeaders("   ", isStream: true);
        Assert.False(blankHeaders.ContainsKey("Authorization"));
        Assert.Equal("text/event-stream", blankHeaders["Accept"]);
        Assert.Equal(IndexTranslateProtocol.ClientUserAgent, blankHeaders["User-Agent"]);

        var keyHeaders = IndexTranslateProtocol.CreateHeaders("  sk-test-123  ", isStream: false);
        Assert.Equal("Bearer sk-test-123", keyHeaders["Authorization"]);
        Assert.Equal("application/json", keyHeaders["Accept"]);
    }

    [Fact]
    public void FormatPromptTemplate_SmoothsAutoSourceAndProtectsContentPlaceholders()
    {
        var zhResult = IndexTranslateProtocol.FormatPromptTemplate(
            "请将以下$source文本翻译为$target：\n$content",
            LangEnum.Auto,
            string.Empty,
            "简体中文",
            "Keep $source and $target literal");

        Assert.Equal("请将以下文本翻译为简体中文：\nKeep $source and $target literal", zhResult);

        var enResult = IndexTranslateProtocol.FormatPromptTemplate(
            "Translate from $source to $target: $content",
            LangEnum.Auto,
            string.Empty,
            "English",
            "你好");

        Assert.Equal("Translate from the detected source language to English: 你好", enResult);
    }

    [Fact]
    public void MatchTerms_HandlesWordBoundariesSpanLockAndCjk()
    {
        var terms = new List<Term>
        {
            new() { SourceText = "AI", TargetText = "人工智能" },
            new() { SourceText = "STranslate", TargetText = "" },
            new() { SourceText = "碳纤维", TargetText = "carbon fiber" },
            new() { SourceText = "Unused", TargetText = "未使用" }
        };

        // "train" contains "ai" as substring but must NOT match ASCII word-boundary term "AI"
        var noMatch = IndexTranslateProtocol.MatchTerms("The train arrived on time.", terms);
        Assert.Empty(noMatch);

        var matched = IndexTranslateProtocol.MatchTerms("Using AI with STranslate and 碳纤维 parts.", terms);
        Assert.Equal(3, matched.Count);
        Assert.Contains(("AI", "人工智能"), matched);
        Assert.Contains(("STranslate", "STranslate"), matched);
        Assert.Contains(("碳纤维", "carbon fiber"), matched);
    }

    [Fact]
    public void BuildMessages_InjectsOnlyMatchedTermsAndSupportsHomuraSyllables()
    {
        var settings = new Settings
        {
            EnableTargetSyllables = true,
            TargetSyllables = 18,
            IsEnableTerms = true,
            Terms =
            [
                new Term { SourceText = "Bilibili", TargetText = "" },
                new Term { SourceText = "NotPresent", TargetText = "不会出现" }
            ]
        };

        var prompt = Settings.CreateDefaultPrompts()[0];
        var messages = IndexTranslateProtocol.BuildMessages(
            prompt,
            settings,
            "Index-Homura-9B",
            LangEnum.English,
            "英语",
            "简体中文",
            "Welcome to Bilibili",
            isValidation: false);

        var content = Assert.Single(messages).Content;
        Assert.Contains("18 个音节", content);
        Assert.Contains("Bilibili→Bilibili", content);
        Assert.DoesNotContain("NotPresent", content);
    }

    [Fact]
    public void CreateChatRequestBody_RespectsThinkingAndValidationOverrides()
    {
        var settings = new Settings
        {
            Thinking = true,
            Temperature = 0.356,
            SendMaxTokens = true,
            MaxTokens = 2048
        };
        var messages = new[] { new PromptItem("user", "Hello") };

        var normal = IndexTranslateProtocol.CreateChatRequestBody(settings, "Index-Translate-35B-A3B", messages, isValidation: false);
        Assert.Equal(true, ((Dictionary<string, object>)normal["chat_template_kwargs"])["enable_thinking"]);
        Assert.Equal(2048, normal["max_tokens"]);
        Assert.Equal(0.36, normal["temperature"]);

        var validation = IndexTranslateProtocol.CreateChatRequestBody(settings, "Index-Translate-35B-A3B", messages, isValidation: true);
        Assert.Equal(false, ((Dictionary<string, object>)validation["chat_template_kwargs"])["enable_thinking"]);
        Assert.Equal(64, validation["max_tokens"]);
    }

    [Fact]
    public void ParseStreamLine_HandlesNormalEventsDoneEmptyChoicesErrorsAndMalformedLines()
    {
        var normal = IndexTranslateProtocol.ParseStreamLine(
            "data: {\"choices\":[{\"delta\":{\"content\":\"你好\"},\"finish_reason\":null}]}");
        Assert.Equal("你好", normal.TextDelta);
        Assert.Null(normal.ErrorMessage);
        Assert.Null(normal.FinishReason);
        Assert.False(normal.IsDone);
        Assert.False(normal.IsMalformed);

        var emptyChoices = IndexTranslateProtocol.ParseStreamLine("data: {\"choices\":[]}");
        Assert.Equal(default, emptyChoices);

        var done = IndexTranslateProtocol.ParseStreamLine("data: [DONE]");
        Assert.True(done.IsDone);
        Assert.False(done.IsMalformed);

        var comment = IndexTranslateProtocol.ParseStreamLine(": keep-alive");
        Assert.Equal(default, comment);

        var idField = IndexTranslateProtocol.ParseStreamLine("id: 42");
        Assert.Equal(default, idField);

        var err = IndexTranslateProtocol.ParseStreamLine("data: {\"error\":{\"message\":\"rate limited\"}}");
        Assert.Equal("rate limited", err.ErrorMessage);

        string? badPayload = null;
        var bad = IndexTranslateProtocol.ParseStreamLine("data: {broken json", p => badPayload = p);
        Assert.True(bad.IsMalformed);
        Assert.Equal("{broken json", badPayload);

        string? nonJsonPayload = null;
        var nonJson = IndexTranslateProtocol.ParseStreamLine("data: truncated_chunk", p => nonJsonPayload = p);
        Assert.True(nonJson.IsMalformed);
        Assert.Equal("truncated_chunk", nonJsonPayload);
    }

    [Theory]
    [InlineData(true, true, "stop", false, nameof(StreamCompletionKind.Success))]
    [InlineData(true, false, "stop", false, nameof(StreamCompletionKind.Success))]
    [InlineData(true, true, null, false, nameof(StreamCompletionKind.Success))]
    [InlineData(true, false, "end_turn", false, nameof(StreamCompletionKind.Success))]
    [InlineData(true, false, null, false, nameof(StreamCompletionKind.IncompleteStream))]
    [InlineData(false, false, null, false, nameof(StreamCompletionKind.IncompleteStream))]
    [InlineData(true, true, "length", false, nameof(StreamCompletionKind.TruncatedLength))]
    [InlineData(false, true, "length", true, nameof(StreamCompletionKind.LengthNoOutput))]
    [InlineData(false, true, "content_filter", false, nameof(StreamCompletionKind.ContentFilterEmpty))]
    [InlineData(true, true, "content_filter", false, nameof(StreamCompletionKind.ContentFilterPartial))]
    [InlineData(true, false, "content_filter", false, nameof(StreamCompletionKind.ContentFilterPartial))]
    [InlineData(true, true, "error", false, nameof(StreamCompletionKind.AbnormalFinishReason))]
    [InlineData(false, true, "stop", true, nameof(StreamCompletionKind.UnclosedThinkNoOutput))]
    [InlineData(false, true, "stop", false, nameof(StreamCompletionKind.NoTextOutput))]
    public void EvaluateStreamCompletion_ClassifiesTerminalStatesAccurately(
        bool hasVisibleText,
        bool sawDone,
        string? finishReason,
        bool hasUnclosedThink,
        string expectedName)
    {
        var expected = Enum.Parse<StreamCompletionKind>(expectedName);
        var actual = IndexTranslateProtocol.EvaluateStreamCompletion(
            hasVisibleText,
            sawDone,
            finishReason,
            hasUnclosedThink);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void IsTransientFailure_RetriesIncompleteStreamAndIoExceptions()
    {
        using var cts = new CancellationTokenSource();

        Assert.True(IndexTranslateProtocol.IsTransientFailure(
            new IndexTranslateIncompleteStreamException("truncated"), cts.Token));
        Assert.True(IndexTranslateProtocol.IsTransientFailure(
            new IOException("connection reset"), cts.Token));
        Assert.False(IndexTranslateProtocol.IsTransientFailure(
            new InvalidOperationException("content filter"), cts.Token));

        cts.Cancel();
        Assert.False(IndexTranslateProtocol.IsTransientFailure(
            new IndexTranslateIncompleteStreamException("truncated"), cts.Token));
    }

    [Fact]
    public void FormatErrorMessage_MapsHttpStatusAndRedactsApiKey()
    {
        var ex412 = new HttpRequestException("Precondition Failed", null, HttpStatusCode.PreconditionFailed);
        Assert.Contains("412", IndexTranslateProtocol.FormatErrorMessage(ex412, (Func<string, string?>?)null, null));

        var ex429 = new HttpRequestException("Too Many Requests", null, HttpStatusCode.TooManyRequests);
        Assert.Contains("429", IndexTranslateProtocol.FormatErrorMessage(ex429, (Func<string, string?>?)null, null));

        var exWithSecret = new InvalidOperationException("Upstream rejected key sk-super-secret-9999");
        var formatted = IndexTranslateProtocol.FormatErrorMessage(exWithSecret, (Func<string, string?>?)null, "sk-super-secret-9999");
        Assert.DoesNotContain("sk-super-secret-9999", formatted);
        Assert.Contains("[REDACTED]", formatted);
    }

    [Fact]
    public async Task TranslateAsync_LengthTruncation_KeepsOutputCleanAndEmitsSnackbarWarning()
    {
        var warnings = new List<string>();
        var lines = new[]
        {
            "data: {\"choices\":[{\"delta\":{\"content\":\"纯译文前半段\"},\"finish_reason\":null}]}",
            "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"length\"}]}",
            "data: [DONE]"
        };

        var context = CreateFakePluginContext(
            new Settings { MaxRetries = 0 },
            _ => ToAsyncEnumerable(lines),
            warnings);

        var plugin = new Main();
        plugin.Init(context);

        var result = new TranslateResult();
        await plugin.TranslateAsync(
            new TranslateRequest("Source text", LangEnum.English, LangEnum.ChineseSimplified),
            result);

        Assert.True(result.IsSuccess);
        Assert.Equal("纯译文前半段", result.Text);
        Assert.DoesNotContain("[", result.Text);
        var warning = Assert.Single(warnings);
        Assert.Contains("Max Tokens", warning);
    }

    [Fact]
    public async Task TranslateAsync_PrematureStreamCutoff_RetriesAndSucceeds()
    {
        var warnings = new List<string>();
        var callCount = 0;

        var context = CreateFakePluginContext(
            new Settings { MaxRetries = 1, RetryDelayMilliseconds = 1 },
            attempt => attempt == 1
                ? ToAsyncEnumerable(["data: {\"choices\":[{\"delta\":{\"content\":\"半截\"},\"finish_reason\":null}]}"])
                : ToAsyncEnumerable([
                    "data: {\"choices\":[{\"delta\":{\"content\":\"完整译文\"},\"finish_reason\":null}]}",
                    "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}",
                    "data: [DONE]"
                ]),
            warnings,
            onCall: () => ++callCount);

        var plugin = new Main();
        plugin.Init(context);

        var result = new TranslateResult();
        await plugin.TranslateAsync(
            new TranslateRequest("Hello", LangEnum.English, LangEnum.ChineseSimplified),
            result);

        Assert.Equal(2, callCount);
        Assert.True(result.IsSuccess);
        Assert.Equal("完整译文", result.Text);
        Assert.Empty(warnings);
    }

    private static async IAsyncEnumerable<string> ToAsyncEnumerable(
        IEnumerable<string> lines,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return line;
        }
    }

    private static IPluginContext CreateFakePluginContext(
        Settings settings,
        Func<int, IAsyncEnumerable<string>> streamFactory,
        List<string> warnings,
        Func<int>? onCall = null)
    {
        var snackbar = InterfaceProxy<ISnackbar>.Create((method, args) =>
        {
            if (method.Name == nameof(ISnackbar.ShowWarning) && args?[0] is string msg)
                warnings.Add(msg);
            return null;
        });

        var calls = 0;
        var http = InterfaceProxy<IHttpService>.Create((method, _) =>
        {
            if (method.Name == nameof(IHttpService.StreamPostAsyncEnumerable))
            {
                var attempt = onCall?.Invoke() ?? ++calls;
                return streamFactory(attempt);
            }
            throw new NotSupportedException(method.Name);
        });

        return InterfaceProxy<IPluginContext>.Create((method, args) => method.Name switch
        {
            nameof(IPluginContext.LoadSettingStorage) => settings,
            nameof(IPluginContext.SaveSettingStorage) => null,
            nameof(IPluginContext.GetTranslation) => args?[0]?.ToString(),
            "get_" + nameof(IPluginContext.Logger) => NullLogger.Instance,
            "get_" + nameof(IPluginContext.HttpService) => http,
            "get_" + nameof(IPluginContext.Snackbar) => snackbar,
            _ => null
        });
    }

    internal class InterfaceProxy<T> : DispatchProxy where T : class
    {
        private Func<MethodInfo, object?[]?, object?> _handler = null!;

        public static T Create(Func<MethodInfo, object?[]?, object?> handler)
        {
            var proxy = Create<T, InterfaceProxy<T>>();
            ((InterfaceProxy<T>)(object)proxy)._handler = handler;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod is null ? null : _handler(targetMethod, args);
    }
}
