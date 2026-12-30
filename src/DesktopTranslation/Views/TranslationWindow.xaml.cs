using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DesktopTranslation.Helpers;
using DesktopTranslation.Models;
using DesktopTranslation.Services;
using DesktopTranslation.Services.Llm;
using ComboBox = System.Windows.Controls.ComboBox;
using ComboBoxItem = System.Windows.Controls.ComboBoxItem;
using TextBox = System.Windows.Controls.TextBox;

namespace DesktopTranslation.Views;

public enum ResultPaneState
{
    Idle,
    Loading,
    Success,
    Error
}

public partial class TranslationWindow : Window
{
    private const double DefaultWidth = 720;
    private const double DefaultHeight = 400;
    private const double SmallestWidth = 520;
    private const double SmallestHeight = 280;

    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(500);

    /// <summary>Every request to an LLM costs credits, so it waits longer for the sentence to be finished.</summary>
    private static readonly TimeSpan TypingPauseLlm = TimeSpan.FromMilliseconds(1000);

    /// <summary>An input method that has been silent for this long must have ended without telling us.</summary>
    private static readonly TimeSpan CompositionTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Who presses Ctrl+C three times instead of twice hits this window with the last one, and must not find
    /// the translation on the clipboard instead of the text that was copied.
    /// </summary>
    private static readonly TimeSpan ExtraPressTime = TimeSpan.FromMilliseconds(500);

    /// <summary>Most free translations are back sooner, and the loading animation would only flicker.</summary>
    private static readonly TimeSpan LoadingDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(60);

    private readonly TranslationService _translationService;
    private readonly TtsService _ttsService;
    private readonly HistoryService _historyService;
    private readonly SettingsService _settingsService;
    private readonly DispatcherTimer _typingTimer;

    /// <summary>The text that the shown or running translation belongs to.</summary>
    private string _translatedSource = "";
    private string _sourceLanguage = LanguageDetector.UnknownCode;
    private string _targetLanguage = "zh-TW";

    /// <summary>The target language the user picked for the current text; null while we choose it.</summary>
    private string? _pickedTarget;

    private CancellationTokenSource? _request;
    private bool _wasInterrupted;
    private ResultPaneState _resultState = ResultPaneState.Idle;
    private string _llmName = "";
    private double _uiScale = 1.0;
    private long? _compositionUpdatedAt;
    private long _openedByCopyAt;
    private bool _isUpdatingControls;
    private bool _isHiding;

    public TranslationWindow(
        TranslationService translationService,
        TtsService ttsService,
        HistoryService historyService,
        SettingsService settingsService)
    {
        InitializeComponent();

        _translationService = translationService;
        _ttsService = ttsService;
        _historyService = historyService;
        _settingsService = settingsService;

        _typingTimer = new DispatcherTimer { Interval = TypingPause };
        _typingTimer.Tick += TypingTimer_Tick;

        InitLanguageComboBoxes();
        RegisterKeyboardShortcuts();
        FollowInputMethod();
        MainBorder.SizeChanged += (_, _) =>
            ClipGeometry.Rect = new Rect(0, 0, MainBorder.ActualWidth, MainBorder.ActualHeight);

        var settings = _settingsService.Load();
        ApplyUiScale(UiScale.Resolve(settings.UiScale));
        RestorePosition(settings);
        RefreshEngines();
        UpdateHistoryLabel();
    }

    /// <summary>True when Ctrl+C would copy part of a text instead of the whole translation.</summary>
    public bool HasSelection => Keyboard.FocusedElement is TextBox { SelectionLength: > 0 };

