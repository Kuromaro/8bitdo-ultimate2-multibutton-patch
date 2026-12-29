# 8BitDo Ultimate 2 関連 リバースエンジニアリング・OSS リファレンス

Ultimate 2 Wireless Controller を中心とした、GitHub 上の関連オープンソースプロジェクト、プロトコル解析知見、および本ワークスペースでの実機検証結果をまとめたリファレンスです。

- 調査日: 2026-12-29
- 対象: 8BitDo Ultimate 2 Wireless（および関連 Ultimate 2.4G / 2C / BT 系）

---

## 1. 全体像・本ワークスペースのアプローチとの違い

| 区分 | アプローチ | 状況 |
| :--- | :--- | :--- |
| **コミュニティの主流** | 公式ソフト（`8BitDo Ultimate Software V2` / `8BitDoAdvance.dll`）を ILSpy・Ghidra 等で逆解析し、**Linux 向けの代替設定ツール（CLI / GUI）を再実装** | 複数の OSS プロジェクトが存在 |
| **本ワークスペース** | Windows の公式アプリ（`8BitDo Ultimate Software V2.dll`）自体に **`Mono.Cecil` で IL パッチ**を当て、通常ボタンを含む全ボタンの複数割り当て UI を追加 | 実装・実機動作確認済み（`PatchedApp/`、`u2-multi-patcher/`、`U2MultiPatchHelper/`） |

調査した範囲では、**公式 Windows アプリ本体に IL パッチを当てて複数ボタン割り当て UI を追加した公開リポジトリは見当たりませんでした。**

---

## 2. 関連 GitHub プロジェクト一覧

### 2.1 代替設定ツール（GUI / CLI / TUI）

#### `MiguelSanzBr/8bitdo-ultimate2-linux`
- URL: https://github.com/MiguelSanzBr/8bitdo-ultimate2-linux
- ドキュメント: https://github.com/MiguelSanzBr/8bitdo-ultimate2-linux/tree/main/docs
  - `docs/PROTOCOL.md`（プロトコル概要）
  - `docs/ULTIMATE_24G.md`（Ultimate 2.4G 系）
  - `docs/ULTIMATE_BT.md`（初代 Ultimate Bluetooth 系）
- 概要:
  - 公式 *8BitDo Ultimate Software V2*（v1.37 時点）の `8BitDoAdvance.dll`（`objdump` / `Ghidra`）および .NET アセンブリ（`ILSpy`）を逆解析して実装された OSS 設定ツール。
  - CLI（`u2ctl`）と GUI（`u2gui`）を提供。Linux 上で `/dev/hidraw` を直接使って通信する。
- 主な機能:
  - プロファイル管理（`S1`〜`S3` の作成・リネーム・有効/無効・バックアップ/復元）
  - ボタンリマップ（前面・肩・`L4`/`R4`・背面 `PL`/`PR`）。コミュニティ情報では追加ボタンへの複数ボタン同時押し割り当てにも対応と報告あり
  - スティックデッドゾーン/範囲、軸反転、スティック/十字キー入替、トリガー範囲/入替、トリガー振動
  - 全体振動、6軸ジャイロ設定
  - LED リング制御（dynamic / hotwheel / custom / off、個別 LED 色・速度）
  - マクロ（名前・トリガー・リピート回数・ステップ記録）
  - リアルタイム入力・バッテリー残量表示（2.4G レシーバ経由）
- 主な対応機種:
  - Ultimate 2 Wireless（USB / 2.4G ドングル）: フル機能
  - Ultimate 2.4G Wireless（Xbox 配列）: USB / 2.4G（`X`/`D` モード別に設定を保持）
  - 初代 Ultimate Bluetooth（Nintendo 配列）: USB（LED・ジャイロなし、リマップ `P1`/`P2` 等に対応）

