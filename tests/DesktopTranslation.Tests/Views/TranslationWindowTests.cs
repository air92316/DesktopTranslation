using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using DesktopTranslation.Helpers;
using DesktopTranslation.Models;
using DesktopTranslation.Services;
using DesktopTranslation.Tests.Integration;
using DesktopTranslation.Views;

namespace DesktopTranslation.Tests.Views;

/// <summary>Typing, pasting and clicking in the real window, which is never shown.</summary>
public sealed class TranslationWindowTests : IDisposable
{
    private const int Japanese = 3, English = 1, TraditionalChinese = 0, French = 5; // places in LanguageOptions.All

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"dt_window_{Guid.NewGuid():N}");
    private readonly HistoryService _history = new();

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public Task PastingAnotherText_KeepsThePreviousEntry_AndForgetsItsPickedLanguage() => OnUiThread(async () =>
    {
        var window = CreateWindow(new FakeTranslationEngine());

        await Paste(window, "今天天氣很好");
        window.TargetLanguageCombo.SelectedIndex = Japanese;
        await Until(() => _history.GetAll().Count == 2);
        await Paste(window, "The meeting was moved to Friday.");

        window.InputTextBox.AppendText(" See you there."); // still the same text: replaces its entry
        await Until(() => _history.GetAll()[^1].SourceText.EndsWith("there."));

        Assert.Equal(
            ["今天天氣很好 > en", "今天天氣很好 > ja", "The meeting was moved to Friday. See you there. > zh-TW"],
            _history.GetAll().Select(entry => $"{entry.SourceText} > {entry.TargetLanguage}"));
    });

    [Theory]
    [InlineData("Guten Morgen, wie geht es dir?", English)]  // without accents it looks like English to us
    [InlineData("会議資料", TraditionalChinese)]              // without kana it looks like Chinese
    public Task PickedLanguage_IsUsed_EvenIfTheTextSeemsToBeInIt(string text, int picked) => OnUiThread(async () =>
    {
        var engine = new FakeTranslationEngine();
        var window = CreateWindow(engine);

        await Paste(window, text);
        window.TargetLanguageCombo.SelectedIndex = picked;
        await Until(() => engine.CallHistory.Count == 2);

        Assert.Equal(LanguageOptions.All[picked].Code, engine.CallHistory[^1].TargetLanguage);
        Assert.Equal(picked, window.TargetLanguageCombo.SelectedIndex);
    });

    [Fact]
    public Task SwappingLanguages_GoesBackToTheOriginalLanguage() => OnUiThread(async () =>
    {
        var engine = new FakeTranslationEngine().WithTranslation("fr", "Bonjour tout le monde");
        var window = CreateWindow(engine);

        await Paste(window, "Hello everyone");
        window.TargetLanguageCombo.SelectedIndex = French;
        await Until(() => window.TranslationTextBox.Text == "Bonjour tout le monde");
        Click(window.BtnSwap);
        await Until(() => engine.CallHistory.Count == 3);

        Assert.Equal(("Bonjour tout le monde", "en"), engine.CallHistory[^1]);
    });

    [Fact]
    public Task ClearingTheText_StopsATranslationThatIsStillGrowing() => OnUiThread(async () =>
    {
        var window = CreateWindow(new SlowEngine());
        window.InputTextBox.Text = "Something long";
        await Until(() => window.TranslationTextBox.Text == SlowEngine.Partial);

        window.InputTextBox.Clear();
        await Task.Delay(200); // the engine has not noticed yet, and the window looks for progress every 60 ms

        Assert.Equal("", window.TranslationTextBox.Text);
        Assert.Equal(Visibility.Collapsed, window.ResultNote.Visibility);
    });

    [Fact]
    public Task OnlyBlanksLeft_ShowsNothing() => OnUiThread(async () =>
    {
        var window = CreateWindow(new SlowEngine());
        window.InputTextBox.Text = "Something long";
        await Until(() => window.TranslationTextBox.Text == SlowEngine.Partial);

        window.InputTextBox.Text = " ";
        await Task.Delay(800);

        Assert.Equal("", window.TranslationTextBox.Text);
        Assert.Equal(Visibility.Collapsed, window.ResultNote.Visibility);
        Assert.Equal(Visibility.Collapsed, window.ShimmerPanel.Visibility);
    });

    [Fact]
    public Task FailedUpdate_ReplacesTheNoteAboutTheUpdate() => OnUiThread(async () =>
    {
        var window = CreateWindow(new FailingEngine(firstAnswer: "你好"));
        await Paste(window, "Hello");

        window.InputTextBox.AppendText(" you");
        await Until(() => window.ErrorPanel.Visibility == Visibility.Visible);

        Assert.Equal(Visibility.Collapsed, window.ResultNote.Visibility);
    });

    /// <summary>Copies in the program that really is in front would otherwise be ignored as our own.</summary>
    [Fact]
    public Task WindowThatWindowsDidNotLetToTheFront_IsNotInFront() => OnUiThread(() =>
    {
        var window = CreateWindow(new FakeTranslationEngine());

        SetActiveWindow(new WindowInteropHelper(window).EnsureHandle()); // all that showing it achieves in that case

        Assert.True(window.IsActive);
        Assert.False(WindowPlacement.IsInFront(window));
        return Task.CompletedTask;
    });

    // ── Tools ────────────────────────────────────────────────────────

    [DllImport("user32.dll")]
    private static extern IntPtr SetActiveWindow(IntPtr window);

    private TranslationWindow CreateWindow(ITranslationEngine engine) => new(
        TestHelper.CreateTranslationService((TranslationService.FreeEngineKey, engine)),
        new TtsService(), _history, new SettingsService(_directory));

    /// <summary>Like Ctrl+A, Ctrl+V, but without touching the clipboard. Returns when the translation is there.</summary>
    private async Task Paste(TranslationWindow window, string text)
    {
        window.InputTextBox.SelectAll();
        window.InputTextBox.SelectedText = text;
        await Until(() => _history.GetAll().LastOrDefault()?.SourceText == text);
    }

    private static void Click(System.Windows.Controls.Button button) =>
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(50);
        Assert.True(condition(), "did not happen within 5 seconds");
    }

    /// <summary>Goes on for a while after it was cancelled, like a request that is just being answered.</summary>
    private sealed class SlowEngine : ITranslationEngine
    {
        public const string Partial = "半截譯文";

        public string Name => "slow";

        public async Task<TranslationResult> TranslateAsync(
            string text, string targetLanguage, string sourceLanguage, IProgress<string>? partial, CancellationToken ct)
        {
            partial?.Report(Partial);
            while (!ct.IsCancellationRequested)
                await Task.Delay(20, CancellationToken.None);
            await Task.Delay(400, CancellationToken.None);
            throw new OperationCanceledException(ct);
        }
    }

    private sealed class FailingEngine(string firstAnswer) : ITranslationEngine
    {
        private int _requests;

        public string Name => "failing";

        public async Task<TranslationResult> TranslateAsync(
            string text, string targetLanguage, string sourceLanguage, IProgress<string>? partial, CancellationToken ct)
        {
            if (++_requests == 1)
                return new TranslationResult(firstAnswer, "en", true);

            await Task.Delay(400, ct); // long enough for the note that an update is under way
            return new TranslationResult("", LanguageDetector.UnknownCode, false, ErrorKind: ErrorKind.Busy);
        }
    }

    // One thread for all windows: WPF allows a single Application per process, and it belongs to its thread.
    private static readonly Lazy<Dispatcher> UiThread = new(() =>
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            const string themes = "pack://application:,,,/DesktopTranslation;component/Themes/";
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(themes + "JapaneseLight.xaml") });
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(themes + "GlobalStyles.xaml") });
            started.SetResult(app.Dispatcher);
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.Result;
    });

    private static Task OnUiThread(Func<Task> test) => UiThread.Value.InvokeAsync(test).Task.Unwrap();
}
