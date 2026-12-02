using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace STranslate.Plugin.Translate.IndexTranslate.ViewModel;

public partial class SettingsViewModel : ObservableObject, IDisposable
{
    private const int FetchModelsResultDurationMs = 4000;
    private const int MaxInlineErrorDetailLength = 120;

    private static readonly JsonSerializerOptions TermExportJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPluginContext _context;
    private readonly Settings _settings;
    private bool _isUpdating;
    private bool _disposed;
    private int _fetchModelsResultVersion;

    public Main Main { get; }

    public SettingsViewModel(IPluginContext context, Settings settings, Main main)
    {
        _context = context;
        _settings = settings;
        Main = main;

        Url = _settings.Url;
        ApiKey = _settings.ApiKey;
        Model = _settings.Model;
        Models = new ObservableCollection<string>(_settings.Models);
        Thinking = _settings.Thinking;
        Temperature = _settings.Temperature;
        SendMaxTokens = _settings.SendMaxTokens;
        MaxTokens = _settings.MaxTokens;
        EnableTargetSyllables = _settings.EnableTargetSyllables;
        TargetSyllables = _settings.TargetSyllables;
        IsEnableTerms = _settings.IsEnableTerms;
        Terms = new ObservableCollection<Term>(_settings.Terms);

        foreach (var term in Terms)
            term.PropertyChanged += OnTermPropertyChanged;

        PropertyChanged += OnPropertyChanged;
        Models.CollectionChanged += OnModelsCollectionChanged;
        Terms.CollectionChanged += OnTermsCollectionChanged;
    }

    [ObservableProperty] public partial string ValidateResult { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsValidateError { get; set; }
    [ObservableProperty] public partial string ValidateDetail { get; set; } = string.Empty;
    [ObservableProperty] public partial string ValidateDetailFull { get; set; } = string.Empty;

    [ObservableProperty] public partial string FetchModelsResult { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsFetchModelsError { get; set; }

    [ObservableProperty] public partial string Url { get; set; }
    [ObservableProperty] public partial string ApiKey { get; set; }
    [ObservableProperty] public partial string? Model { get; set; }
    [ObservableProperty] public partial ObservableCollection<string> Models { get; set; }

    [ObservableProperty] public partial bool Thinking { get; set; }
    [ObservableProperty] public partial double Temperature { get; set; }
    [ObservableProperty] public partial bool SendMaxTokens { get; set; }
    [ObservableProperty] public partial int MaxTokens { get; set; }

    [ObservableProperty] public partial bool EnableTargetSyllables { get; set; }
    [ObservableProperty] public partial int TargetSyllables { get; set; }

    [ObservableProperty] public partial bool IsEnableTerms { get; set; }
    public ObservableCollection<Term> Terms { get; }

    /// <summary>
    /// 输入框下方展示的实际请求地址，与翻译时共用同一套补全规则
    /// </summary>
    public string FinalUrl => IndexTranslateUrl.BuildChatUrl(Url);

    /// <summary>
    /// 当前选中模型是否为 Index-Homura 系列（控制目标音节数设置项的可见性）
    /// </summary>
    public bool IsHomuraModel => IndexTranslateProtocol.IsHomuraModel(Model);

    partial void OnUrlChanged(string value) => OnPropertyChanged(nameof(FinalUrl));

    partial void OnModelChanged(string? value) => OnPropertyChanged(nameof(IsHomuraModel));

    partial void OnFetchModelsResultChanged(string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        _ = ClearFetchModelsResultLaterAsync(++_fetchModelsResultVersion);
    }

    private async Task ClearFetchModelsResultLaterAsync(int version)
    {
        await Task.Delay(FetchModelsResultDurationMs);

        if (!_disposed && version == _fetchModelsResultVersion)
        {
            FetchModelsResult = string.Empty;
            IsFetchModelsError = false;
        }
    }

    private void OnModelsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Add or
                        NotifyCollectionChangedAction.Remove or
                        NotifyCollectionChangedAction.Replace or
                        NotifyCollectionChangedAction.Reset)
        {
            _settings.Models = [.. Models];
            _context.SaveSettingStorage<Settings>();
        }
    }

    private void OnTermPropertyChanged(object? sender, PropertyChangedEventArgs e) => SaveTerms();