#### `oguzkaganeren/8bitdo-ultimate2-linux-rs`
- URL: https://github.com/oguzkaganeren/8bitdo-ultimate2-linux-rs
- 概要:
  - `MiguelSanzBr/8bitdo-ultimate2-linux` のプロトコル解析を参考にした、Rust（`gpui-kit`）製のネイティブ Linux デスクトップ設定アプリ。
- 主な機能:
  - プロファイル（`S1`〜`S3`）、ボタンリマップ（背面・追加ボタン含む）、TMR/Hall Effect スティック・トリガー調整、振動、Fire Ring RGB、6軸ジャイロ
  - 非同期同期、自動適用、Undo/Redo、systemd / Waybar 連携の自動プロファイル切替デーモン
  - USB パケットキャプチャ（Wireshark / USBPcap）に基づくバイトオフセット等の記述を含む

#### `s8n/ultimatecontroller-rs`
- URL: https://github.com/s8n/ultimatecontroller-rs
- 概要:
  - Rust 製の 8BitDo Ultimate コントローラー設定ツール／ライブラリ。`docs/protocol.md` にプロトコル仕様を収録。
- 主な機能:
  - 3 プロファイルスロットの読み書き、20 ボタンのリマップ（`P1`/`P2`・連射含む）
  - スティック/トリガー範囲、振動強度、マクロ（プロファイルあたり最大 4 件・18 ステップ）、特殊機能（反転・入替）、モード切替（XInput / Switch Pro / DInput / Mac）
- 制約メモ:
  - ファームウェア更新は非対応（ファームウェアファイルが Jieli SoC 向けに暗号化されているため公式アップデータが必要）。

#### `bybrooklyn/openbitdo`
- URL: https://github.com/bybrooklyn/openbitdo
- 概要:
  - Linux / macOS 向けの非公式・クリーンルーム TUI ユーティリティ（Go / Bubbletea）。
  - デバイス検出、接続診断、プロファイル・キーカスタマイズ（例: Retro 108 キーボード等）に対応。書き込み処理は安全策（ブロック制御）付きで実験的に進められている。

---

### 2.2 プロトコル解析・調査リポジトリ

#### `ascendedent/8bitdo-Linux-Software`
- URL: https://github.com/ascendedent/8bitdo-Linux-Software
- 概要:
  - 公式 *8BitDo Ultimate Software V2* の USB / hidraw 通信解析を進めた初期調査リポジトリ。
  - 読み取り専用の Python 診断ツール（`inventory.py`, `read_config.py` 等）を含み、モデルごとの差異（Ultimate 2C には USB ホスト側設定チャネルがないこと、Ultimate 2 Wireless が 1,592 バイトの設定構造体を使うこと等）が整理されている。

---

### 2.3 ファームウェア解析リポジトリ

#### `jgus-org/8bitdo-2c-re-flake`
- URL: https://github.com/jgus-org/8bitdo-2c-re-flake
- 概要:
  - **8BitDo Ultimate 2C Wireless** および 2.4GHz ドングル（Telink TC32 マイコン）向けの Nix flake / リバースエンジニアリング環境。
  - ベンダーファームウェア、パッチ済みファームウェア（バッテリー報告・ボタンマッピング等）、USB フラッシャー、Ghidra 用 Telink TC32 プロセッサモジュールを同梱。

#### `lanstalor/8bitdo-u2w-switch2`
- URL: https://github.com/lanstalor/8bitdo-u2w-switch2
- 概要:
  - **Ultimate 2 Wireless** のファームウェア挙動・BLE 接続・Nintendo Switch 2 互換性に関する調査・ツール・ドキュメント。

---

## 3. 技術・プロトコル知見まとめ

以下は **GitHub 上の公開資料の要点** と **本ワークスペースでの実機・バイナリ検証結果** を整理したものです。

### 3.1 通信チャンネル（公開資料より）

- Vendor-defined HID コレクション（Usage Page **`0xFF7A`**）を使用。
- レポート形式:
  - Output Report **`0x81`** / Input Report **`0x02`**（1 バイトの Report ID ＋ 63 バイトのペイロード = 計 64 バイト）。