    private void RegisterKeyboardShortcuts()
    {
        void Add(Key key, ModifierKeys modifiers, Action action) =>
            InputBindings.Add(new KeyBinding(new RelayCommand(_ => action()), new KeyGesture(key, modifiers)));

        Add(Key.L, ModifierKeys.Control, SwapLanguages);
        // Insert rather than C: anything with VK_C would count as a tap for HotkeyService.
        Add(Key.Insert, ModifierKeys.Control | ModifierKeys.Shift, CopyResult);
        Add(Key.F5, ModifierKeys.None, Retry);
        Add(Key.G, ModifierKeys.Alt, () => SwitchEngine(TranslationService.FreeEngineKey));
        Add(Key.L, ModifierKeys.Alt, () => SwitchEngine(TranslationService.LlmEngineKey));
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        var isCtrl = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Escape when !SourceLanguageCombo.IsDropDownOpen && !TargetLanguageCombo.IsDropDownOpen:
                HideWindow();
                break;
            // A repeated key is still held down from the copy that opened this window, and not meant for us.
            case Key.C when isCtrl && !HasSelection && !e.IsRepeat:
                if (Environment.TickCount64 - _openedByCopyAt > ExtraPressTime.TotalMilliseconds)
                    CopyResult();
                break;
            case Key.OemPlus or Key.Add when isCtrl:
                ChangeUiScale(_uiScale + UiScale.Step);
                break;
            case Key.OemMinus or Key.Subtract when isCtrl:
                ChangeUiScale(_uiScale - UiScale.Step);
                break;
            case Key.D0 or Key.NumPad0 when isCtrl:
                ResetUiScale();
                break;
            default:
                base.OnPreviewKeyDown(e);
                return;
        }
        e.Handled = true;
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            base.OnPreviewMouseWheel(e);
            return;
        }
        ChangeUiScale(_uiScale + Math.Sign(e.Delta) * UiScale.Step);
        e.Handled = true;
    }

    // ── Showing and hiding ───────────────────────────────────────────

    /// <summary>Translates text that was copied in another program.</summary>
    public void ShowWithTranslation(string text)
    {
        StartOver();
        SetInputText(text);
        ShowInFront();
        _openedByCopyAt = Environment.TickCount64;
        _ = TranslateAsync();
    }

    /// <summary>For the tray icon. A window that is not on top may be covered, and then the user is looking for it.</summary>
    public void ToggleVisibility()
    {
        if (IsVisible && !_isHiding && Topmost && WindowState != WindowState.Minimized)
            HideWindow();
        else
            ShowInFront();
    }

    public void ShowInFront()
    {
        var isAppearing = !IsVisible || _isHiding;
        _isHiding = false;

        // Win+D and Win+Down minimize this window although it has no button for that, and none in the taskbar either.
        if (WindowState == WindowState.Minimized)
        {
            Show(); // first: a hidden window ignores the next line
            WindowState = WindowState.Normal;
        }
        WindowPlacement.KeepOnScreen(this);
        Show();
        WindowPlacement.TakeFocus(this);
        if (isAppearing)
            ((Storyboard)FindResource("FadeInStoryboard")).Begin(this);

        // Once the text is laid out: ready for typing, but showing its beginning.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            InputTextBox.Focus();
            InputTextBox.CaretIndex = InputTextBox.Text.Length;
            InputTextBox.ScrollToHome();
        });

        if (_wasInterrupted)
            _ = TranslateAsync();
    }

    public void HideWindow()
    {
        if (!IsVisible || _isHiding)
            return;
        _isHiding = true;

        // Nobody is watching any more. A translation that was still to come starts again if the window comes back.
        _wasInterrupted = _request is not null || _typingTimer.IsEnabled;
        CancelRequest();
        _typingTimer.Stop();
        _ttsService.Stop();

        SavePosition();
        ((Storyboard)FindResource("FadeOutStoryboard")).Begin(this);
    }

    private void FadeOut_Completed(object sender, EventArgs e)
    {
        if (!_isHiding)
            return; // called back while it was fading out
        _isHiding = false;
        Hide();
    }

    private void RestorePosition(AppSettings settings)
    {
        // A size the user chose is kept as it is; the default one is meant for text of normal size.
        var isDefaultSize = Math.Abs(settings.WindowWidth - DefaultWidth) < 1
            && Math.Abs(settings.WindowHeight - DefaultHeight) < 1;
        var factor = isDefaultSize ? _uiScale : 1.0;

        Left = settings.WindowX;
        Top = settings.WindowY;
        Width = settings.WindowWidth * factor;
        Height = settings.WindowHeight * factor;
        Topmost = settings.AlwaysOnTop;
        UpdatePinVisual();
    }

    private void SavePosition()
    {
        // A minimized or maximized window remembers what it goes back to.
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _settingsService.Remember(settings => settings with
        {
            WindowX = bounds.X,
            WindowY = bounds.Y,
            WindowWidth = bounds.Width,
            WindowHeight = bounds.Height,
            AlwaysOnTop = Topmost
        });
    }

    private void ApplyUiScale(double scale)
    {
        _uiScale = scale;
        MainBorder.LayoutTransform = new ScaleTransform(scale, scale);
        MinWidth = SmallestWidth * scale;
        MinHeight = SmallestHeight * scale;
    }

    private void ChangeUiScale(double scale)
    {
        scale = Math.Clamp(Math.Round(scale, 1), UiScale.Min, UiScale.Max);
        ApplyUiScale(scale);
        _settingsService.Remember(settings => settings with { UiScale = scale });
        ShowNote($"文字大小 {scale * 100:0}%，按 Ctrl+0 恢復原本大小");
    }

    private void ResetUiScale()
    {
        ApplyUiScale(UiScale.Resolve(0));
        _settingsService.Remember(settings => settings with { UiScale = 0 });
        ShowNote("文字已恢復原本大小");
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Windows maximizes a window that is dragged to the top of the screen. DragMove does nothing then,
        // and there is no button to undo it, so the title bar has to.
        if (WindowState == WindowState.Maximized)
            WindowState = WindowState.Normal;
        else if (e.ClickCount == 1)
            DragMove();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        UpdatePinVisual();
    }

    private void UpdatePinVisual()
    {
        BtnPin.Opacity = 1.0;
        BtnPin.SetResourceReference(ForegroundProperty, Topmost ? "AccentPrimaryBrush" : "TextSecondaryBrush");
        BtnPin.ToolTip = Topmost ? "取消置頂" : "置頂";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => HideWindow();

    private void Close_Click(object sender, RoutedEventArgs e) => HideWindow();

    /// <summary>
    /// Alt+F4 only hides the window as well: a closed one could never be shown again. When the program ends,
    /// WPF closes it no matter what is said here.
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = true;
        HideWindow();
    }

    // ── Languages ────────────────────────────────────────────────────

    private void InitLanguageComboBoxes()
    {
        _isUpdatingControls = true;
        SourceLanguageCombo.Items.Add(new ComboBoxItem { Content = "自動偵測", Tag = LanguageDetector.Auto });
        foreach (var language in LanguageOptions.All)
        {
            SourceLanguageCombo.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
            TargetLanguageCombo.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
        }
        SourceLanguageCombo.SelectedIndex = 0;
        TargetLanguageCombo.SelectedIndex = 0;
        _isUpdatingControls = false;
    }

    private void SelectLanguage(ComboBox combo, string code)
    {
        _isUpdatingControls = true;
        combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == code) ?? combo.SelectedItem;
        _isUpdatingControls = false;
    }

    private static string GetSelectedCode(ComboBox combo) => (string)((ComboBoxItem)combo.SelectedItem).Tag;

    private void ShowDetectedLanguage(string code) =>
        ((ComboBoxItem)SourceLanguageCombo.Items[0]).Content = code == LanguageDetector.UnknownCode
            ? "自動偵測"
            : $"自動偵測 ({LanguageOptions.GetName(code)})";

    /// <summary>The language picked in the source list, or the one the text appears to be in.</summary>
    private DetectedLanguage GetSource()
    {
        var picked = GetSelectedCode(SourceLanguageCombo);
        return picked == LanguageDetector.Auto
            ? LanguageDetector.Detect(InputTextBox.Text)
            : new DetectedLanguage(picked, IsCertain: true);
    }

    private void SourceLanguageCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_isUpdatingControls)
            return;
        ShowDetectedLanguage(LanguageDetector.UnknownCode);
        _ = TranslateAsync();
    }

    private void TargetLanguageCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_isUpdatingControls)
            return;

        var picked = GetSelectedCode(TargetLanguageCombo);
        _pickedTarget = picked;

        // Whoever writes Chinese and wants Japanese wants it the next time as well.
        var writesChinese = string.IsNullOrWhiteSpace(InputTextBox.Text) || LanguageDetector.IsChinese(GetSource().Code);
        if (writesChinese && !LanguageDetector.IsChinese(picked))
            _settingsService.Remember(settings => settings with { ChineseTargetLanguage = picked });

        _ = TranslateAsync();
    }

    private void SwapLanguages_Click(object sender, RoutedEventArgs e) => SwapLanguages();

    /// <summary>The translation becomes the text and goes back to the language the original was in.</summary>
    private void SwapLanguages()
    {
        var translation = TranslationTextBox.Text;
        if (string.IsNullOrWhiteSpace(translation))
            return;

        var goesBack = LanguageOptions.IsOffered(_sourceLanguage) && _sourceLanguage != _targetLanguage;
        var original = goesBack ? _sourceLanguage : null;
        StartOver();
        SetInputText(translation);
        _pickedTarget = original;
        _ = TranslateAsync();
    }

    /// <summary>Chooses the font for Han characters: the same character is drawn differently in Taiwan, China and Japan.</summary>
    private static void SetTextLanguage(TextBox box, string code) =>
        box.Language = XmlLanguage.GetLanguage(code is "ja" or "ko" or "zh-CN" ? code : "zh-TW");

    // ── Typing ───────────────────────────────────────────────────────

    private void SetInputText(string text)
    {
        _isUpdatingControls = true;
        InputTextBox.Text = text;
        _isUpdatingControls = false;
    }

    /// <summary>With an input method (Zhuyin, kana) the box already contains the syllables that are not converted yet.</summary>
    private void FollowInputMethod()
    {
        TextCompositionManager.AddPreviewTextInputStartHandler(InputTextBox, (_, _) => _compositionUpdatedAt = Environment.TickCount64);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(InputTextBox, (_, _) => _compositionUpdatedAt = Environment.TickCount64);
        InputTextBox.PreviewTextInput += (_, _) => _compositionUpdatedAt = null;
    }

    private void InputTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_isUpdatingControls)
            return;

        _typingTimer.Stop();

        // All of the text was replaced or deleted at once: what comes now is another text, not an edit of this one.
        var removed = e.Changes.Sum(change => change.RemovedLength);
        var lengthBefore = InputTextBox.Text.Length + removed - e.Changes.Sum(change => change.AddedLength);
        if (_translatedSource.Length > 0 && removed == lengthBefore)
            StartOver();
        if (InputTextBox.Text.Length == 0)
            return;

        _typingTimer.Interval = _translationService.CurrentEngineName == TranslationService.LlmEngineKey ? TypingPauseLlm : TypingPause;
        _typingTimer.Start();
    }

    private void TypingTimer_Tick(object? sender, EventArgs e)
    {
        if (_compositionUpdatedAt is { } updatedAt
            && Environment.TickCount64 - updatedAt < CompositionTimeout.TotalMilliseconds)
            return; // looks again after the next interval

        _typingTimer.Stop();
        if (InputTextBox.Text != _translatedSource)
            _ = TranslateAsync(isEdit: true);
    }

    private void ClearInput_Click(object sender, RoutedEventArgs e)
    {
        SetInputText("");
        StartOver();
        InputTextBox.Focus();
    }

    // ── Translating ──────────────────────────────────────────────────

    /// <summary>Forgets everything that belongs to the previous text, including the languages picked for it.</summary>
    private void StartOver()
    {
        CancelRequest();
        _typingTimer.Stop();
        _ttsService.Stop();

        _translatedSource = "";
        _sourceLanguage = LanguageDetector.UnknownCode;
        _pickedTarget = null;
        _wasInterrupted = false;
        _newestEntryIsEdit = false;

        SelectLanguage(SourceLanguageCombo, LanguageDetector.Auto);
        ShowDetectedLanguage(LanguageDetector.UnknownCode);
        ClearResult();
    }

    private void ClearResult()
    {
        TranslationTextBox.Text = "";
        ShowNote("");
        SetResultPaneState(ResultPaneState.Idle);
    }

    private void CancelRequest()
    {
        _request?.Cancel();
        _request = null;
    }

    /// <param name="isEdit">The text grew out of the previous one, whose translation stays until the new one is there.</param>
    private async Task TranslateAsync(bool isEdit = false)
    {
        CancelRequest();
        _typingTimer.Stop();
        _wasInterrupted = false;

        var text = InputTextBox.Text;
        _translatedSource = text;
        if (string.IsNullOrWhiteSpace(text))
        {
            ClearResult();
            return;
        }

        var source = GetSource();
        var isAutomatic = GetSelectedCode(SourceLanguageCombo) == LanguageDetector.Auto;
        _sourceLanguage = source.Code;
        _targetLanguage = _pickedTarget
            ?? LanguageDetector.GetTargetLanguage(source, _settingsService.Load().ChineseTargetLanguage);
        SelectLanguage(TargetLanguageCombo, _targetLanguage);
        SetTextLanguage(InputTextBox, _sourceLanguage);

        if (isEdit)
            ShowNote("");
        else
            ClearResult();

        var request = _request = new CancellationTokenSource();
        var partial = new PartialText();
        var progress = ShowProgressOf(partial);
        try
        {
            // The services tell languages apart better than we do, except for short Japanese that looks like Chinese.
            var statedSource = isAutomatic && source.Code != "ja" ? LanguageDetector.Auto : source.Code;
            var result = await _translationService.TranslateAsync(text, _targetLanguage, statedSource, partial, request.Token);

            progress.Stop();
            if (_request != request)
                return; // something newer took over, or the window was closed
            _request = null;

            if (!result.IsSuccess)
            {
                ShowError(result);
                return;
            }

            if (!source.IsCertain && result.DetectedSourceLanguage is not ("" or LanguageDetector.UnknownCode))
                _sourceLanguage = result.DetectedSourceLanguage;
            if (isAutomatic)
                ShowDetectedLanguage(_sourceLanguage);

            ShowTranslation(result);
            AddToHistory(text, result, isEdit);
        }
        catch (Exception ex) // nobody awaits this method: without this the error would vanish
        {
            AppLog.Warn("window", "showing a translation failed", ex);
        }
        finally
        {
            progress.Stop();
        }
    }

    /// <summary>Takes the growing translation from the network thread; the window looks at it at its own pace.</summary>
    private sealed class PartialText : IProgress<string>
    {
        private volatile string _text = "";

        public string Text => _text;

        public void Report(string value) => _text = value;
    }

    private DispatcherTimer ShowProgressOf(PartialText partial)
    {
        var request = _request;
        var startedAt = Environment.TickCount64;
        return new DispatcherTimer(ProgressInterval, DispatcherPriority.Normal, (timer, _) =>
        {
            if (_request != request)
                ((DispatcherTimer)timer!).Stop(); // cancelled, but the engine has not noticed yet
            else if (partial.Text.Length > 0)
            {
                SetTranslation(partial.Text);
                SetResultPaneState(ResultPaneState.Success);
                ShowNote($"{_llmName} 翻譯中…");
            }
            else if (Environment.TickCount64 - startedAt > LoadingDelay.TotalMilliseconds)
            {
                if (TranslationTextBox.Text.Length == 0)
                    SetResultPaneState(ResultPaneState.Loading);
                else
                    ShowNote("更新譯文中…");
            }
        }, Dispatcher);
    }

    private void ShowTranslation(TranslationResult result)
    {
        var isAppearing = _resultState != ResultPaneState.Success;
        SetTranslation(result.TranslatedText);
        SetResultPaneState(ResultPaneState.Success);
        if (isAppearing)
            ((Storyboard)FindResource("ResultFadeInStoryboard")).Begin(this);

        var remarks = new List<string>
        {
            result.FallbackReason == ErrorKind.None
                ? $"由 {result.ServedBy} 翻譯"
                : $"{ErrorTexts.Describe(result.FallbackReason, _llmName)}，改由 {result.ServedBy} 翻譯"
        };
        if (result.IsSourceCut)
            remarks.Add($"原文太長，只翻了前 {TranslationService.MaxTextLength:N0} 字");
        if (result.IsOutputCut)
            remarks.Add("譯文太長，後面被截斷了");
        ShowNote(
            string.Join("；", remarks),
            isWarning: result.FallbackReason != ErrorKind.None || result.IsSourceCut || result.IsOutputCut,
            offerSettings: ErrorTexts.NeedsSettings(result.FallbackReason));
    }

    private void SetTranslation(string text)
    {
        SetTextLanguage(TranslationTextBox, _targetLanguage);

        var shown = TranslationTextBox.Text;
        if (shown.Length > 0 && text.StartsWith(shown, StringComparison.Ordinal))
            TranslationTextBox.AppendText(text[shown.Length..]); // leaves the scroll position and a selection alone
        else
            TranslationTextBox.Text = text;
    }

    private void SetResultPaneState(ResultPaneState state)
    {
        if (state == _resultState)
            return;
        var wasLoading = _resultState == ResultPaneState.Loading;
        _resultState = state;

        ShimmerPanel.Visibility = state == ResultPaneState.Loading ? Visibility.Visible : Visibility.Collapsed;
        ErrorPanel.Visibility = state == ResultPaneState.Error ? Visibility.Visible : Visibility.Collapsed;
        TranslationTextBox.Visibility = state == ResultPaneState.Success ? Visibility.Visible : Visibility.Collapsed;

        var shimmer = (Storyboard)FindResource("ShimmerStoryboard");
        if (state == ResultPaneState.Loading)
            shimmer.Begin(this, isControllable: true);
        else if (wasLoading)
            shimmer.Stop(this);
    }

    private void ShowError(TranslationResult result)
    {
        var isLlm = _translationService.CurrentEngineName == TranslationService.LlmEngineKey
            && result.FallbackReason == ErrorKind.None;
        ErrorText.Text = ErrorTexts.DescribeWithAdvice(result.ErrorKind, isLlm ? _llmName : ErrorTexts.FreeService);
        OpenSettingsActionText.Visibility = ErrorTexts.NeedsSettings(result.ErrorKind) ? Visibility.Visible : Visibility.Collapsed;
        TranslationTextBox.Text = "";
        ShowNote("");
        SetResultPaneState(ResultPaneState.Error);
    }

    /// <summary>The line below the translation: where it came from, or what the user should know about it.</summary>
    private void ShowNote(string text, bool isWarning = false, bool offerSettings = false)
    {
        ResultNote.Inlines.Clear();
        ResultNote.Inlines.Add(text);
        ResultNote.SetResourceReference(ForegroundProperty, isWarning ? "WarningBrush" : "TextTertiaryBrush");
        ResultNote.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!offerSettings)
            return;

        var link = new Hyperlink(new Run("開啟設定"));
        link.SetResourceReference(TextElement.ForegroundProperty, "AccentPrimaryBrush");
        link.Click += OpenSettings_Click;
        ResultNote.Inlines.Add("　");
        ResultNote.Inlines.Add(link);
    }

    private void Retry_Click(object sender, RoutedEventArgs e) => Retry();

    /// <summary>Asks again for real: neither a remembered answer nor the pause after an LLM failure counts.</summary>
    private void Retry()
    {
        _translationService.ForgetResults();
        _ = TranslateAsync();
    }

    // ── Engines ──────────────────────────────────────────────────────

    private void EngineFree_Click(object sender, RoutedEventArgs e) => SwitchEngine(TranslationService.FreeEngineKey);

    private void EngineLlm_Click(object sender, RoutedEventArgs e) => SwitchEngine(TranslationService.LlmEngineKey);

    /// <summary>The app stores the choice and keeps the tray menu in step; it reports back through <see cref="OnEngineChanged"/>.</summary>
    private static void SwitchEngine(string engine) => (System.Windows.Application.Current as App)?.SwitchEngine(engine);

    public void OnEngineChanged()
    {
        RefreshEngines();
        if (IsVisible)
            _ = TranslateAsync();
    }

    public void RefreshEngines()
    {
        var settings = _settingsService.Load();
        var hasKey = SettingsService.GetEffectiveApiKey(settings, settings.LlmProvider).Length > 0;
        _llmName = LlmModelCatalog.GetProviderName(settings.LlmProvider);

        BtnLlm.Content = _llmName;
        BtnLlm.ToolTip = hasKey ? $"用 {_llmName} 翻譯 (Alt+L)" : $"還沒填 {_llmName} 的 API Key，按這裡去設定";

        var isLlm = _translationService.CurrentEngineName == TranslationService.LlmEngineKey;
        Highlight(BtnFree, !isLlm);
        Highlight(BtnLlm, isLlm);
    }

    private static void Highlight(System.Windows.Controls.Button button, bool isActive)
    {
        button.SetResourceReference(BackgroundProperty, isActive ? "SegmentActiveBrush" : "SegmentInactiveBrush");
        button.SetResourceReference(ForegroundProperty, isActive ? "SegmentActiveTextBrush" : "SegmentInactiveTextBrush");
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e) =>
        (System.Windows.Application.Current as App)?.OpenSettings();

    // ── Reading aloud ────────────────────────────────────────────────

    private void TtsSource_Click(object sender, RoutedEventArgs e) =>
        Speak(InputTextBox.Text, InputTextBox.Text == _translatedSource ? _sourceLanguage : GetSource().Code);

    private void TtsTarget_Click(object sender, RoutedEventArgs e) => Speak(TranslationTextBox.Text, _targetLanguage);

    private void Speak(string text, string language)
    {
        if (string.IsNullOrWhiteSpace(text) || _ttsService.Toggle(text, language))
            return;

        ShowNote(language == LanguageDetector.UnknownCode
            ? "看不出這是哪種語言，請在左上角選好再朗讀"
            : $"Windows 沒有裝{LanguageOptions.GetName(language)}語音，可以到「設定 → 時間與語言 → 語言與地區」加裝，裝好後請重新開啟本程式", isWarning: true);
    }

    // ── Copying ──────────────────────────────────────────────────────

    private void CopyResult_Click(object sender, RoutedEventArgs e) => CopyResult();

    private void CopyResult()
    {
        var text = TranslationTextBox.Text;
        if (text.Length == 0)
            return;

        try
        {
            // Many programs run lines together that are separated by \n alone.
            System.Windows.Clipboard.SetText(text.ReplaceLineEndings("\r\n"));
        }
        catch (ExternalException ex)
        {
            AppLog.Warn("copy", "the clipboard is in use", ex);
            ShowNote("沒有複製到：剪貼簿正被別的程式佔用，請再按一次", isWarning: true);
            return;
        }

        ShowNote("已複製譯文");
        _ = ShowCopySuccessAsync(CopyResultButton);
    }

    private async Task ShowCopySuccessAsync(System.Windows.Controls.Button button)
    {
        button.IsEnabled = false;
        var checkMark = new System.Windows.Controls.TextBlock
        {
            Text = "\u2713",
            FontSize = button.FontSize,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        checkMark.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessBrush");
        button.Content = checkMark;

        await Task.Delay(1500);

        button.Content = "\U0001F4CB";
        // ClearValue 而非 IsEnabled=true：本地值優先級 > style trigger，
        // 直接 set true 會讓 DataTrigger 永久失效，之後 TranslationTextBox 清空也不會 disabled
        button.ClearValue(IsEnabledProperty);
    }
}
