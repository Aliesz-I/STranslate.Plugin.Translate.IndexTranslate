using Microsoft.Extensions.Logging;
using STranslate.Plugin.Translate.IndexTranslate.View;
using STranslate.Plugin.Translate.IndexTranslate.ViewModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace STranslate.Plugin.Translate.IndexTranslate;

public class Main : LlmTranslatePluginBase
{
    private Control? _settingUi;
    private SettingsViewModel? _viewModel;
    private Settings Settings { get; set; } = null!;
    private IPluginContext Context { get; set; } = null!;

    public override void SelectPrompt(Prompt? prompt)
    {
        base.SelectPrompt(prompt);

        Settings.Prompts = [.. Prompts.Select(p => p.Clone())];
        Context.SaveSettingStorage<Settings>();
    }

    public override Control GetSettingUI()
    {
        _viewModel ??= new SettingsViewModel(Context, Settings, this);
        _settingUi ??= new SettingsView { DataContext = _viewModel };
        return _settingUi;
    }

    public override string? GetSourceLanguage(LangEnum langEnum) => MapLanguageName(langEnum);

    public override string? GetTargetLanguage(LangEnum langEnum) => MapLanguageName(langEnum);

    private static string MapLanguageName(LangEnum langEnum) => langEnum switch
    {
        LangEnum.Auto => string.Empty,
        LangEnum.ChineseSimplified => "简体中文",
        LangEnum.ChineseTraditional => "繁体中文",
        LangEnum.Cantonese => "粤语",
        LangEnum.English => "英语",
        LangEnum.Japanese => "日语",
        LangEnum.Korean => "韩语",
        LangEnum.French => "法语",
        LangEnum.Spanish => "西班牙语",
        LangEnum.Russian => "俄语",
        LangEnum.German => "德语",
        LangEnum.Italian => "意大利语",
        LangEnum.Turkish => "土耳其语",
        LangEnum.PortuguesePortugal => "葡萄牙语",
        LangEnum.PortugueseBrazil => "巴西葡萄牙语",
        LangEnum.Vietnamese => "越南语",
        LangEnum.Indonesian => "印尼语",
        LangEnum.Thai => "泰语",
        LangEnum.Malay => "马来语",
        LangEnum.Arabic => "阿拉伯语",
        LangEnum.Hindi => "印地语",
        LangEnum.MongolianCyrillic => "西里尔蒙古语",
        LangEnum.MongolianTraditional => "传统蒙古语",
        LangEnum.Khmer => "高棉语",
        LangEnum.NorwegianBokmal => "书面挪威语",
        LangEnum.NorwegianNynorsk => "新挪威语",
        LangEnum.Persian => "波斯语",
        LangEnum.Swedish => "瑞典语",
        LangEnum.Polish => "波兰语",
        LangEnum.Dutch => "荷兰语",
        LangEnum.Ukrainian => "乌克兰语",
        LangEnum.Uzbek => "乌兹别克语",
        LangEnum.Uyghur => "维吾尔语",
        _ => string.Empty
    };

    public override void Init(IPluginContext context)
    {
        Context = context;
        Settings = context.LoadSettingStorage<Settings>();

        if (Settings.Prompts.Count == 0)
            Settings.Prompts = Settings.CreateDefaultPrompts();

        if (!Settings.Prompts.Any(p => p.IsEnabled))
            Settings.Prompts[0].IsEnabled = true;

        Prompts.Clear();
        foreach (var prompt in Settings.Prompts)
            Prompts.Add(prompt);
    }

    public override void Dispose() => _viewModel?.Dispose();