- **Linux 固有の注意点**:
  - ホストがメインの入力エンドポイントを継続的にポーリングしていないと、設定用エンドポイントが応答せず `ETIMEDOUT` になることがある。Linux（`xpad` 等）では設定 I/O 中に `/dev/input/jsN`（または `eventN`）を開いておく必要がある。

### 3.2 Ultimate 2 Wireless の設定構造体・ボタンマッピング（本ワークスペース検証済み）

- 制御クラス（公式 .NET アセンブリ）:
  - `AdvanceSuper.Advances.Ultimate2_4Advance2`
  - `AdvanceSuper.AdvancesUI.Ultimate2_4Advance2UI`
  - `AdvanceSuper.AdvancesUI.BasicAdvanceUIData`
- 設定レコード全体: `custom_config_record_t_u2` = **1,592 バイト (`0x638`)**
- ボタンマッピング領域: `map_key`（型: `mode_map_key_record_t_Pro3[]`、オフセット **`0xE4`**、要素サイズ **92 バイト (`0x5C`)**）
  - 各スロット内: `uint flag` (4B) + `uint[22] key` (88B)
  - 追加ボタンのインデックス: `key[18]` = `AS_P1`, `key[19]` = `AS_P2`, `key[20]` = `AS_P3`, `key[21]` = `AS_P4`
  - 有効フラグ（`enableFlag`）: `0x20200911`（`538970385u`）
- 書き込み API: `8BitDoAdvance.dll!writeUltimate2MapKey`（実体 VA `0x10444300`、603 バイト）
  - .NET 側・ネイティブ DLL 側ともにビットマスクを丸めたり単一ボタンへ制限したりする処理は存在せず、`uint[22]` の生バイトをそのまま送信する。
- **複数ボタン同時押し（32bit ビットマスク OR）の実機検証結果**:
  - `0x00001020`（`0x1000 | 0x0020`）の書き込みで実機の 2 ボタン同時押し動作を確認済み。
  - Switch モード（`gamepad_mode == 0`）では `A↔B` / `X↔Y` の入れ替えが発生するため、[Hook.cs](../U2MultiPatchHelper/Hook.cs) 側でモード別テーブルにしている。

| ビットマスク | XInput モード（`Hook.cs` / `KeyMap` 準拠） | `BasicAdvanceUIData` フィールド名（初期値） |
| :--- | :--- | :--- |
| `0x00002000` | A | `KEY_A_MAP` (8192) |
| `0x00001000` | B | `KEY_B_MAP` (4096) |
| `0x00000010` | X | `KEY_X_MAP` (16) |
| `0x00000020` | Y | `KEY_Y_MAP` (32) |
| `0x00000400` | L1 / LB | `KEY_L1_MAP` (1024) |
| `0x00000800` | R1 / RB | `KEY_R1_MAP` (2048) |
| `0x00004000` | L2 / LT | `KEY_L2_MAP` (16384) |
| `0x00008000` | R2 / RT | `KEY_R2_MAP` (初期値 `131072` → 実行時 `32768`) |
| `0x00000002` | L3 | `KEY_L3_MAP` (2) |
| `0x00000004` | R3 | `KEY_R3_MAP` (4) |
| `0x00000200` | Up | `DIR_UP_MAP` (512) |
| `0x00000100` | Down | `DIR_DOWN_MAP` (256) |
| `0x00000080` | Left | `DIR_LEFT_MAP` (128) |
| `0x00000040` | Right | `DIR_RIGHT_MAP` (64) |
| `0x00000001` | Start | `KEY_START_MAP` (1) |
| `0x00000008` | Select | `KEY_SELECT_MAP` (8) |
| `0x00020000` | Home | `KEY_HOME_MAP` (初期値 `32768` → 実行時 `131072`) |

