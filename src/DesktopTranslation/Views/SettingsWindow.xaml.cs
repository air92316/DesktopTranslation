using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopTranslation.Helpers;
using DesktopTranslation.Models;
using DesktopTranslation.Services;
using DesktopTranslation.Services.Llm;

namespace DesktopTranslation.Views;

public partial class SettingsWindow : Window
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);

    private readonly SettingsService _settingsService;
    private readonly Action<AppSettings> _onSettingsApplied;
    private AppSettings? _loadedSnapshot;
    private AppSettings _workingSettings = new();
    private bool _allowClose;
    private bool _closePromptOpen;
    private bool _saveFeedbackInProgress;
    private bool _suppressProviderEvents;
    private bool _modelIsImplicitDefault;
    private CancellationTokenSource? _testCts;

    public SettingsWindow(SettingsService settingsService, Action<AppSettings> onSettingsApplied)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _onSettingsApplied = onSettingsApplied;
        LoadSettings();
        UiScale.ApplyToDialog(this, _workingSettings.UiScale);
    }

    /// <summary>For a user who wants to switch to the LLM and only has to fill in the key.</summary>
    public void SelectLlm()
    {
        var hadChanges = IsDirty();
        RbLlm.IsChecked = true;
        if (!hadChanges)
            _loadedSnapshot = ReadCurrentSettings(); // closing the page again must not ask whether to save this

        TxtApiKey.BringIntoView();
        TxtApiKey.Focus();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 1)
            DragMove();
    }

    private void LoadSettings()
    {
        var settings = _settingsService.Load();
        _workingSettings = settings;

        _suppressProviderEvents = true;
        try
        {
            RbFree.IsChecked = settings.Engine == TranslationService.FreeEngineKey;
            RbLlm.IsChecked = settings.Engine == TranslationService.LlmEngineKey;

            CbProvider.SelectedIndex = settings.LlmProvider switch
            {
                "openai" => 1,
                "gemini" => 2,
                _ => 0,
            };

            ApplyProviderUi(settings.LlmProvider, settings);

            TxtBaseUrl.Text = settings.LlmBaseUrl;
            SliderTemperature.Value = settings.LlmTemperature;
            SliderMaxTokens.Value = settings.LlmMaxTokens;
            TxtTemperatureValue.Text = Math.Round(settings.LlmTemperature, 1).ToString("F1");
            TxtMaxTokensValue.Text = ((int)settings.LlmMaxTokens).ToString();

            ChkAutoStart.IsChecked = settings.AutoStart;
            ChkAutoUpdate.IsChecked = settings.AutoUpdateEnabled;
            SliderInterval.Value = settings.DoubleTapInterval;
            SliderSpeed.Value = settings.TtsSpeed;

            var themeIndex = settings.Theme switch
            {
                "light" => 1,
                "dark" => 2,
                _ => 0,
            };
            CbTheme.SelectedIndex = themeIndex;
        }
        finally
        {
            _suppressProviderEvents = false;
        }

        // snapshot after UI values are set; ReadCurrentSettings must see the same state
        var normalized = ReadCurrentSettings();
        _loadedSnapshot = normalized;
        _workingSettings = normalized;
    }

    private void ApplyProviderUi(string provider, AppSettings settings)
    {
        var rawModels = LlmModelCatalog.GetModels(provider);
        var defaultId = LlmModelCatalog.GetDefault(provider);
        var displayModels = BuildDisplayList(rawModels, defaultId);
        CbModel.ItemsSource = displayModels;

        var selectedModelId = settings.LlmModel ?? string.Empty;
        _modelIsImplicitDefault = false;

        if (displayModels.Count == 0)
        {
            CbModel.SelectedIndex = -1;
            TxtCustomModel.Visibility = Visibility.Collapsed;
            TxtCustomModel.Text = string.Empty;
        }
        else if (string.IsNullOrEmpty(selectedModelId))
        {
            // implicit default: keep settings.LlmModel == "" so engine can fallback
            CbModel.SelectedItem = displayModels[0];
            _modelIsImplicitDefault = true;
            TxtCustomModel.Visibility = Visibility.Collapsed;
            TxtCustomModel.Text = string.Empty;
        }
        else
        {
            LlmModelEntry? match = null;
            foreach (var entry in displayModels)
            {
                if (!entry.IsCustom && string.Equals(entry.Id, selectedModelId, StringComparison.Ordinal))
                {
                    match = entry;
                    break;
                }
            }

            if (match is not null)
            {
                CbModel.SelectedItem = match;
                TxtCustomModel.Visibility = Visibility.Collapsed;
                TxtCustomModel.Text = string.Empty;
            }
            else
            {
                LlmModelEntry? customEntry = null;
                foreach (var entry in displayModels)
                {
                    if (entry.IsCustom)
                    {
                        customEntry = entry;
                        break;
                    }
                }

                if (customEntry is not null)
                {
                    CbModel.SelectedItem = customEntry;
                    TxtCustomModel.Visibility = Visibility.Visible;
                    TxtCustomModel.Text = selectedModelId;
                }
                else
                {
                    CbModel.SelectedItem = displayModels[0];
                    _modelIsImplicitDefault = true;
                    TxtCustomModel.Visibility = Visibility.Collapsed;
                    TxtCustomModel.Text = string.Empty;
                }
            }
        }

        TxtApiKey.Password = SettingsService.GetEffectiveApiKey(settings, provider);
        PnlBaseUrl.Visibility = provider == "openai" ? Visibility.Visible : Visibility.Collapsed;
        PnlTemperature.Visibility = provider == "openai" ? Visibility.Visible : Visibility.Collapsed;
        TxtCreditsHint.Visibility = provider == "claude" ? Visibility.Visible : Visibility.Collapsed;
        TxtMaxTokensHint.Text = provider == "openai"
            ? "翻譯長文時會自動加大；填了 Base URL 則照這裡的數字。"
            : "翻譯長文時會自動加大。";
    }

    private static List<LlmModelEntry> BuildDisplayList(IReadOnlyList<LlmModelEntry> raw, string defaultId)
    {
        var list = new List<LlmModelEntry>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            var entry = raw[i];
            if (i == 0 && !entry.IsCustom && !string.IsNullOrEmpty(defaultId))
            {
                list.Add(entry with { DisplayName = $"使用預設 ({defaultId})" });
            }
            else
            {
                list.Add(entry);
            }
        }
        return list;
    }

    private static string GetSelectedProvider(System.Windows.Controls.ComboBox provider)
    {
        var tag = (provider.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        return tag switch
        {
            "openai" => "openai",
            "gemini" => "gemini",
            _ => "claude",
        };
    }

    private string GetSelectedModelId()
    {
        if (CbModel.SelectedItem is not LlmModelEntry entry)
            return string.Empty;

        if (entry.IsCustom)
            return TxtCustomModel.Text.Trim();

        // first non-custom item is the implicit-default slot; preserve "" in settings so engine can fallback
        if (_modelIsImplicitDefault)
            return string.Empty;

        return entry.Id;
    }

    private AppSettings ReadCurrentSettings() => ApplyInputTo(_workingSettings);

    /// <summary>Sets everything this window can change and leaves the rest of <paramref name="settings"/> alone.</summary>
    private AppSettings ApplyInputTo(AppSettings settings)
    {
        // _workingSettings carries per-provider keys captured during provider switches.
        // _loadedSnapshot is the post-normalize baseline used by IsDirty comparison only.
        var baseline = _workingSettings;
        var themeTag = (CbTheme.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "system";
        var provider = GetSelectedProvider(CbProvider);
        var modelId = GetSelectedModelId();
        var apiKey = TxtApiKey.Password.Trim();

        var withApiKey = settings with
        {
            ApiKey = apiKey,
            ClaudeApiKey = provider == "claude" ? apiKey : baseline.ClaudeApiKey,
            OpenAiApiKey = provider == "openai" ? apiKey : baseline.OpenAiApiKey,
            GeminiApiKey = provider == "gemini" ? apiKey : baseline.GeminiApiKey,
        };

        return withApiKey with
        {
            Engine = RbLlm.IsChecked == true ? TranslationService.LlmEngineKey : TranslationService.FreeEngineKey,
            LlmProvider = provider,
            LlmModel = modelId,
            LlmBaseUrl = TxtBaseUrl.Text.Trim(),
            LlmTemperature = Math.Round(SliderTemperature.Value, 1),
            LlmMaxTokens = (int)SliderMaxTokens.Value,
            AutoStart = ChkAutoStart.IsChecked == true,
            AutoUpdateEnabled = ChkAutoUpdate.IsChecked == true,
            DoubleTapInterval = (int)SliderInterval.Value,
            TtsSpeed = Math.Round(SliderSpeed.Value, 1),
            Theme = themeTag,
        };
    }

    private bool IsDirty()
    {
        if (_loadedSnapshot is null) return false;
        return ReadCurrentSettings() != _loadedSnapshot;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        await SaveAndCloseAsync();
    }

    private async Task SaveAndCloseAsync()
    {
        if (RbLlm.IsChecked == true && TxtApiKey.Password.Trim().Length == 0)
        {
            SelectLlm();
            SetTestStatus($"還沒填 {SelectedProviderName} 的 API Key；沒有的話請改選「免費翻譯」", "ErrorBrush");
            return;
        }
        if (!CheckBaseUrl())
            return;

        try
        {
            // The translation window saves its position and languages while this one is open.
            var updated = _settingsService.Update(ApplyInputTo);
            AutoStartService.SetEnabled(updated.AutoStart);
            _onSettingsApplied(updated);
            _loadedSnapshot = ReadCurrentSettings();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SETTINGS] Save failed: {ex}");
            System.Windows.MessageBox.Show(
                this,
                $"設定儲存失敗：{ex.Message}\n\n請確認設定資料夾可寫入後再試一次。",
                "儲存失敗",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return; // stay open so the user does not lose their edits
        }

        await ShowSaveSuccessAsync();

        _allowClose = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        // A connection test may still be running; don't let it outlive the window.
        _testCts?.Cancel();
        _testCts?.Dispose();
        _testCts = null;
        base.OnClosed(e);
    }

    private async Task ShowSaveSuccessAsync()
    {
        _saveFeedbackInProgress = true;

        var originalContent = BtnSave.Content;
        var originalBackground = BtnSave.Background;
        var originalForeground = BtnSave.Foreground;
        BtnSave.IsEnabled = false;

        try
        {
            var successBrush =
                TryFindResource("SuccessBrush") as System.Windows.Media.Brush ??
                System.Windows.Media.Brushes.SeaGreen;
            var textInverseBrush =
                TryFindResource("TextInverseBrush") as System.Windows.Media.Brush ??
                System.Windows.Media.Brushes.White;

            BtnSave.Content = "\u2713 已儲存";
            BtnSave.Background = successBrush;
            BtnSave.Foreground = textInverseBrush;

            await Task.Delay(1500);
        }
        finally
        {
            BtnSave.Content = originalContent;
            BtnSave.ClearValue(System.Windows.Controls.Button.BackgroundProperty);
            BtnSave.ClearValue(System.Windows.Controls.Button.ForegroundProperty);
            BtnSave.ClearValue(UIElement.IsEnabledProperty);
            _saveFeedbackInProgress = false;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        // Allow programmatic close after Save success or explicit discard
        if (_allowClose)
        {
            base.OnClosing(e);
            return;
        }

        // Block close while the save-success animation is still running
        if (_saveFeedbackInProgress)
        {
            e.Cancel = true;
            return;
        }

        // Prevent MessageBox re-entry while a dirty prompt is already open
        if (_closePromptOpen)
        {
            e.Cancel = true;
            return;
        }

        if (!IsDirty())
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        _closePromptOpen = true;

        MessageBoxResult result;
        try
        {
            result = System.Windows.MessageBox.Show(
                this,
                "設定已變更但尚未儲存。\n\n是：儲存並關閉\n否：放棄變更並關閉\n取消：返回設定視窗",
                "尚未儲存的設定",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning,
                MessageBoxResult.Yes);
        }
        finally
        {
            _closePromptOpen = false;
        }

        switch (result)
        {
            case MessageBoxResult.Yes:
                await SaveAndCloseAsync();
                break;
            case MessageBoxResult.No:
                e.Cancel = false; // lets this closing go on; WPF does not allow another Close() in the middle of it
                break;
            // Cancel: stay open, e.Cancel already set true
        }
    }

    private void SliderInterval_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtIntervalValue != null)
            TxtIntervalValue.Text = ((int)e.NewValue).ToString();
    }

    private void SliderSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtSpeedValue != null)
            TxtSpeedValue.Text = Math.Round(e.NewValue, 1).ToString("F1");
    }

    private void CbProvider_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressProviderEvents) return;
        if (_loadedSnapshot is null) return;

        var provider = GetSelectedProvider(CbProvider);
        _workingSettings = SwitchProvider(_workingSettings, TxtApiKey.Password.Trim(), provider, _loadedSnapshot);

        _suppressProviderEvents = true;
        try
        {
            ApplyProviderUi(provider, _workingSettings);
        }
        finally
        {
            _suppressProviderEvents = false;
        }

        if (TxtTestStatus is not null) TxtTestStatus.Text = "";
    }

    /// <summary>
    /// The key in the field stays with the provider it was typed for, also when it was cleared. The new provider
    /// starts with its own key and model: those of the previous one would only make its requests fail.
    /// </summary>
    internal static AppSettings SwitchProvider(AppSettings working, string typedKey, string provider, AppSettings loaded)
    {
        var withTypedKey = working.LlmProvider switch
        {
            "openai" => working with { OpenAiApiKey = typedKey },
            "gemini" => working with { GeminiApiKey = typedKey },
            _ => working with { ClaudeApiKey = typedKey },
        };
        return withTypedKey with
        {
            LlmProvider = provider,
            LlmModel = provider == loaded.LlmProvider ? loaded.LlmModel : "",
            ApiKey = "", // GetEffectiveApiKey would offer it to a provider that has no key yet
        };
    }

    private void CbModel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressProviderEvents) return;

        // any explicit user selection drops the implicit-default flag
        _modelIsImplicitDefault = false;

        if (CbModel.SelectedItem is LlmModelEntry entry && entry.IsCustom)
        {
            TxtCustomModel.Visibility = Visibility.Visible;
            TxtCustomModel.Focus();
        }
        else
        {
            TxtCustomModel.Visibility = Visibility.Collapsed;
        }
    }

    private void SliderTemperature_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtTemperatureValue != null)
            TxtTemperatureValue.Text = Math.Round(e.NewValue, 1).ToString("F1");
    }

    private void SliderMaxTokens_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtMaxTokensValue != null)
            TxtMaxTokensValue.Text = ((int)e.NewValue).ToString();
    }

    private void ResetAdvanced_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new AppSettings();
        SliderTemperature.Value = defaults.LlmTemperature;
        SliderMaxTokens.Value = defaults.LlmMaxTokens;
    }

    private string SelectedProviderName => LlmModelCatalog.GetProviderName(GetSelectedProvider(CbProvider));

    private void GetApiKey_Click(object sender, RoutedEventArgs e)
    {
        var page = GetSelectedProvider(CbProvider) switch
        {
            "openai" => "https://platform.openai.com/api-keys",
            "gemini" => "https://aistudio.google.com/apikey",
            _ => "https://platform.claude.com/keys/api-keys",
        };
        Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
    }

    /// <summary>Tells the user when the Base URL cannot work, instead of letting every translation fail later.</summary>
    private bool CheckBaseUrl()
    {
        if (GetSelectedProvider(CbProvider) != "openai" || IsUsableBaseUrl(TxtBaseUrl.Text.Trim()))
            return true;

        TxtBaseUrl.Focus();
        SetTestStatus("Base URL 要以 https:// 或 http:// 開頭", "ErrorBrush");
        return false;
    }

    /// <summary>Empty stands for OpenAI itself. "localhost:11434/v1" is a valid URI too, but one with the scheme "localhost".</summary>
    internal static bool IsUsableBaseUrl(string url) =>
        url.Length == 0 || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http");

    private async void TestConnection_Click(object sender, RoutedEventArgs e)
    {
        if (!CheckBaseUrl())
            return;

        _testCts?.Cancel();
        _testCts?.Dispose();
        _testCts = new CancellationTokenSource(TestTimeout);
        var ct = _testCts.Token;

        var current = ReadCurrentSettings();
        var effectiveKey = SettingsService.GetEffectiveApiKey(current, current.LlmProvider);
        if (string.IsNullOrWhiteSpace(effectiveKey))
        {
            SetTestStatus("請先輸入 API Key", "TextSecondaryBrush");
            return;
        }

        var origContent = BtnTestConnection.Content;
        BtnTestConnection.IsEnabled = false;
        BtnTestConnection.Content = "測試中…";
        SetTestStatus($"正在連線到 {SelectedProviderName}…", "TextSecondaryBrush");

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var engine = new LlmTranslateEngine(
                current.LlmProvider, effectiveKey, current.LlmModel,
                current.LlmBaseUrl, current.LlmTemperature, current.LlmMaxTokens);

            var result = await engine.TranslateAsync("你好", "en", ct: ct);
            stopwatch.Stop();

            if (result.IsSuccess)
            {
                var next = RbLlm.IsChecked == true ? "" : "。要用它翻譯，請在最上面改選「AI 翻譯」再儲存";
                SetTestStatus($"✓ 成功（{stopwatch.ElapsedMilliseconds} ms）{next}", "SuccessBrush");
            }
            else
            {
                SetTestStatus(DescribeFailure(result.ErrorKind, current, result.ErrorMessage), "ErrorBrush");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            SetTestStatus(DescribeFailure(ErrorKind.Timeout, current), "ErrorBrush");
        }
        catch (Exception ex)
        {
            SetTestStatus(DescribeFailure(ErrorKind.Unknown, current, ex.GetType().Name), "ErrorBrush");
        }
        finally
        {
            BtnTestConnection.IsEnabled = true;
            BtnTestConnection.Content = origContent;
        }
    }

    private void SetTestStatus(string text, string brushKey)
    {
        TxtTestStatus.Text = text;
        TxtTestStatus.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        TxtTestStatus.BringIntoView();
    }

    private static string DescribeFailure(ErrorKind kind, AppSettings settings, string? details = null)
    {
        var hasOwnAddress = settings.LlmProvider == "openai" && settings.LlmBaseUrl.Length > 0;
        var advice = kind switch
        {
            ErrorKind.Network or ErrorKind.Timeout => hasOwnAddress ? "，請檢查網路和 Base URL" : "，請檢查網路",
            ErrorKind.Model => hasOwnAddress ? "，請檢查模型名稱和 Base URL" : "，請換一個",
            ErrorKind.Unknown => $"（{details}）" + (hasOwnAddress ? "，請檢查模型名稱和 Base URL" : ""),
            _ => "",
        };
        return "✗ " + ErrorTexts.Describe(kind, LlmModelCatalog.GetProviderName(settings.LlmProvider)) + advice;
    }
}
