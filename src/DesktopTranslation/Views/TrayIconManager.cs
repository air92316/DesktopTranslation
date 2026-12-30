using System.Drawing;
using System.IO;
using System.Windows;
using DesktopTranslation.Services;
using WinForms = System.Windows.Forms;

namespace DesktopTranslation.Views;

public class TrayIconManager : IDisposable
{
    private readonly WinForms.NotifyIcon _trayIcon;
    private readonly Action _onShowWindow;
    private readonly Action _onOpenSettings;
    private readonly Action<string> _onSwitchEngine;
    private readonly Action<bool> _onToggleAutoStart;
    private readonly Action _onCheckUpdate;
    private readonly Action _onExit;

    /// <summary>The menu appears with the first call of <see cref="UpdateMenu"/>.</summary>
    public TrayIconManager(
        Action onToggleWindow,
        Action onShowWindow,
        Action onOpenSettings,
        Action<string> onSwitchEngine,
        Action<bool> onToggleAutoStart,
        Action onCheckUpdate,
        Action onExit)
    {
        _onShowWindow = onShowWindow;
        _onOpenSettings = onOpenSettings;
        _onSwitchEngine = onSwitchEngine;
        _onToggleAutoStart = onToggleAutoStart;
        _onCheckUpdate = onCheckUpdate;
        _onExit = onExit;

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "DesktopTranslation — 雙擊 Ctrl+C 翻譯",
            Visible = true
        };

        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
                onToggleWindow();
        };
    }

    /// <param name="llmName">The provider chosen in the settings, e.g. "Claude".</param>
    public void UpdateMenu(bool autoStartEnabled, string currentEngine, string llmName)
    {
        // Rebuilding is simplest, but the old strip owns native handles: release it explicitly,
        // otherwise every settings save / engine switch leaks one menu for the app's lifetime.
        var oldMenu = _trayIcon.ContextMenuStrip;
        _trayIcon.ContextMenuStrip = BuildContextMenu(autoStartEnabled, currentEngine, llmName);
        oldMenu?.Dispose();
    }

    private WinForms.ContextMenuStrip BuildContextMenu(bool autoStartEnabled, string currentEngine, string llmName)
    {
        var menu = new WinForms.ContextMenuStrip();

        menu.Items.Add("顯示主視窗", null, (_, _) => _onShowWindow());
        menu.Items.Add(new WinForms.ToolStripSeparator());

        var freeItem = new WinForms.ToolStripMenuItem("免費翻譯")
        {
            Checked = currentEngine == TranslationService.FreeEngineKey
        };
        freeItem.Click += (_, _) => _onSwitchEngine(TranslationService.FreeEngineKey);

        var llmItem = new WinForms.ToolStripMenuItem(llmName)
        {
            Checked = currentEngine == TranslationService.LlmEngineKey
        };
        llmItem.Click += (_, _) => _onSwitchEngine(TranslationService.LlmEngineKey);

        var engineMenu = new WinForms.ToolStripMenuItem("翻譯引擎");
        engineMenu.DropDownItems.Add(freeItem);
        engineMenu.DropDownItems.Add(llmItem);
        menu.Items.Add(engineMenu);

        menu.Items.Add(new WinForms.ToolStripSeparator());

        var autoStartItem = new WinForms.ToolStripMenuItem("開機自啟動")
        {
            Checked = autoStartEnabled
        };
        autoStartItem.Click += (_, _) => _onToggleAutoStart(!autoStartEnabled);
        menu.Items.Add(autoStartItem);

        menu.Items.Add("設定", null, (_, _) => _onOpenSettings());
        menu.Items.Add("檢查更新", null, (_, _) => _onCheckUpdate());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("關於", null, (_, _) =>
        {
            var version = typeof(App).Assembly.GetName().Version;
            var versionStr = $"v{version?.Major}.{version?.Minor}.{version?.Build}";
            System.Windows.MessageBox.Show(
                $"DesktopTranslation {versionStr}\n" +
                "─────────────────────────\n" +
                "桌面即時翻譯工具\n\n" +
                "雙擊 Ctrl+C 即可將選取文字快速翻譯。\n" +
                "免費翻譯不用設定；填 API Key 可以改用 Claude / OpenAI / Gemini。\n" +
                "外文翻成繁體中文，中文翻成你上次選的語言。\n\n" +
                "開發者：Ramen Cat Studio\n" +
                "授權條款：MIT License\n" +
                "技術棧：C# / .NET 8 / WPF\n\n" +
                "© 2026 Ramen Cat Studio. All rights reserved.",
                "關於 DesktopTranslation", MessageBoxButton.OK, MessageBoxImage.Information);
        });
        menu.Items.Add("結束", null, (_, _) => _onExit());

        return menu;
    }

    private static Icon CreateTrayIcon()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon.ico");
        if (File.Exists(iconPath))
            return new Icon(iconPath, 32, 32);

        // Fallback: draw programmatically
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(74, 111, 165));
        using var font = new Font(new System.Drawing.FontFamily("Segoe UI"), 18, System.Drawing.FontStyle.Bold);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        g.DrawString("T", font, Brushes.White, new RectangleF(0, 0, 32, 32), sf);
        var handle = bmp.GetHicon();
        return Icon.FromHandle(handle);
    }

    public void Dispose()
    {
        _trayIcon.Visible = false;
        var icon = _trayIcon.Icon;
        var menu = _trayIcon.ContextMenuStrip;
        _trayIcon.Dispose(); // NotifyIcon does not dispose the Icon / menu handed to it
        menu?.Dispose();
        icon?.Dispose();
    }
}
