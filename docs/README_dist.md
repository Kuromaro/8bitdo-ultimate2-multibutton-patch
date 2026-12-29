# 8BitDo Ultimate Software V2 — Multi-Button Mapping Patch

**English** | [日本語](#日本語)

A non-destructive patcher for **8BitDo Ultimate Software V2** (Windows) that extends button remapping from 1-to-1 to **1-to-many simultaneous button presses**.

It never modifies your original official software; instead, it generates a patched copy in `PatchedApp\`.

> **Tested Hardware**: This patch has **only** been tested and verified on the **8BitDo Ultimate 2 Wireless Controller**. Other controllers are **untested**.

---

## Features

- **Multi-button mapping on all buttons** — Works on both extra/back buttons (`L4`, `R4`, `PL`, `PR`) and standard buttons using an inline selector styled after the official UI. Includes a **Switch to single view (`単一画面に切替`)** button.
- **Horizontal icon strip** — Displays mapped buttons side by side with `+` at the official single-button icon size (borderless). For 4+ buttons, shows the first 2 icons + `+N`. Hovering displays the full mapping and hex mask in a tooltip. Automatically tracks Front/Back tabs.
- **Safety & log suppression** — Leaves the original app untouched, disables `Autoupdate` in `PatchedApp\`, suppresses debug log files (`1.txt`, `2.txt`, `Log\`), and validates constants/structs before patching.

## Requirements

- **OS**: Windows (x64)
- **Running `PatchBuilder.exe`**: No Python or .NET SDK required (self-contained)
- **Running the patched app (`PatchedApp\`)**: **Microsoft .NET Windows Desktop Runtime 6.0 or later (x86)**

## Placement

Place `PatchBuilder.exe` alongside the official software folder:

```text
<any folder>\
├── 8BitDo_Ultimate_Software_V2_Windows\  # Original official software
├── PatchBuilder.exe                      # This patcher
└── README.md
```

(Or place `PatchBuilder.exe` directly in the same folder as `8BitDo Ultimate Software V2.exe`.)

Running it generates `PatchedApp\` in the same directory.

## Installation

1. Close the official 8BitDo software if it is running.
2. Double-click `PatchBuilder.exe`.
   - If the official app is stored elsewhere, drag & drop its folder onto `PatchBuilder.exe`.
3. Wait for `=== DONE: PatchedApp rebuilt successfully ===`.

### Optional CLI flags
```text
PatchBuilder.exe [official-app-folder] [--patch-only] [--no-pause]
```
- `--patch-only`: Re-apply patches only to existing `PatchedApp\*.orig`
- `--no-pause`: Exit without waiting for a keypress

## Usage

1. With the official app closed, launch `PatchedApp\8BitDo Ultimate Software V2.exe` (or `PatchedApp\RunPatched.bat`).
2. Open **Mapping** and click any button to open the multi-button selector.
3. Click buttons to toggle them on/off.
4. Footer buttons:
   - **Save (`保存`)**: Write to the controller and update the icon strip
   - **Clear (`クリア`)**: Clear all selections (save to leave unassigned)
   - **Cancel (`キャンセル`)**: Discard changes and close
   - **Single view (`単一画面に切替`)**: Open the official single-button selector

## Updating for a New Official Version

1. Close `PatchedApp\`.
2. Place/update the official software folder with the new version.
3. Run `PatchBuilder.exe` again.
4. If it exits with `[ERROR]`, internal button definitions or structs may have changed in the new official release.

> Please perform controller firmware updates using the original official software.

## Uninstall

- Delete the `PatchedApp\` folder. The original official software is untouched.
- To revert multi-button mappings stored on the controller, use **Clear** in the patched app or re-sync the profile from the official app.

## Disclaimer

- Unofficial tool, not affiliated with 8BitDo. Use at your own risk.
- Do not run the official software and `PatchedApp\` at the same time.
- If a future official update changes internal UI resource names, the inline selector automatically falls back to a separate window.

---

## 日本語

[English](#8bitdo-ultimate-software-v2--multi-button-mapping-patch) | **日本語**

**8BitDo Ultimate Software V2**（Windows 版）で、公式ソフト上では 1対1 に制限されているボタン割り当てを、**1ボタンに複数ボタン同時押し** まで拡張する非破壊パッチです。

元の公式アプリは一切変更せず、別フォルダ（`PatchedApp\`）にパッチ済みアプリを生成します。

> **動作確認済みコントローラー**：実機で動作確認を行っているのは **8BitDo Ultimate 2 Wireless Controller** のみです。その他のモデルは**未検証**です。

### 主な機能

- **全ボタンでの複数ボタン割り当て** — 背面／追加ボタン（`L4` / `R4` / `PL` / `PR`）だけでなく通常ボタンも対応。公式 UI のスタイルを再利用したインライン画面で、**「単一画面に切替」** から公式画面にも戻れます。
- **アイコン横並び表示** — 公式と同じサイズのアイコンを `+` で横並び表示（枠なし）。4 個以上は先頭 2 個＋`+N`。マウスホバーで全文と 16 進マスクを表示し、表裏タブ切替に自動追従します。
- **安全機能・ログ抑制** — 元アプリは無改造で保持。パッチ版側の `Autoupdate` 無効化、不要ログ（`1.txt` / `2.txt` / `Log\`）の生成抑制、適用前の定数・構造体チェックを行います。

### 動作環境

- **OS**：Windows（x64）
- **パッチ適用時（`PatchBuilder.exe`）**：不要（Python・.NET SDK 不要）
- **パッチ版アプリ起動時**：**Microsoft .NET Windows Desktop Runtime 6.0 以降（x86）**

### 導入・使い方

1. 公式アプリを終了します。
2. `8BitDo_Ultimate_Software_V2_Windows\` の親フォルダ（または `8BitDo Ultimate Software V2.exe` と同じフォルダ）に `PatchBuilder.exe` を置きます。
3. `PatchBuilder.exe` をダブルクリック（別フォルダの場合はドラッグ＆ドロップ）し、`=== DONE: PatchedApp rebuilt successfully ===` を確認します。
4. `PatchedApp\8BitDo Ultimate Software V2.exe`（または `PatchedApp\RunPatched.bat`）を起動し、**マッピング** 画面で任意のボタンをクリックして複数選択します。
5. **保存**／**クリア**／**キャンセル**／**単一画面に切替** で操作します。

オプション：`PatchBuilder.exe [公式アプリフォルダ] [--patch-only] [--no-pause]`

### 公式アップデート時・アンインストール

- **公式アップデート時**：`PatchedApp\` を終了 → 新しい公式版を配置 → `PatchBuilder.exe` を再実行（ファームウェア更新は元の公式アプリ推奨）。
- **アンインストール**：`PatchedApp\` フォルダを削除するだけです。実機側の複数割り当てを戻したい場合は「クリア」または公式アプリから再同期してください。

### 注意事項

- 非公式ツールです。自己責任で利用してください。
- 公式アプリとパッチ版アプリを同時に起動しないでください。
- 将来の公式更新で内部リソース名が変更された場合、インライン UI は自動的に別ウィンドウ表示へ切り替わります。