    private void OnTermsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (var item in e.NewItems.OfType<Term>())
                item.PropertyChanged += OnTermPropertyChanged;
        }

        if (e.OldItems is not null)
        {
            foreach (var item in e.OldItems.OfType<Term>())
                item.PropertyChanged -= OnTermPropertyChanged;
        }

        SaveTerms();
    }

    private void SaveTerms()
    {
        _settings.Terms = [.. Terms];
        _context.SaveSettingStorage<Settings>();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Url):
                _settings.Url = Url;
                break;
            case nameof(ApiKey):
                _settings.ApiKey = ApiKey;
                break;
            case nameof(Model):
                _settings.Model = Model ?? string.Empty;
                break;
            case nameof(Thinking):
                _settings.Thinking = Thinking;
                break;
            case nameof(Temperature):
                _settings.Temperature = Math.Round(Math.Clamp(Temperature, 0.0, 2.0), 1);
                break;
            case nameof(SendMaxTokens):
                _settings.SendMaxTokens = SendMaxTokens;
                break;
            case nameof(MaxTokens):
                _settings.MaxTokens = Math.Max(1, MaxTokens);
                break;
            case nameof(EnableTargetSyllables):
                _settings.EnableTargetSyllables = EnableTargetSyllables;
                break;
            case nameof(TargetSyllables):
                _settings.TargetSyllables = Math.Clamp(TargetSyllables, 1, 500);
                break;
            case nameof(IsEnableTerms):
                _settings.IsEnableTerms = IsEnableTerms;
                break;
            default:
                return;
        }

        _context.SaveSettingStorage<Settings>();
    }

    [RelayCommand]
    private void AddModel(string? model)
    {
        var trimmed = model?.Trim();
        if (_isUpdating || string.IsNullOrEmpty(trimmed))
            return;

        if (Models.Contains(trimmed))
        {
            if (Model != trimmed)
                Model = trimmed;
            return;
        }

        using var _ = new UpdateGuard(this);

        Models.Add(trimmed);
        Model = trimmed;
    }

    [RelayCommand]
    private void DeleteModel(string? model)
    {
        if (_isUpdating || string.IsNullOrEmpty(model) || !Models.Contains(model))
            return;

        using var _ = new UpdateGuard(this);

        if (Model == model)
            Model = Models.Count > 1 ? Models.First(m => m != model) : string.Empty;

        Models.Remove(model);
    }

    [RelayCommand]
    public async Task FetchModelsAsync()
    {
        FetchModelsResult = string.Empty;
        IsFetchModelsError = false;

        try
        {
            var option = new Options
            {
                Headers = IndexTranslateProtocol.CreateHeaders(_settings.ApiKey, isStream: false)
            };

            var resp = await _context.HttpService.GetAsync(IndexTranslateUrl.BuildModelsUrl(_settings.Url), option);
            var remoteModels = IndexTranslateProtocol.ParseTextModels(resp);

            var added = remoteModels
                .Where(id => !Models.Contains(id))
                .ToList();

            if (added.Count == 0)
            {
                IsFetchModelsError = false;
                FetchModelsResult = GetLocalized("STranslate_Plugin_Translate_IndexTranslate_FetchModels_UpToDate", "没有新模型");
                return;
            }

            Models.CollectionChanged -= OnModelsCollectionChanged;
            try
            {
                foreach (var id in added)
                    Models.Add(id);
            }
            finally
            {
                Models.CollectionChanged += OnModelsCollectionChanged;
            }

            _settings.Models = [.. Models];
            _context.SaveSettingStorage<Settings>();

            IsFetchModelsError = false;
            FetchModelsResult = string.Format(
                GetLocalized("STranslate_Plugin_Translate_IndexTranslate_FetchModels_Added", "已添加 {0} 个模型"),
                added.Count);
        }
        catch (Exception ex)
        {
            IsFetchModelsError = true;
            FetchModelsResult = GetLocalized("STranslate_Plugin_Translate_IndexTranslate_FetchModels_Failed", "获取失败");
            _context.Logger.LogError(ex, "Fetch Index-Translate models failed");
        }
    }

    [RelayCommand]
    private void EditPrompt()
    {
        var dialog = _context.GetPromptEditWindow(Main.Prompts);

        if (dialog.ShowDialog() == true)
        {
            _settings.Prompts = [.. Main.Prompts.Select(p => p.Clone())];
            _context.SaveSettingStorage<Settings>();

            Main.SelectedPrompt = Main.Prompts.FirstOrDefault(p => p.IsEnabled);
        }
    }

    [RelayCommand]
    private void TermsAdd()
    {
        Terms.Add(new Term
        {
            SourceText = string.Empty,
            TargetText = string.Empty
        });
    }

    [RelayCommand]
    private void TermsDelete(IList? selectedItems)
    {
        if (selectedItems is null || selectedItems.Count == 0)
            return;

        var toRemove = selectedItems.OfType<Term>().ToList();
        if (toRemove.Count == 0)
            return;

        Terms.CollectionChanged -= OnTermsCollectionChanged;
        try
        {
            foreach (var item in toRemove)
            {
                item.PropertyChanged -= OnTermPropertyChanged;
                Terms.Remove(item);
            }
        }
        finally
        {
            Terms.CollectionChanged += OnTermsCollectionChanged;
        }

        SaveTerms();
    }

    [RelayCommand]
    private void TermsClear()
    {
        if (Terms.Count == 0)
            return;

        ReplaceTerms([]);
    }

    [RelayCommand]
    private void TermsExport()
    {
        try
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                FileName = "index_translate_terms.json",
                DefaultExt = "json"
            };

            if (saveFileDialog.ShowDialog() != true)
                return;

            var json = JsonSerializer.Serialize(Terms, TermExportJsonOptions);
            File.WriteAllText(saveFileDialog.FileName, json, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            _context.Logger.LogError(ex, "Failed to export Index-Translate terms");
        }
    }

    [RelayCommand]
    private void TermsImport()
    {
        try
        {
            var openFileDialog = new OpenFileDialog
            {
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                Multiselect = false
            };

            if (openFileDialog.ShowDialog() != true)
                return;

            var json = File.ReadAllText(openFileDialog.FileName, Encoding.UTF8);
            var imported = ParseImportedTerms(json);
            if (imported is not null)
                ReplaceTerms(imported);
        }
        catch (Exception ex)
        {
            _context.Logger.LogError(ex, "Failed to import Index-Translate terms");
        }
    }

    [RelayCommand]
    public async Task ValidateAsync()
    {
        ValidateResult = string.Empty;
        ValidateDetail = string.Empty;
        ValidateDetailFull = string.Empty;
        IsValidateError = false;

        try
        {
            await Main.ValidateApiAsync();

            IsValidateError = false;
            ValidateDetail = string.Empty;
            ValidateDetailFull = string.Empty;
            ValidateResult = _context.GetTranslation("ValidationSuccess");
        }
        catch (Exception ex)
        {
            var detail = IndexTranslateProtocol.FormatErrorMessage(ex, _context, _settings.ApiKey);
            var singleLine = detail.Replace("\r", " ").Replace("\n", " ").Trim();

            IsValidateError = true;
            ValidateDetailFull = detail;
            ValidateDetail = singleLine.Length > MaxInlineErrorDetailLength
                ? singleLine[..MaxInlineErrorDetailLength] + "..."
                : singleLine;
            ValidateResult = _context.GetTranslation("ValidationFailure");
            _context.Logger.LogError(ex, _context.GetTranslation("ValidationFailure"));
        }
    }

    private void ReplaceTerms(IEnumerable<Term> newTerms)
    {
        Terms.CollectionChanged -= OnTermsCollectionChanged;
        try
        {
            foreach (var existing in Terms)
                existing.PropertyChanged -= OnTermPropertyChanged;

            Terms.Clear();

            foreach (var item in newTerms)
            {
                item.PropertyChanged += OnTermPropertyChanged;
                Terms.Add(item);
            }
        }
        finally
        {
            Terms.CollectionChanged += OnTermsCollectionChanged;
        }

        SaveTerms();
    }

    /// <summary>
    /// 兼容数组格式 [{"SourceText":"...","TargetText":"..."}] 与键值对象格式 {"原文":"译文"}
    /// </summary>
    private static List<Term>? ParseImportedTerms(string json)
    {
        var root = JsonNode.Parse(json);
        if (root is JsonArray array)
        {
            var list = new List<Term>();
            foreach (var node in array)
            {
                if (node is not JsonObject obj)
                    continue;

                var src = GetJsonStringIgnoreCase(obj, "SourceText", "source", "src");
                var tgt = GetJsonStringIgnoreCase(obj, "TargetText", "target", "tgt");
                if (string.IsNullOrWhiteSpace(src) && string.IsNullOrWhiteSpace(tgt))
                    continue;

                list.Add(new Term
                {
                    SourceText = src,
                    TargetText = tgt
                });
            }
            return list;
        }

        if (root is JsonObject map)
        {
            var list = new List<Term>();
            foreach (var kv in map)
            {
                if (string.IsNullOrWhiteSpace(kv.Key))
                    continue;

                list.Add(new Term
                {
                    SourceText = kv.Key,
                    TargetText = kv.Value?.ToString() ?? string.Empty
                });
            }
            return list;
        }

        return null;
    }

    private static string GetJsonStringIgnoreCase(JsonObject obj, params string[] names)
    {
        foreach (var kv in obj)
        {
            foreach (var name in names)
            {
                if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                    return kv.Value?.ToString() ?? string.Empty;
            }
        }
        return string.Empty;
    }

    private string GetLocalized(string key, string fallback)
    {
        var translated = _context.GetTranslation(key);
        if (!string.IsNullOrWhiteSpace(translated) && !string.Equals(translated, key, StringComparison.Ordinal))
            return translated;

        return Application.Current?.TryFindResource(key) as string ?? fallback;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        PropertyChanged -= OnPropertyChanged;
        Models.CollectionChanged -= OnModelsCollectionChanged;
        Terms.CollectionChanged -= OnTermsCollectionChanged;

        foreach (var term in Terms)
            term.PropertyChanged -= OnTermPropertyChanged;
    }

    private readonly struct UpdateGuard : IDisposable
    {
        private readonly SettingsViewModel _viewModel;

        public UpdateGuard(SettingsViewModel viewModel)
        {
            _viewModel = viewModel;
            _viewModel._isUpdating = true;
        }

        public void Dispose() => _viewModel._isUpdating = false;
    }
}
