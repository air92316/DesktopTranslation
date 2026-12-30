using System.Windows;
using DesktopTranslation.Models;
using DesktopTranslation.Services;

namespace DesktopTranslation.Views;

/// <summary>The history panel at the bottom of the window.</summary>
public partial class TranslationWindow
{
    private bool _historyExpanded;

    /// <summary>The newest entry came from typing, so the next state of the same text replaces it.</summary>
    private bool _newestEntryIsEdit;

    private void AddToHistory(string text, TranslationResult result, bool isEdit)
    {
        var entry = new TranslationHistoryEntry(
            text, result.TranslatedText, _sourceLanguage, _targetLanguage, result.ServedBy, DateTime.UtcNow);
        _historyService.Add(entry, replaceNewest: isEdit && _newestEntryIsEdit);
        _newestEntryIsEdit = isEdit;

        UpdateHistoryLabel();
        if (_historyExpanded)
            RefreshHistoryList();
    }

    private void ToggleHistory_Click(object sender, RoutedEventArgs e) => SetHistoryExpanded(!_historyExpanded);

    private void SetHistoryExpanded(bool isExpanded)
    {
        _historyExpanded = isExpanded;
        HistoryArrow.Text = isExpanded ? "\u25BC" : "\u25B2";
        BtnClearHistory.Visibility = isExpanded ? Visibility.Visible : Visibility.Collapsed;
        HistoryListBox.Visibility = Visibility.Collapsed;
        HistoryEmptyState.Visibility = Visibility.Collapsed;
        if (isExpanded)
            RefreshHistoryList();
    }

    private void RefreshHistoryList()
    {
        var entries = _historyService.GetAll().Reverse().ToList();
        HistoryListBox.ItemsSource = entries;

        var isEmpty = entries.Count == 0;
        HistoryListBox.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        HistoryEmptyState.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        BtnClearHistory.IsEnabled = !isEmpty;
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        var confirm = System.Windows.MessageBox.Show(
            this,
            "確定要清空所有歷史紀錄嗎？此操作無法復原。",
            "清空歷史",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        if (confirm != MessageBoxResult.OK) return;

        _historyService.Clear();
        UpdateHistoryLabel();
        RefreshHistoryList();
    }

    /// <summary>Shows the stored translation without asking the service again.</summary>
    private void HistoryListBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (HistoryListBox.SelectedItem is not TranslationHistoryEntry entry)
            return;

        StartOver();
        SetInputText(entry.SourceText);
        _translatedSource = InputTextBox.Text;
        _sourceLanguage = string.IsNullOrEmpty(entry.SourceLanguage) ? LanguageDetector.UnknownCode : entry.SourceLanguage;
        _targetLanguage = entry.TargetLanguage;
        _pickedTarget = entry.TargetLanguage; // editing the text keeps the direction it had

        SelectLanguage(TargetLanguageCombo, _targetLanguage);
        ShowDetectedLanguage(_sourceLanguage);
        SetTextLanguage(InputTextBox, _sourceLanguage);
        SetTranslation(entry.TranslatedText);
        SetResultPaneState(ResultPaneState.Success);

        SetHistoryExpanded(false);
        HistoryListBox.SelectedItem = null;
    }

    private void UpdateHistoryLabel()
    {
        HistoryLabel.Text = $"歷史紀錄 ({_historyService.GetAll().Count} 筆)";
    }
}
