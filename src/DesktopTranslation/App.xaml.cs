using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using DesktopTranslation.Helpers;
using DesktopTranslation.Models;
using DesktopTranslation.Services;
using DesktopTranslation.Services.Llm;
using DesktopTranslation.Views;
using Microsoft.Win32;

namespace DesktopTranslation;

public partial class App : System.Windows.Application
{
    private const string ShowSignalName = @"Local\DesktopTranslation.Show";
    private static readonly TimeSpan FirstUpdateCheckDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(1);

    private readonly ClipboardService _clipboardService = new();
    private readonly TranslationService _translationService = new();
    private readonly TtsService _ttsService = new();
    private readonly UpdateService _updateService = new();
    private SettingsService _settingsService = null!;
    private HistoryService _historyService = null!;
    private HotkeyService? _hotkeyService;
    private TrayIconManager? _trayIconManager;
    private EventWaitHandle? _showSignal;
    private TranslationWindow? _translationWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateNotificationWindow? _updateWindow;
    private bool _updateCheckInProgress;
    private bool? _isDarkTheme;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Global exception handlers
        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Crash("ui", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => AppLog.Crash("background", args.ExceptionObject);

        try
        {
            if (!IsFirstInstance())
            {
                Shutdown();
                return;
            }

            _settingsService = new SettingsService();
            AppLog.Start(_settingsService.DataDirectory);
            var settings = _settingsService.Load();

            // Apply theme at app level
            ApplyAppTheme(settings.Theme);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            _historyService = new HistoryService(filePath: Path.Combine(_settingsService.DataDirectory, "history.dat"));
            _ttsService.SetSpeed(settings.TtsSpeed);

            // Translation engines
            _translationService.RegisterEngine(TranslationService.FreeEngineKey, new FreeTranslateEngine());
            ConfigureLlm(settings);
            _translationService.SetEngine(settings.Engine);

            // Hotkey service
            _hotkeyService = new HotkeyService(settings.DoubleTapInterval);
            _hotkeyService.DoubleCopyDetected += OnDoubleCopyDetected;
            _hotkeyService.Start();

            _updateService.CleanupOldInstallers();

            // Sync auto-start registry with settings (fixes stale/missing entries)
            AutoStartService.SyncRegistry(settings.AutoStart);

            // Tray icon
            _trayIconManager = new TrayIconManager(
                onToggleWindow: () => GetTranslationWindow().ToggleVisibility(),
                onShowWindow: () => GetTranslationWindow().ShowInFront(),
                onOpenSettings: () => OpenSettings(),
                onSwitchEngine: SwitchEngine,
                onToggleAutoStart: ToggleAutoStart,
                onCheckUpdate: CheckForUpdateManual,
                onExit: Shutdown);
            UpdateTrayMenu();

            // Create a hidden window to keep the WPF message pump alive.
            // Without this, tray icon clicks won't work
            // because the Dispatcher has no window to pump messages for.
            var hiddenWindow = new Window
            {
                Width = 0, Height = 0,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                Visibility = Visibility.Hidden
            };
            hiddenWindow.Show();
            hiddenWindow.Hide();
            MainWindow = hiddenWindow;

            // Building the window takes a moment, so do it before the first translation asks for it.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => GetTranslationWindow());
            CheckForUpdatesRegularly();
            AppLog.Info("app", $"v{GetCurrentVersion()} started, engine {_translationService.CurrentEngineName}");
        }
        catch (Exception ex)
        {
            AppLog.Crash("startup", ex);
            System.Windows.MessageBox.Show($"啟動失敗：{ex.Message}", "DesktopTranslation 錯誤",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>
    /// Two running copies would answer every Ctrl+C twice. A second start (the user double-clicked the icon again)
    /// only makes the first one show its window.
    /// </summary>
    private bool IsFirstInstance()
    {
        bool isFirst;
        try
        {
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName, out isFirst);
        }
        catch (UnauthorizedAccessException) // Windows keeps us away from a program that runs as administrator
        {
            System.Windows.MessageBox.Show(
                "DesktopTranslation 已經以系統管理員身分在執行了，請點工作列右下角的圖示開啟。",
                "DesktopTranslation", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        if (!isFirst)
        {
            _showSignal.Set();
            return false;
        }

        ThreadPool.RegisterWaitForSingleObject(
            _showSignal,
            (_, _) => Dispatcher.BeginInvoke(() => GetTranslationWindow().ShowInFront()),
            state: null, Timeout.Infinite, executeOnlyOnce: false);
        return true;
    }

    // ── Translating copied text ──────────────────────────────────────

    /// <summary>Runs on the keyboard hook's thread, which must not wait for anything.</summary>
    private void OnDoubleCopyDetected(uint clipboardBefore) =>
        Dispatcher.BeginInvoke(() => TranslateCopiedText(clipboardBefore));

    private async void TranslateCopiedText(uint clipboardBefore)
    {
        try
        {
            if (IsCopyingFromOwnWindow())
                return;

            var text = await _clipboardService.WaitForCopiedTextAsync(clipboardBefore);
            if (!string.IsNullOrWhiteSpace(text))
                GetTranslationWindow().ShowWithTranslation(text);
        }
        catch (Exception ex)
        {
            AppLog.Crash("double copy", ex);
        }
    }

    /// <summary>
    /// In our own windows Ctrl+C takes the translation somewhere else and must not translate it back.
    /// Selected words are different: whoever copies those twice wants them translated.
    /// </summary>
    private bool IsCopyingFromOwnWindow() =>
        Windows.OfType<Window>().Any(window => window.IsActive)
        && _translationWindow is not { IsActive: true, HasSelection: true };

    private TranslationWindow GetTranslationWindow() =>
        _translationWindow ??= new TranslationWindow(_translationService, _ttsService, _historyService, _settingsService);

    // ── Settings ─────────────────────────────────────────────────────

    /// <param name="selectLlm">The user asked for the LLM, which only lacks an API key.</param>
    public void OpenSettings(bool selectLlm = false)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settingsService, OnSettingsApplied);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            // Or it would open behind that window, which stays on top. A minimized owner would hide it, though.
            if (_translationWindow is { IsVisible: true, WindowState: not WindowState.Minimized })
                _settingsWindow.Owner = _translationWindow;
            _settingsWindow.Show();
        }

        WindowPlacement.TakeFocus(_settingsWindow);
        if (selectLlm)
            _settingsWindow.SelectLlm();
    }

    private void OnSettingsApplied(AppSettings settings)
    {
        _hotkeyService?.UpdateInterval(settings.DoubleTapInterval);
        _ttsService.SetSpeed(settings.TtsSpeed);
        ConfigureLlm(settings);
        _translationService.SetEngine(settings.Engine);

        // Update theme at app level (affects all windows via DynamicResource)
        ApplyAppTheme(settings.Theme);
        UpdateTrayMenu();
        _translationWindow?.OnEngineChanged();
    }

    /// <summary>Without a key the engine is dropped, so that a client with the old key can never be used again.</summary>
    private void ConfigureLlm(AppSettings settings)
    {
        var apiKey = SettingsService.GetEffectiveApiKey(settings, settings.LlmProvider);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _translationService.UnregisterEngine(TranslationService.LlmEngineKey);
            return;
        }

        _translationService.RegisterEngine(TranslationService.LlmEngineKey, new LlmTranslateEngine(
            settings.LlmProvider,
            apiKey,
            settings.LlmModel,
            settings.LlmBaseUrl,
            settings.LlmTemperature,
            settings.LlmMaxTokens));
    }

