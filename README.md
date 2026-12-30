<div align="center">

# DesktopTranslation

**雙擊 Ctrl+C，即時翻譯** — 一款靈感來自 DeepL 的 Windows 桌面翻譯工具

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6?logo=windows)](https://github.com/air92316/DesktopTranslation)
[![.NET](https://img.shields.io/badge/.NET%208-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Website](https://img.shields.io/badge/Website-desktop--translation.pages.dev-4A6FA5)](https://desktop-translation.pages.dev)

</div>

---

## 📸 介面預覽

<p align="center">
  <img src="docs/images/preview-dark.png" alt="DesktopTranslation 深色主題" width="680">
</p>

<p align="center"><em>深色主題 — 日式極簡 Ai-iro 藍染配色</em></p>

### 設計風格

> **日式極簡 UI（Japanese Minimal Aesthetic）**
>
> - 🎨 **Ai-iro 藍染色** `#4A6FA5` — 取自日本傳統藍染工藝的柔和藍
> - 🌗 **深色 / 淺色主題** — 跟隨 Windows 系統自動切換，或手動指定
> - ✨ **精緻細節** — 圓角、柔和配色、流暢 Fade 動畫
> - 📐 **4K 完整支援** — 自動偵測系統 DPI 縮放，高解析度不模糊；Ctrl + 滾輪調整文字大小

---

## ✨ 功能特色

| | 功能 | 說明 |
|---|---|---|
| ⌨️ | **雙擊 Ctrl+C 即時翻譯** | 400ms 內連按兩次 Ctrl+C，翻譯結果立即浮現 |
| 🌐 | **多翻譯引擎** | 免費翻譯（先用 Microsoft，太慢或失敗就換 Google / Bing / Yandex）+ Claude + OpenAI + Gemini |
| 🛟 | **AI 出錯也有譯文** | 額度用完、連不上或金鑰失效時自動改用免費翻譯，並說明原因 |
| 🎨 | **日式極簡 UI** | 藍染色 Ai-iro 主題，深色 / 淺色自動切換 |
| 🔄 | **語言互換** | ⇄ 一鍵將翻譯結果反向翻譯 |
| 📋 | **翻譯歷史** | 最近 50 筆加密存在本機，重新開機也還在，可一鍵清空 |
| 🔊 | **TTS 朗讀** | 原文、譯文皆可語音朗讀（使用 Windows 已安裝的語音） |
| 🔒 | **安全加密** | DPAPI 加密存儲 API Key 與翻譯歷史，絕不明文保存 |
| 📐 | **4K DPI 縮放** | 完整支援高解析度螢幕與系統縮放 |
| 🧠 | **自動語言偵測** | 在本機依文字與用字判斷，分得出繁中、簡中、日文漢字與中英夾雜 |
| 📌 | **視窗置頂** | 圖釘按鈕控制常駐最上層 |
| 🔄 | **應用程式內更新** | 自動偵測新版本，一鍵下載安裝，免重新下載安裝檔 |

---

## 🚀 快速開始

### 1. 下載

前往 [Releases](https://github.com/air92316/DesktopTranslation/releases) 下載最新安裝程式。

### 2. 安裝

執行安裝程式，按照精靈指示完成安裝（自動建立桌面捷徑與開始選單）。

### 3. 使用

在任何應用程式中選取文字，**快速按兩下 Ctrl+C**，翻譯視窗即刻彈出！

以系統管理員身分執行的程式例外：Windows 不讓一般程式看到那裡的按鍵。請先複製，再點系統匣圖示，把文字貼進視窗。

---

## 💻 系統需求

| 項目 | 需求 |
|---|---|
| 作業系統 | Windows 10 / 11 (x64) |
| 執行環境 | [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |
| 硬碟空間 | < 50 MB |
| 網路 | 需要網路連線（翻譯 API） |

---

## 📖 使用方式

| 操作 | 說明 |
|---|---|
| `Ctrl+C` `Ctrl+C` | 在 400ms 內連按兩次，觸發翻譯 |
| 編輯左欄 | 停下來 0.5 秒（AI 翻譯 1 秒）後自動重新翻譯 |
| ⇄ 按鈕 | 語言互換，將譯文移至輸入區反向翻譯 |
| 📌 按鈕 | 切換視窗置頂 |
| 🔊 按鈕 | 朗讀原文或譯文 |
| 📋 按鈕，或沒有選取文字時按 `Ctrl+C` | 複製譯文 |
| `Esc` | 收起視窗 |
| `F5` | 重新翻譯 |
| `Ctrl+L` | 語言互換 |
| `Alt+G` / `Alt+L` | 切換免費翻譯 / AI 翻譯 |
| `Ctrl` + 滾輪，`Ctrl+0` | 調整文字大小，恢復原本大小 |
| 系統匣左鍵 | 顯示 / 隱藏翻譯視窗（沒有置頂時是叫到最前面） |
| 系統匣右鍵 | 開啟選單（設定、引擎切換、檢查更新、關於等） |

### 翻譯方向

- **非中文** → 自動翻譯為 **繁體中文**
- **中文** → 自動翻譯為你上次為中文選的語言（一開始是 **English**）
- 也可透過下拉選單為眼前這段文字指定語言

---

## ⚙️ 設定說明

| 設定項目 | 說明 | 預設值 |
|---|---|---|
| 翻譯引擎 | 免費翻譯 / AI 翻譯 | 免費翻譯 |
| AI 服務 | Claude / OpenAI / Gemini | Claude |
| API Key | 各服務分別保存的 API Key（DPAPI 加密存儲） | — |
| 模型 | 下拉選擇或自訂模型 ID | 各家預設（claude-haiku-5-5 / gpt-6-luna / gemini-3.5-flash-lite） |
| Base URL | 自訂 OpenAI 相容端點（OpenRouter、Groq、Ollama 等） | 官方端點 |
| 進階設定 | Temperature（只用在 OpenAI 的自訂模型或自訂 Base URL）、譯文長度上限 | 模型預設 / 2048 |
| 連線測試 | 用目前設定實際打一次 API，確認 Key 與模型可用 | — |
| 雙擊間隔 | 兩下 Ctrl+C 最多隔多久 | 400ms |
| 朗讀速度 | 文字轉語音的朗讀速度 | 1.0 |
| 主題 | 跟隨系統 / 淺色 / 深色 | 跟隨系統 |
| 開機自啟動 | 開機時自動啟動 | 關閉 |
| 自動檢查更新 | 每 24 小時檢查一次新版本 | 開啟 |

### 用 Claude 訂閱附的 API 額度

Claude 的 Max、Ultra、Team 方案每個月附有 API 額度，可以直接用在這個工具：

1. 在瀏覽器開啟 claude.ai 的 **Settings → Billing → API credits**，按 **Link organization** 綁定一個 Console 組織。
2. 到 [platform.claude.com](https://platform.claude.com/keys/api-keys) 建立 API Key。
3. 貼到本工具的 **設定 → AI 翻譯設定 → API Key**，按「連線測試」確認後儲存。

細節與限制見[官方說明](https://support.claude.com/en/articles/17154008-monthly-api-credits-for-max-ultra-and-team-plans)。

---

## 🌍 支援語言

<table>
<tr>
<td>🇹🇼 繁體中文</td>
<td>🇨🇳 簡體中文</td>
<td>🇺🇸 English</td>
<td>🇯🇵 日本語</td>
<td>🇰🇷 한국어</td>
</tr>
<tr>
<td>🇫🇷 Français</td>
<td>🇩🇪 Deutsch</td>
<td>🇪🇸 Español</td>
<td>🇧🇷 Português</td>
<td>🇷🇺 Русский</td>
</tr>
<tr>
<td>🇹🇭 ไทย</td>
<td>🇻🇳 Tiếng Việt</td>
<td>🇸🇦 العربية</td>
<td></td>
<td></td>
</tr>
</table>

---

## 🏗️ 技術架構

### 資料流程

```
  使用者按 Ctrl+C × 2
        │
        ▼
  ┌─────────────┐     ┌──────────────┐     ┌──────────────────┐
  │  Keyboard   │────▶│  Clipboard   │────▶│    Language       │
  │  Hook       │     │  Service     │     │    Detector       │
  │  (Win32     │     │  等新內容    │     │    (本機判斷      │
  │   LL Hook)  │     │  進剪貼簿    │     │     語言與方向)   │
  └─────────────┘     └──────────────┘     └────────┬─────────┘
                                                     │
                              ┌───────────────────────┘
                              ▼
                    ┌──────────────────┐
                    │  Translation     │
                    │  Service         │
                    │  (快取＋時限)    │
                    └────────┬─────────┘
                             │
              ┌──────────────┼──────────────┐
              ▼              ▼              ▼
     ┌──────────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐
     │   免費翻譯   │ │  Claude  │ │  OpenAI  │ │  Gemini  │
     │  (備援鏈)    │ │  API     │ │  API     │ │  API     │
     │              │ │          │ │          │ │          │
     └──────┬───────┘ └────┬─────┘ └────┬─────┘ └────┬─────┘
            └──────────────┼────────────┴────────────┘
                           ▼
              ┌──────────────────────┐
              │  Translation Window  │──▶ History Service
              │  (WPF 浮動視窗)     │──▶ TTS Service
              └──────────────────────┘
```

AI 翻譯失敗（額度用完、連不上、拒絕翻譯）時，`Translation Service` 會改走免費翻譯，視窗底下寫明原因。

### 技術棧

| 層級 | 技術 | 說明 |
|---|---|---|
| **UI** | WPF + XAML | 日式主題 ResourceDictionary、DPI 自適應 |
| **翻譯 — 免費** | [GTranslate](https://www.nuget.org/packages/GTranslate) | 免費翻譯服務的非官方封裝，無需 API Key；依序 Microsoft / Google / Google RPC / Bing / Yandex，1.5 秒沒回應就加問下一個 |
| **翻譯 — AI** | [Anthropic](https://www.nuget.org/packages/Anthropic) / [OpenAI](https://www.nuget.org/packages/OpenAI) / Gemini REST | Claude（串流顯示）與 OpenAI 用官方 SDK；Gemini 直接呼叫 REST |
| **韌性** | [Polly](https://www.nuget.org/packages/Polly) | 免費翻譯總時限 20 秒、暫時性錯誤重試 1 次；AI 的時限隨字數增加，失敗改用免費翻譯；成功結果有 LRU 快取 |
| **語音** | System.Speech | Windows SAPI TTS，用系統已安裝的語音 |
| **安全** | System.Security.Cryptography | DPAPI 加密 API Key 與翻譯歷史（CurrentUser scope） |
| **系統整合** | Win32 P/Invoke | 低階鍵盤 Hook、DPI 偵測、Registry 自啟 |
| **自動更新** | GitHub Releases API | 版本偵測 + 下載驗證 + 靜默安裝（3 次重試） |
| **打包** | Inno Setup 6 | 安裝精靈 + 自動下載 .NET Runtime |
| **網站** | Cloudflare Pages | 靜態網站託管（下載連結指向 GitHub） |

### 測試覆蓋

```
408 tests — 0 failures

  單元測試        355 ┃████████████████████████████████████████░░░░░░
  整合測試         53 ┃██████░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░

  翻譯流程 (9)  ·  翻譯管線 (37)  ·  免費翻譯 (18)  ·  AI 翻譯 (74)
  語言偵測 (59) ·  長文與斷行 (13) ·  快取 (8)       ·  設定 (54)
  歷史紀錄 (31) ·  安全驗證 (19)  ·  更新系統 (47)  ·  雙擊偵測 (9)
  視窗與主題 (30)
```

---

## 🔨 從原始碼編譯

### 前置需求

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10/11 x64

### 建置步驟

```bash
# 1. Clone 專案
git clone https://github.com/air92316/DesktopTranslation.git
cd DesktopTranslation

# 2. 還原套件 & 編譯
dotnet build src/DesktopTranslation -c Release

# 3. 執行測試
dotnet test tests/DesktopTranslation.Tests

# 4. 執行程式
dotnet run --project src/DesktopTranslation
```

### 發佈獨立執行檔

```bash
dotnet publish src/DesktopTranslation -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/
```

---

## 📂 專案結構

```
DesktopTranslation/
├── src/DesktopTranslation/
│   ├── Models/           # 資料模型（Settings, Result, History）
│   ├── Services/         # 核心服務（翻譯、熱鍵、TTS、歷史等）
│   ├── Views/            # WPF 視窗與系統匣
│   ├── Helpers/          # Win32 互操作、主題偵測、加密工具
│   ├── Themes/           # 日式淺色 / 深色主題 XAML
│   └── Assets/           # 圖示資源
├── tests/                # 408 項單元測試 & 整合測試
├── installer/            # Inno Setup 安裝腳本
├── docs/                 # 設計規格文件
└── website/              # 官方網站
```

---

## 🤝 貢獻指南

歡迎任何形式的貢獻！

1. **Fork** 這個專案
2. 建立功能分支 (`git checkout -b feature/amazing-feature`)
3. **Commit** 你的變更 (`git commit -m 'feat: add amazing feature'`)
4. **Push** 到分支 (`git push origin feature/amazing-feature`)
5. 建立 **Pull Request**

### Commit 訊息規範

使用 [Conventional Commits](https://www.conventionalcommits.org/) 格式：

```
feat: 新功能
fix: 修復 Bug
docs: 文件更新
refactor: 重構
test: 測試相關
chore: 雜項維護
```

---

## 📄 授權

本專案採用 [MIT License](LICENSE) 授權。

Copyright (c) 2026 **Ramen Cat Studio**. All rights reserved.

---

## ☕ 支持開發

如果這個工具對你有幫助，歡迎請我喝杯咖啡！

<a href="https://buymeacoffee.com/RamenCatStudio" target="_blank">
  <img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" width="200">
</a>

---

<div align="center">

Made with ❤️ by [Ramen Cat Studio](https://github.com/air92316)

[![Buy Me A Coffee](https://img.shields.io/badge/Buy%20Me%20A%20Coffee-FFDD00?logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/RamenCatStudio)

</div>