※ `BasicAdvanceUIData` のコンストラクタ初期値では SN30 Pro+ 旧 HID 互換のため `KEY_R2_MAP = 0x20000` / `KEY_HOME_MAP = 0x8000` となっていますが、新機種（`PID_Xcloud` / `PID_USB_Ultimate` / `PID_USB_Ultimate2` または `!HIDManage.isSN30PlusOldHid()`）では実行時に `AutoR2AndHome()` → `changeKey()` が呼ばれ、`KEY_R2_MAP = 0x8000` / `KEY_HOME_MAP = 0x20000` へ入れ替わります（`AdvanceSuper.Mode.KeyMap` 列挙体は最初からこの値と一致）。`u2-multi-patcher/Program.cs` の `VerifyCompatibility` はコンストラクタ初期値を検証しているため、そちらは `0x20000` / `0x8000` を期待値としています。個別ボタンや Switch モードはファームウェア更新等で差異が出る可能性があるため、変更時は実機で確認してください。

### 3.3 デバイス検出・ハンドシェイク（本ワークスペース検証済み）

- `VID = 0x2DC8` (`11720`)
- 主な PID:
  - `PID_Ultimate2` = `0x6012` (`24594`)
  - `PID_Ultimate2RR`（2.4G ドングル）= `0x6013` (`24595`)
  - `PID_Xinput` = `0x310B` (`12555`)
- `FindHid` の実シグネチャは `bool FindHid(ref device_list)`（`SHid.FindHid_DLL(ushort, ushort)` はデッドコード）。
- `PID_Xinput` (`0x310B`) 接続時、公式アプリは `WriteHidAdvance(getRR_CMD, 64)` → `ReadHidAdvance` の応答から本体 PID（`resp[22] | (resp[23] << 8)` = `0x6012`）を取得する。
- `Reportstate` の実シグネチャは `bool Reportstate(ushort state, bool isPro2)`。

### 3.4 ライブ入力レポート（DInput / レシーバ経由、公開資料より）

※ パケットバリエーションによって位置が異なる場合があります。`MiguelSanzBr/8bitdo-ultimate2-linux` の `docs/` 記載の参考値:

- 背面パドル（`PL` / `PR`）: 34 バイト DInput レシーバレポートの byte 8（bits 2 / 5）等で観測
- 追加バンパー（`L4` / `R4`）: byte 10（bits 0 / 1）等で観測
- バッテリー残量: byte 14 の下位 7 ビット等で観測

---

## 4. 公式機能・他アプローチの参考メモ

- **実機オンボードの同時押しマッピング**: コントローラー単体のショートカット（対象ボタン＋マッピングボタン）で複数ボタン同時押しを登録可能。ただし本ソフトのプロファイルスロット（S1〜S3）からは読み込めない別領域。
- **マクロ機能**: 公式ソフトの `Macro` タブでも複数ボタン同時ステップは登録可能だが、通常のボタンリマップ（ホールド挙動・対象ボタン範囲）とは仕様が異なる。
- **D-Input モード + Steam Input**: D-Input / Android モードで起動して追加ボタンを独立入力として認識させ、OS 側（Steam Input 等）で割り当てる方法。
- **Wine での公式ソフト動作**: GitHub Gist 等に `udev` ルール（`99-8bitdo.rules`）やフォント（`ttf-ms-win10`）設定の手順あり。

---

## 5. 注意事項

- 記載している GitHub リポジトリはすべてサードパーティの非公式プロジェクトです。
- 8BitDo のファームウェア更新や機種リビジョン（Ultimate 2 / Ultimate 2C / Ultimate 2.4G / Ultimate BT 等）によって、パケット形式・PID・対応機能が変わる可能性があります。
- 関連ファイル:
  - [Hook.cs](../U2MultiPatchHelper/Hook.cs)
  - [Program.cs](../u2-multi-patcher/Program.cs)
  - `PatchedApp/RunPatched.bat`（パッチ適用後に自動生成）
