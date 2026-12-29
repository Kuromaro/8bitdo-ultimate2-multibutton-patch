# 8BitDo Ultimate Software V2 — Multi-Button Mapping Patch

**English** | [日本語](#日本語)

A non-destructive patcher for **8BitDo Ultimate Software V2** (Windows) that extends button remapping from 1-to-1 to **1-to-many simultaneous button presses** (32-bit bitmask OR).

It never modifies your original official app folder (`8BitDo_Ultimate_Software_V2_Windows\`); instead, it generates a standalone patched copy in `PatchedApp\`.

> **Tested Hardware**: This patch has **only** been tested and verified on the **8BitDo Ultimate 2 Wireless Controller**. Other controllers (such as Ultimate 2C, Ultimate 2.4G, Ultimate Bluetooth, etc.) are **untested**.

---

## Features

- **Multi-button mapping on all buttons**
  - Available on both extra/back buttons (`L4`, `R4`, `PL`, `PR`) and standard buttons
  - Reuses the official UI styles, icons, and visual theme inline inside `SettingMenuView`
  - Includes a **Switch to single view (`単一画面に切替`)** button to return to the official single-button selector at any time
- **Horizontal icon strip on the mapping screen**
  - Displays multiple mapped buttons side by side with `+` using the official single-button icon size/style (`MappingImageStyle`, borderless)
  - Shows the first 2 icons + `+N` when 4 or more buttons are assigned
  - Hovering a button shows the full mapping text and hex mask in a `ToolTip`
  - Automatically stays synced when switching between Front and Back controller tabs
- **Update resilience & safety checks**
  - Dynamic .NET Single-File Bundle extraction (no hardcoded bundle offsets) and byte-signature patching for `8BitDoAdvance.dll`
  - Verifies 17 `KEY_*_MAP` constants and the `map_key_t_Pro3` layout before patching (aborts safely on mismatch)
  - Automatically sets `Autoupdate` to `False` in `PatchedApp\` to prevent accidental overwrites
- **Debug log suppression**
  - Skips `\1.txt` and `\2.txt` generation in `PatchedApp\8BitDoAdvance.dll`
  - Disables `.NET` side `AdvanceSuper.Tools.LogHelper` (`Log\*.txt` / `.html`)

---

## Requirements

### Applying the patch (prebuilt `PatchBuilder.exe` from GitHub Releases)
- Windows (x64)
- **No Python and no .NET SDK required** (`PatchBuilder.exe` is self-contained and embeds `U2MultiPatchHelper.dll`)
- **To run the generated `PatchedApp\`**: **Microsoft .NET Windows Desktop Runtime 6.0 or later (x86)**

### Building from source
- **.NET SDK** (`U2MultiPatchHelper` targets `net6.0-windows`, `u2-multi-patcher` targets `net8.0`)
- NuGet package **`Mono.Cecil` (0.11.6)** (restored automatically during build)

---

## Quick Start (Using `PatchBuilder.exe`)

1. Download `PatchBuilder.exe` from **GitHub Releases** (verify against `SHA256SUMS.txt` if desired).
2. Place `PatchBuilder.exe` in either:
   - The **parent folder** containing `8BitDo_Ultimate_Software_V2_Windows\`, or
   - The **same folder** as `8BitDo Ultimate Software V2.exe`
3. Close the official 8BitDo software if it is running.
4. Double-click `PatchBuilder.exe` (or drag & drop your official app folder onto `PatchBuilder.exe`).
5. Wait for `=== DONE: PatchedApp rebuilt successfully ===`.

### Command-line options
```text
PatchBuilder.exe [official-app-folder] [--patch-only] [--no-pause]
```
- `--patch-only`: Re-apply IL patches only against existing `PatchedApp\*.orig`
- `--no-pause`: Exit without waiting for a keypress

---

## Usage

1. Make sure the original official app is closed.
2. Launch `PatchedApp\8BitDo Ultimate Software V2.exe` (or `PatchedApp\RunPatched.bat`).
3. Open **Mapping** and click any button (e.g., `R4` or a standard button) to open the multi-button selector.
4. Click buttons to toggle them on/off.
5. Use the footer buttons:
   - **Save (`保存`)**: Write to the controller and refresh the icon strip
   - **Clear (`クリア`)**: Clear all selections (save to leave unassigned)
   - **Cancel (`キャンセル`)**: Discard changes and close
   - **Single view (`単一画面に切替`)**: Open the official single-button selector

> **Tip**: Hover over any button on the mapping screen to view its full mapping and hex bitmask (e.g., `Y+B  (0x00001020)`) in a tooltip.

---

## Building from Source

```powershell
# Rebuild PatchedApp\ locally (no Python required)
.\rebuild_patched.bat

# Publish standalone dist\PatchBuilder.exe and dist\README.md
.\publish_dist.bat
```

### Repository structure
```text
.
├── .github/workflows/release.yml   # Automated GitHub Releases build (win-x64)
├── docs/
│   ├── README_dist.md              # End-user README template bundled in releases
│   └── reference-ultimate2.md      # Reverse-engineering & OSS reference notes (JP)
├── U2MultiPatchHelper/             # WPF multi-select UI & icon badge helper (net6.0-windows)
├── u2-multi-patcher/               # Extractor, native patcher & IL patcher (net8.0 / Mono.Cecil)
├── rebuild_patched.bat             # Local one-command rebuild script
├── publish_dist.bat                # Single-file distribution builder script
├── LICENSE                         # MIT License
└── README.md
```

---

## Updating for a New Official Software Version

1. Close `PatchedApp\` if running.
2. Replace the contents of `8BitDo_Ultimate_Software_V2_Windows\` with the new official release.
3. Re-run `PatchBuilder.exe` (or `rebuild_patched.bat`).
4. Check the verification result:
   - Success: launch the rebuilt `PatchedApp\`.
   - `[ERROR] Compatibility check failed...`: button constants or struct layout changed; inspect and update `u2-multi-patcher/Program.cs` and `U2MultiPatchHelper/Hook.cs`.
   - `圧縮バンドル (Bundle v6+ compression)` error: the bundle extractor needs to be extended.

> Recommended: keep firmware updates and official baseline checks on the untouched `8BitDo_Ultimate_Software_V2_Windows\` copy.

---

## Verified Bitmask Table (Ultimate 2 Wireless / XInput Mode)

| Button | Mask | Notes |
| :--- | :--- | :--- |
| `A` | `0x00002000` | Swapped with `B` in Switch mode |
| `B` | `0x00001000` | Swapped with `A` in Switch mode |
| `X` | `0x00000010` | Swapped with `Y` in Switch mode |
| `Y` | `0x00000020` | Swapped with `X` in Switch mode |
| `L` (`L1`/`LB`) | `0x00000400` | |
| `R` (`R1`/`RB`) | `0x00000800` | |
| `L2` (`LT`) | `0x00004000` | |
| `R2` (`RT`) | `0x00008000` | `KEY_R2_MAP` is `0x20000` initially; switched to `0x8000` at runtime by `AutoR2AndHome()` |
| `L3` (`LS`) | `0x00000002` | |
| `R3` (`RS`) | `0x00000004` | |
| `START` | `0x00000001` | |
| `SELECT` | `0x00000008` | |
| `HOME` | `0x00020000` | `KEY_HOME_MAP` is `0x8000` initially; switched to `0x20000` at runtime by `AutoR2AndHome()` |
| `Up` | `0x00000200` | |
| `Down` | `0x00000100` | |
| `Left` | `0x00000080` | |
| `Right` | `0x00000040` | |

Example: `Y + B` = `0x00000020 | 0x00001000` = `0x00001020`.

---

## Uninstall

- Delete the `PatchedApp\` folder. The original official software is untouched.
- To revert multi-button mappings stored on the controller, use **Clear** in the patched app or re-sync the profile from the official app.

---

## Disclaimer & License

- **Unofficial tool**: Not affiliated with, endorsed by, or supported by 8BitDo. Use at your own risk.
- **No proprietary files redistributed**: This repository and its releases do not include any 8BitDo binaries, assets, or decompiled code.
- **Antivirus false positives**: Unsigned self-contained single-file executables (`PatchBuilder.exe`) may trigger false positives in Windows Defender or other AV tools. Releases are built directly from source via GitHub Actions with `SHA256SUMS.txt` provided; you can also build locally from source.
- **Simultaneous launch**: Do not run the official app and `PatchedApp\` at the same time (they contend for HID access).
- **UI fallback**: If future official updates rename internal UI resources (`MappingSettingButtonStyle_*`, `frame7`, etc.), the inline selector automatically falls back to a standalone window.
- Licensed under the [MIT License](LICENSE).

---

## 日本語

[English](#8bitdo-ultimate-software-v2--multi-button-mapping-patch) | **日本語**

**8BitDo Ultimate Software V2**（Windows 版）において、公式ソフト上では 1対1 に制限されているボタン割り当てを、**1ボタンに複数ボタン同時押し（32bit ビットマスク OR）** まで拡張する非破壊パッチです。

元の公式アプリ（`8BitDo_Ultimate_Software_V2_Windows\`）は一切改変せず、別フォルダ（`PatchedApp\`）にパッチ済み構成を生成します。

> **動作確認済みコントローラー**：実機で動作確認を行っているのは **8BitDo Ultimate 2 Wireless Controller** のみです。その他のモデル（Ultimate 2C / Ultimate 2.4G / Ultimate Bluetooth 等）は**未検証**です。

### 主な機能

- **全ボタンでの複数ボタン割り当て**
  - 背面／追加ボタン（`L4` / `R4` / `PL` / `PR`）だけでなく、通常ボタンも含め全ボタンで設定可能
  - 公式のスタイル・アイコン・背景トーンを再利用し、`SettingMenuView` 内にインライン表示
  - **「単一画面に切替」** ボタンから公式の単一選択画面にもいつでも戻れる
- **マッピング画面でのアイコン横並び表示**
  - 複数割り当て時は公式の単一アイコンサイズ・スタイル（`MappingImageStyle`）をそのまま `+` で横並び表示（枠なし）
  - 4 個以上は先頭 2 個のアイコン＋`+N` 表示
  - ボタンにマウスホバーすると `ToolTip` で全文と 16 進マスクを表示
  - 表面／裏面タブ切替に自動追従
- **公式アップデート追随・安全機能**
  - 固定オフセットに依存しないバンドル展開・`8BitDoAdvance.dll` バイトシグネチャ検索
  - パッチ適用前に `KEY_*_MAP` 定数（17 個）と `map_key_t_Pro3` 構造体を自動検証（不一致時は中止）
  - `PatchedApp\` 側の `Autoupdate` を自動で `False` に設定（パッチ版の意図しない上書き防止）
- **不要なデバッグログの抑制**
  - `PatchedApp\8BitDoAdvance.dll` による `\1.txt`・`\2.txt` の生成をスキップ
  - `.NET` 側 `AdvanceSuper.Tools.LogHelper`（`Log\*.txt` / `.html`）を無効化

### 動作環境

- **パッチ適用時（`PatchBuilder.exe`）**：Windows（x64）。**Python・.NET SDK 不要**（自己完結型単一 exe・`U2MultiPatchHelper.dll` 内蔵）
- **パッチ版アプリ起動時**：**Microsoft .NET Windows Desktop Runtime 6.0 以降（x86）**
- **ソースからビルドする場合**：.NET SDK（`net6.0-windows` / `net8.0`）

### 導入手順（GitHub Releases の `PatchBuilder.exe` を使う場合）

1. **GitHub Releases** から `PatchBuilder.exe` をダウンロードします（必要に応じて `SHA256SUMS.txt` でハッシュを確認）。
2. `8BitDo_Ultimate_Software_V2_Windows\` の**親フォルダ**、または `8BitDo Ultimate Software V2.exe` と**同じフォルダ**に配置します。
3. 公式アプリが起動している場合は終了します。
4. `PatchBuilder.exe` をダブルクリックします（公式アプリフォルダのドラッグ＆ドロップにも対応）。
5. `=== DONE: PatchedApp rebuilt successfully ===` と表示されれば完了です。

オプション：`PatchBuilder.exe [公式アプリフォルダ] [--patch-only] [--no-pause]`

### 使い方

1. 公式アプリを終了した状態で `PatchedApp\8BitDo Ultimate Software V2.exe`（または `PatchedApp\RunPatched.bat`）を起動します。
2. **マッピング** 画面で任意のボタンをクリックし、割り当てたいボタンをトグル選択します。
3. 下部のボタンで操作します：**保存**（実機書込・反映）／**クリア**（選択解除）／**キャンセル**（破棄）／**単一画面に切替**（公式画面を開く）。

### ソースからのビルド

- ローカル再構築：`.\rebuild_patched.bat`（Python 不要）
- 配布 exe 生成：`.\publish_dist.bat`（`dist\PatchBuilder.exe` と `dist\README.md` を出力）

詳細な逆解析・プロトコルメモは [docs/reference-ultimate2.md](docs/reference-ultimate2.md) を参照してください。

### 公式アップデート追随・アンインストール

- **追随**：`PatchedApp\` を終了 → `8BitDo_Ultimate_Software_V2_Windows\` を新版に入れ替え → `PatchBuilder.exe`（または `rebuild_patched.bat`）を再実行。`[ERROR]` で停止した場合は `u2-multi-patcher/Program.cs` / `U2MultiPatchHelper/Hook.cs` を確認してください。
- **ファームウェア更新**：無改造の公式アプリ側で行ってください。
- **アンインストール**：`PatchedApp\` フォルダを削除するだけで元に戻ります（公式アプリは無改造）。

### 免責・ライセンス

- 8BitDo とは無関係の非公式ツールです。自己責任で利用してください。
- 公式バイナリ・アセット・逆コンパイルコードは一切含みません。
- 公式アプリとパッチ版アプリを同時に起動しないでください。
- [MIT License](LICENSE) の下で公開しています。
