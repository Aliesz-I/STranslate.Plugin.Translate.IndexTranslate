namespace STranslate.Plugin.Translate.IndexTranslate;

/// <summary>
/// 由“接口”配置推导实际请求地址。
/// 规则：留空使用官方地址 https://index-translate.bilibili.com/v1；
/// 不以 /chat/completions 结尾时自动补全（根路径补 /v1/chat/completions，其余补 /chat/completions）；
/// 以 # 结尾时强制原样使用。
/// </summary>
internal static class IndexTranslateUrl
{
    internal const string DefaultUrl = "https://index-translate.bilibili.com/v1";
    internal const string HomeUrl = "https://index-translate.bilibili.com/site/home.html";

    private const string ChatPath = "/chat/completions";
    private const string V1ChatPath = "/v1/chat/completions";
    private const string ModelsPath = "/models";
    private const string V1ModelsPath = "/v1/models";

    internal static string BuildChatUrl(string? url)
    {
        var input = url?.Trim() ?? string.Empty;

        var forced = input.EndsWith('#');
        if (forced)
            input = input.TrimEnd('#').TrimEnd();

        if (input.Length == 0)
        {
            input = DefaultUrl;
            forced = false;
        }

        try
        {
            var builder = new UriBuilder(input);

            if (!forced)
            {
                var path = builder.Path.TrimEnd('/');
                if (!path.EndsWith(ChatPath, StringComparison.OrdinalIgnoreCase))
                {
                    builder.Path = string.IsNullOrEmpty(path)
                        ? V1ChatPath
                        : path + ChatPath;
                }
            }

            return builder.Uri.ToString();
        }
        catch
        {
            return input;
        }
    }

    internal static string BuildModelsUrl(string? url)
    {
        var chatUrl = BuildChatUrl(url);
        try
        {
            var builder = new UriBuilder(chatUrl) { Fragment = string.Empty };
            var path = builder.Path.TrimEnd('/');

            builder.Path = path.EndsWith(ChatPath, StringComparison.OrdinalIgnoreCase)
                ? path[..^ChatPath.Length] + ModelsPath
                : V1ModelsPath;

            return builder.Uri.ToString();
        }
        catch
        {
            return $"{DefaultUrl}{ModelsPath}";
        }
    }
}