    public override async Task TranslateAsync(
        TranslateRequest request,
        TranslateResult result,
        CancellationToken cancellationToken = default)
    {
        if (GetSourceLanguage(request.SourceLang) is not string sourceStr)
        {
            result.Fail(Context.GetTranslation("UnsupportedSourceLang"));
            return;
        }

        if (GetTargetLanguage(request.TargetLang) is not string targetStr || string.IsNullOrEmpty(targetStr))
        {
            result.Fail(Context.GetTranslation("UnsupportedTargetLang"));
            return;
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            result.Success(string.Empty);
            return;
        }

        var prompt = Prompts.FirstOrDefault(x => x.IsEnabled)
                     ?? Prompts.FirstOrDefault()
                     ?? Settings.CreateDefaultPrompts()[0];

        var model = string.IsNullOrWhiteSpace(Settings.Model)
            ? Settings.DefaultModel
            : Settings.Model.Trim();

        var messages = IndexTranslateProtocol.BuildMessages(
            prompt,
            Settings,
            model,
            request.SourceLang,
            sourceStr,
            targetStr,
            request.Text,
            isValidation: false);

        var maxAttempts = Math.Max(0, Settings.MaxRetries ?? 0) + 1;
        var retryDelay = Math.Max(0, Settings.RetryDelayMilliseconds);

        for (var attempt = 1; ; attempt++)
        {
            if (attempt > 1)
            {
                Context.Logger.LogWarning(
                    "Index-Translate request failed, retrying ({Attempt}/{MaxAttempts}) after {Delay}ms",
                    attempt, maxAttempts, retryDelay);
                await Task.Delay(retryDelay, cancellationToken);
                result.Text = string.Empty;
            }

            try
            {
                await ExecuteStreamingAsync(
                    model,
                    messages,
                    text => result.Text = text,
                    isValidation: false,
                    cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < maxAttempts && IndexTranslateProtocol.IsTransientFailure(ex, cancellationToken))
            {
                // 瞬时故障继续下一次重试
            }
            catch (Exception ex)
            {
                Context.Logger.LogError(ex, "Index-Translate request failed");
                result.Fail(IndexTranslateProtocol.FormatErrorMessage(ex, Context, Settings.ApiKey));
                return;
            }
        }
    }

    internal async Task ValidateApiAsync(CancellationToken cancellationToken = default)
    {
        var prompt = Prompts.FirstOrDefault(x => x.IsEnabled)
                     ?? Prompts.FirstOrDefault()
                     ?? Settings.CreateDefaultPrompts()[0];

        var model = string.IsNullOrWhiteSpace(Settings.Model)
            ? Settings.DefaultModel
            : Settings.Model.Trim();

        var messages = IndexTranslateProtocol.BuildMessages(
            prompt,
            Settings,
            model,
            LangEnum.English,
            MapLanguageName(LangEnum.English),
            MapLanguageName(LangEnum.ChineseSimplified),
            "Hello world",
            isValidation: true);

        await ExecuteStreamingAsync(
            model,
            messages,
            onTextUpdated: null,
            isValidation: true,
            cancellationToken);
    }

    private async Task<string> ExecuteStreamingAsync(
        string model,
        IReadOnlyCollection<PromptItem> messages,
        Action<string>? onTextUpdated,
        bool isValidation,
        CancellationToken cancellationToken)
    {
        var url = IndexTranslateUrl.BuildChatUrl(Settings.Url);
        var body = IndexTranslateProtocol.CreateChatRequestBody(Settings, model, messages, isValidation);
        var option = new Options
        {
            Headers = IndexTranslateProtocol.CreateHeaders(Settings.ApiKey, isStream: true)
        };

        var sb = new StringBuilder();
        var effectiveThinking = Settings.Thinking && !isValidation;
        var thinkFilter = new ThinkTagFilter(allowStrayCloseTag: effectiveThinking);
        var sawDone = false;
        string? finishReason = null;

        await foreach (var line in Context.HttpService.StreamPostAsyncEnumerable(
            url,
            body,
            option,
            cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var streamEvent = IndexTranslateProtocol.ParseStreamLine(
                line,
                payload => Context.Logger.LogWarning("Malformed Index-Translate stream line: {Line}", payload));

            if (streamEvent.IsMalformed)
            {
                throw new IndexTranslateIncompleteStreamException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_MalformedStream",
                        "流式响应数据损坏，译文可能不完整，请重试"));
            }

            if (!string.IsNullOrWhiteSpace(streamEvent.ErrorMessage))
                throw new InvalidOperationException(streamEvent.ErrorMessage);

            if (streamEvent.IsDone)
            {
                sawDone = true;
                break;
            }

            if (streamEvent.FinishReason is not null)
                finishReason = streamEvent.FinishReason;

            if (string.IsNullOrEmpty(streamEvent.TextDelta))
                continue;

            var filtered = thinkFilter.Process(streamEvent.TextDelta);
            if (filtered.Length == 0)
                continue;

            sb.Append(filtered);
            onTextUpdated?.Invoke(sb.ToString());
        }

        var remaining = thinkFilter.Flush();
        if (remaining.Length > 0)
        {
            sb.Append(remaining);
            onTextUpdated?.Invoke(sb.ToString());
        }

        var completion = IndexTranslateProtocol.EvaluateStreamCompletion(
            hasVisibleText: sb.Length > 0,
            sawDone,
            finishReason,
            hasUnclosedThink: thinkFilter.IsInThink);

        switch (completion)
        {
            case StreamCompletionKind.Success:
                return sb.ToString();

            case StreamCompletionKind.TruncatedLength:
                if (!isValidation)
                {
                    Context.Logger.LogWarning("Index-Translate output truncated due to finish_reason=length");
                    ShowWarningSafe(GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_FinishReason_Length",
                        "输出已达到最大长度限制，译文可能不完整；可在模型参数中调大或关闭 Max Tokens。"));
                }
                return sb.ToString();

            case StreamCompletionKind.IncompleteStream:
                Context.Logger.LogWarning("Index-Translate stream ended without finish_reason or [DONE]");
                throw new IndexTranslateIncompleteStreamException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_IncompleteStream",
                        "流式响应提前中断，译文可能不完整，请重试"));

            case StreamCompletionKind.ContentFilterEmpty:
                throw new InvalidOperationException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_FinishReason_ContentFilter",
                        "输出内容触发安全过滤，未返回译文"));

            case StreamCompletionKind.ContentFilterPartial:
                Context.Logger.LogWarning("Index-Translate output interrupted by finish_reason=content_filter after partial text");
                throw new InvalidOperationException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_FinishReason_ContentFilterPartial",
                        "输出内容触发安全过滤，译文已中断且不完整"));

            case StreamCompletionKind.LengthNoOutput:
                throw new InvalidOperationException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_FinishReason_LengthNoOutput",
                        "输出已达到最大长度限制，未返回译文；可在模型参数中调大或关闭 Max Tokens。"));

            case StreamCompletionKind.AbnormalFinishReason:
                Context.Logger.LogWarning("Index-Translate terminated with unexpected finish_reason={FinishReason}", finishReason);
                throw new InvalidOperationException(string.Format(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_FinishReason_Abnormal",
                        "模型异常中止输出（{0}），译文可能不完整"),
                    finishReason));

            case StreamCompletionKind.UnclosedThinkNoOutput:
                throw new InvalidOperationException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_UnclosedThinkNoOutput",
                        "思考过程未正常结束，未返回译文"));

            default:
                throw new InvalidOperationException(
                    GetLocalized(
                        "STranslate_Plugin_Translate_IndexTranslate_NoTextOutput",
                        "接口未返回任何文本内容"));
        }
    }

    private void ShowWarningSafe(string message)
    {
        const int warningDurationMs = 4500;

        try
        {
            var snackbar = Context.Snackbar;
            if (snackbar is null)
                return;

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
            {
                _ = dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        snackbar.ShowWarning(message, warningDurationMs);
                    }
                    catch (Exception ex)
                    {
                        Context.Logger.LogDebug(ex, "Failed to display Index-Translate truncation warning snackbar");
                    }
                });
                return;
            }

            snackbar.ShowWarning(message, warningDurationMs);
        }
        catch (Exception ex)
        {
            Context.Logger.LogDebug(ex, "Failed to display Index-Translate truncation warning snackbar");
        }
    }

    private string GetLocalized(string key, string fallback)
    {
        var value = Context.GetTranslation(key);
        if (!string.IsNullOrWhiteSpace(value) && !string.Equals(value, key, StringComparison.Ordinal))
            return value;

        try
        {
            if (Application.Current?.TryFindResource(key) is string resource &&
                !string.IsNullOrWhiteSpace(resource))
            {
                return resource;
            }
        }
        catch
        {
            // Ignore resource lookup errors outside WPF UI context
        }

        return fallback;
    }
}