    /// <summary>For the tray menu and the buttons in the window.</summary>
    public void SwitchEngine(string engine)
    {
        _translationService.SetEngine(engine);
        if (_translationService.CurrentEngineName != engine)
        {
            OpenSettings(selectLlm: true);
            return;
        }

        _settingsService.Remember(settings => settings with { Engine = engine });
        UpdateTrayMenu();
        _translationWindow?.OnEngineChanged();
    }

    private void ToggleAutoStart(bool enabled)
    {
        AutoStartService.SetEnabled(enabled);
        _settingsService.Remember(settings => settings with { AutoStart = enabled });
        UpdateTrayMenu();
    }

    /// <summary>Shows the engine actually in use, which is the free one while the LLM has no key.</summary>
    private void UpdateTrayMenu()
    {
        var settings = _settingsService.Load();
        _trayIconManager?.UpdateMenu(
            settings.AutoStart,
            _translationService.CurrentEngineName,
            LlmModelCatalog.GetProviderName(settings.LlmProvider));
    }

    // ── Updates ──────────────────────────────────────────────────────

    /// <summary>The program runs for weeks where the computer only sleeps, so checking at the start is not enough.</summary>
    private async void CheckForUpdatesRegularly()
    {
        await Task.Delay(FirstUpdateCheckDelay);
        while (true)
        {
            await CheckForUpdateInBackgroundAsync();
            await Task.Delay(UpdateCheckInterval);
        }
    }

