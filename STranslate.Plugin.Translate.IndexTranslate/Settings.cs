using CommunityToolkit.Mvvm.ComponentModel;

namespace STranslate.Plugin.Translate.IndexTranslate;

public class Settings
{
    public string Url { get; set; } = IndexTranslateUrl.DefaultUrl;

    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = DefaultModel;

    public List<string> Models { get; set; } = [.. DefaultModels];

    /// <summary>
    /// 是否开启思考模式；默认关闭（发送 chat_template_kwargs.enable_thinking = false）
    /// </summary>
    public bool Thinking { get; set; } = false;

    /// <summary>
    /// 采样温度，官方默认推荐 0.0
    /// </summary>
    public double Temperature { get; set; } = 0.0;

    /// <summary>
    /// 是否发送 max_tokens；默认关闭以交给服务端决定（长文模型建议保持关闭）
    /// </summary>
    public bool SendMaxTokens { get; set; } = false;

    public int MaxTokens { get; set; } = 4096;

    /// <summary>
    /// 仅选中 Index-Homura 系列模型时生效：是否启用目标音节数控制
    /// </summary>
    public bool EnableTargetSyllables { get; set; } = false;

    /// <summary>
    /// Index-Homura 目标音节数（1-500）
    /// </summary>
    public int TargetSyllables { get; set; } = 15;

    /// <summary>
    /// 是否启用自定义术语表（支持目标术语留空或与原文相同实现不译锁定）
    /// </summary>
    public bool IsEnableTerms { get; set; } = false;

    public List<Term> Terms { get; set; } = [];

    /// <summary>
    /// 瞬时故障（连接失败 / 超时 / 429 / 5xx）最大重试次数
    /// </summary>
    public int? MaxRetries { get; set; } = 2;

    public int RetryDelayMilliseconds { get; set; } = 1000;

    public List<Prompt> Prompts { get; set; } = CreateDefaultPrompts();

    public const string DefaultModel = "Index-Translate-35B-A3B";

    public static readonly IReadOnlyList<string> DefaultModels =
    [
        "Index-Translate-35B-A3B",
        "Index-Translate-9B",
        "Index-Translate-2B",
        "Index-Nailong-9B",
        "Index-Nailong-2B",
        "Index-Homura-9B",
        "Index-Homura-2B",
    ];

    public static List<Prompt> CreateDefaultPrompts() =>
    [
        new("标准翻译",
        [
            new PromptItem(
                "user",
                "请将以下$source文本翻译为$target，直接输出翻译结果，不要进行任何解释。\n\n$content"),
        ], true),
        new("保留格式",
        [
            new PromptItem(
                "user",
                "请将以下$source文本翻译为$target，并且严格遵循所有约束要求。\n\n【源文】\n$content\n\n【约束要求】\n1. 【硬性要求】严格保留源文中的所有格式标记与结构（包括 Markdown、JSON 键名、HTML 标签、代码块、变量与占位符）不变。\n2. 【注意】仅翻译自然语言文本内容，不要改动代码、链接或语法结构。\n\n只输出译文，不要有任何额外说明。"),
        ]),
        new("热梗口语",
        [
            new PromptItem(
                "user",
                "请将以下$source文本翻译为地道、自然的$target口语表达，并且严格遵循所有约束要求。\n\n【源文】\n$content\n\n【约束要求】\n1. 【注意】准确理解源文中的网络流行语、文化热梗、俚语与语气情绪，转化为目标语言母语者自然使用的地道表达，避免生硬直译。\n\n只输出译文，不要有任何额外说明。"),
        ]),
        new("长文连贯",
        [
            new PromptItem(
                "user",
                "请将以下$source长文本完整翻译为$target，并且严格遵循所有约束要求。\n\n【源文】\n$content\n\n【约束要求】\n1. 【硬性要求】完整翻译全部内容，不得遗漏、删减或自行续写，保持原有章节与段落结构。\n2. 【注意】结合全文语境，保持人名、地名与专业术语在前后文中的译法高度一致。\n\n只输出译文，不要有任何额外说明。"),
        ]),
    ];
}

public partial class Term : ObservableObject
{
    [ObservableProperty] public partial string SourceText { get; set; } = string.Empty;

    [ObservableProperty] public partial string TargetText { get; set; } = string.Empty;
}