    private async Task CheckForUpdateInBackgroundAsync()
    {
        if (_updateCheckInProgress)
            return;
        _updateCheckInProgress = true;

        try
        {
            var settings = _settingsService.Load();
            var elapsed = DateTime.Now - settings.LastUpdateCheck;
            if (!settings.AutoUpdateEnabled || elapsed.TotalHours < settings.UpdateCheckIntervalHours)
                return;

            var updateInfo = await _updateService.CheckForUpdateAsync(GetCurrentVersion());
            _settingsService.Remember(current => current with { LastUpdateCheck = DateTime.Now });

            // Skip if user chose to skip this version
            if (updateInfo is null || IsSameVersion(settings.SkippedVersion, updateInfo.Version))
                return;

            ShowUpdateWindow(updateInfo, wasAskedFor: false);
        }
        catch (Exception ex)
        {
            AppLog.Warn("update", "background check failed", ex);
        }
        finally
        {
            _updateCheckInProgress = false;
        }
    }

    private async void CheckForUpdateManual()
    {
        if (_updateCheckInProgress)
        {
            System.Windows.MessageBox.Show("正在檢查更新中，請稍候。", "檢查更新",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _updateCheckInProgress = true;

        try
        {
            var updateInfo = await _updateService.CheckForUpdateAsync(GetCurrentVersion());
            _settingsService.Remember(settings => settings with { LastUpdateCheck = DateTime.Now });

            if (updateInfo is null)
            {
                System.Windows.MessageBox.Show(
                    "目前已是最新版本。",
                    "檢查更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            ShowUpdateWindow(updateInfo, wasAskedFor: true);
        }
        catch (Exception ex)
        {
            AppLog.Warn("update", "manual check failed", ex);
            var userMessage = ex switch
            {
                HttpRequestException => "無法連接到更新伺服器，請檢查網路連線。",
                TaskCanceledException => "連線逾時，請稍後再試。",
                _ => "檢查更新時發生錯誤，請稍後再試。"
            };
            System.Windows.MessageBox.Show(
                userMessage,
                "更新錯誤",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _updateCheckInProgress = false;
        }
    }

    /// <param name="wasAskedFor">Otherwise the user may be typing, and Enter in this window installs the update.</param>
    private void ShowUpdateWindow(UpdateInfo updateInfo, bool wasAskedFor)
    {
        if (_updateWindow is null)
        {
            _updateWindow = new UpdateNotificationWindow(_updateService, updateInfo, _settingsService) { ShowActivated = wasAskedFor };
            _updateWindow.Closed += (_, _) => _updateWindow = null;
            _updateWindow.Show();
        }

        if (wasAskedFor)
            _updateWindow.Activate();
    }

    private static bool IsSameVersion(string tag, string otherTag) =>
        string.Equals(tag.TrimStart('v', 'V'), otherTag.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase);

    private static string GetCurrentVersion()
    {
        var version = typeof(App).Assembly.GetName().Version;
        return $"{version?.Major}.{version?.Minor}.{version?.Build}";
    }

    // ── Theme ────────────────────────────────────────────────────────

    /// <summary>Windows reports a switch between light and dark as a change of its general preferences.</summary>
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
            Dispatcher.BeginInvoke(() => ApplyAppTheme(_settingsService.Load().Theme));
    }

    private void ApplyAppTheme(string themeSetting)
    {
        var isDark = ThemeHelper.ShouldUseDarkTheme(themeSetting);
        if (isDark == _isDarkTheme)
            return;
        _isDarkTheme = isDark;

        var themeUri = isDark
            ? new Uri("Themes/JapaneseDark.xaml", UriKind.Relative)
            : new Uri("Themes/JapaneseLight.xaml", UriKind.Relative);

        var merged = Resources.MergedDictionaries;

        // Replace the first dictionary (theme) while keeping GlobalStyles
        if (merged.Count > 0)
        {
            merged[0] = new ResourceDictionary { Source = themeUri };
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _hotkeyService?.Dispose();
        _ttsService.Dispose();
        _trayIconManager?.Dispose();
        base.OnExit(e);
    }
}
