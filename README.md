# WinPrep

Windows セッション上の不要なプロセスを終了し、メモリ解放や通知領域（タスクトレイ）アイコン設定の初期化を行うための CLI ツールです。

## サブコマンド一覧

| コマンド | 概要 | 処理上の管理者権限 |
|---|---|---|
| `kill` | ユーザーセッション上のプロセスを終了し、`explorer` を再起動する | 任意（届く範囲だけ終了） |
| `free` | プロセスのワーキングセットや各種メモリリストを解放する | 任意（`*` 付き項目は管理者のみ） |
| `reset` | `kill` に続けて `free --all` を実行する | 任意（`free` の `*` 付き項目は管理者のみ） |
| `tray` | 通知領域のアイコン設定（`HKCU`）をクリアする | 不要 |
| `shortcut` | 上記コマンドを起動するショートカット（`.lnk`）を作成する | 不要 |

> 通常は User 権限で起動します。管理者ターミナルから起動するか、右クリックの「管理者として実行」で昇格します。管理者でないときに `*` 付きの操作を指定した場合は、実行せず skip します。

> 解放フラグ名の `*` は管理者権限が必要な項目です。

## 動作環境とビルド

### 動作環境

- Windows
- .NET Framework 4.8
- 通常は User 権限。`*` 付きの解放を行うときだけ管理者権限

### ビルド

```powershell
dotnet build -c Release
```

成果物は `bin/Release/net48/WinPrep.exe` に出力されます。ショートカット用アイコン（`winprep-*.ico`）も同階層にコピーされます。

## よくある使い方

```powershell
# プロセス一掃 + メモリ解放を一括実行（* 付き解放まで行う場合は管理者として実行）
WinPrep.exe reset -y

# 特定プロセスを残して一括実行
WinPrep.exe reset -y --keep notepad

# メモリ解放を一通り実行（確認あり。User 権限では trim のみ）
WinPrep.exe free --all

# 実行予定だけ確認（実際には変更しない）
WinPrep.exe reset --dry-run --verbose

# トレイアイコン設定をバックアップ付きでクリア
WinPrep.exe tray -y --backup

# デスクトップに reset 用ショートカットを作成
WinPrep.exe shortcut reset
```

## 共通オプション

以下のオプションは `kill` / `free` / `reset` / `tray` で共通して使えます。

| オプション | 説明 |
|---|---|
| `--yes`, `-y` | 確認プロンプトをスキップする（非対話環境では必須） |
| `--dry-run`, `-n` | 実処理を行わず、実行予定のみ表示する |
| `--verbose`, `-v` | 詳細ログ（経過・個別結果・メモリ差分など）を表示する。既定は件数・合計のみ |
| `--auto-close` | 終了時のキー入力待ちをしない |
| `-h`, `--help`, `/?` | ヘルプを表示する（全コマンド共通） |

---

## コマンド詳細

### `kill`

現在のユーザーセッションに属するプロセスを終了し、最後に `explorer` を再起動します。User 権限では、届くプロセスだけを終了します。

```text
WinPrep.exe kill [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close] [--keep NAME...]
```

#### 終了しないプロセス（保護対象）

- Session 0（Windows サービス）
- セッション骨格（`csrss` / `winlogon` / `dwm` / `fontdrvhost`）
- `explorer`（終了ループでは残し、直後に再起動で入れ替え）
- `svchost`、`sshd` / `ssh-agent`、本ツール自身（`WinPrep`）
- セキュリティ製品のユーザーセッション側プロセス（`MsMpEng*` / `NisSrv*` / `SecurityHealth*` / `SgrmBroker*` / `MsSense*` / `Sense*`）
- **起動元プロセス（祖先）および自コンソール** — 親シェルや `conhost` など、起動経路上のプロセス
- `--keep` で指定したプロセス名

#### 専用オプション

| オプション | 説明 |
|---|---|
| `--keep NAME...` | 終了対象から外すプロセス名（`.exe` 省略可。`--keep A B` または `--keep A --keep B`） |

#### 使用例

```powershell
WinPrep.exe kill -y
WinPrep.exe kill -y --verbose
WinPrep.exe kill -y --keep notepad calc
```

---

### `free`

ワーキングセットのトリムや各種メモリリストの解放を行います。

```text
WinPrep.exe free [--all] [--trim] [--standby] [--system-ws] [--modified] [--standby-low]
                 [--file-cache] [--registry] [--combine] [--volume-cache]
                 [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close]
```

解放項目は **明示指定** です。フラグを 1 つも指定しない場合は何も実行しません（すべて skip）。まとめて実行する場合は `--all` を使います（Mem Reduct 相当の解放 + プロセス WS トリム）。

`*` 付きの項目は管理者権限が必要です。User 権限で指定した場合は実行せず skip します。`--all` を User 権限で実行した場合は `--trim` だけを行います。

#### 解放フラグ

| フラグ | 内容 |
|---|---|
| `--all` | 下の項目をすべて実行（User 権限では `--trim` のみ） |
| `--trim` | プロセスワーキングセットのトリム |
| `--standby` * | スタンバイリストの解放 |
| `--system-ws` * | システムワーキングセットの解放（`MemoryEmptyWorkingSets`） |
| `--modified` * | Modified List のフラッシュ |
| `--standby-low` * | Low Priority Standby の解放 |
| `--file-cache` * | システムファイルキャッシュの解放 |
| `--registry` * | レジストリキャッシュの解放（Windows 8.1+） |
| `--combine` * | メモリリストの結合（Windows 10+） |
| `--volume-cache` * | ボリュームキャッシュのフラッシュ |

#### 使用例

```powershell
# スタンバイリストだけ解放（管理者として実行）
WinPrep.exe free --standby

# 詳細ログ付きで解放（管理者として実行）
WinPrep.exe free --standby --verbose

# すべて解放（予定確認のみ）
WinPrep.exe free --all --dry-run --verbose
```

---

### `reset`

プロセス一掃とメモリ解放を連続して実行します。

```text
WinPrep.exe reset [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close] [--keep NAME...]
```

#### 実行順

1. `kill` を実行（`--yes` / `--keep` などを引き継ぐ）
2. `explorer` を再起動（`kill` 内）
3. `free --all` 相当の解放を実行（全項目固定。User 権限では `--trim` のみ）

`kill` の確認プロンプトで中止した場合、`free` は実行しません。

#### 専用オプション

| オプション | 説明 |
|---|---|
| `--keep NAME...` | `kill` 段で終了対象から外すプロセス名（`.exe` 省略可、複数指定可） |

#### 使用例

```powershell
WinPrep.exe reset -y
WinPrep.exe reset -y --keep notepad
WinPrep.exe reset -n
```

---

### `tray`

`HKCU\Control Panel\NotifyIconSettings` をキーごと削除し、通知領域（タスクトレイ）のアイコン設定を初期状態に戻します。

```text
WinPrep.exe tray [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close]
                 [--no-restart] [--backup]
```

#### 実行順

1. （`--backup` 指定時）`reg.exe export` で `.reg` ファイルに保存
2. `explorer` を停止（`--no-restart` 指定時はスキップ）
3. `NotifyIconSettings` キーを削除
4. `explorer` を起動（`--no-restart` 指定時はスキップ）

#### 削除されるもの

- アイコン 1 件ごとのサブキー（`ExecutablePath` / `IconGuid` / `IsPromoted` / `StartPos` / `IconSnapshot` など。ビルドや版数ごとにパスが変わって増殖した残骸を含む）
- 直下の `UIOrderList`（並び順）、`Version`、`MigrationStatus`

対象は実行ユーザーの `HKCU` のみです。変更の反映には `explorer` の再起動が必要です。

#### 専用オプション

| オプション | 説明 |
|---|---|
| `--no-restart` | `explorer` を再起動しない（次回ログオン等で反映） |
| `--backup` | 削除前に `%LocalAppData%\WinPrep\backup\notifyiconsettings-<日時>-<PID>.reg` へ書き出す |

#### 使用例

```powershell
# 確認あり・explorer 再起動ありでクリア
WinPrep.exe tray

# バックアップを取って即クリア
WinPrep.exe tray -y --backup

# 削除対象の中身を確認するだけ
WinPrep.exe tray -n -v

# 設定だけ消して explorer は触らない
WinPrep.exe tray -y --no-restart
```

---

### `shortcut`

マウス操作で起動できるよう、現在の `WinPrep.exe` を指すショートカット（`.lnk`）を作成します。

```text
WinPrep.exe shortcut <free|kill|reset|tray> [--desktop] [--start-menu] [--path PATH...] [--force|-f]
```

#### プリセット一覧

| `preset` | ファイル名 | 埋め込まれる引数 |
|---|---|---|
| `free` | `WinPrep Free.lnk` | `free --all --verbose` |
| `kill` | `WinPrep Kill.lnk` | `kill --verbose` |
| `reset` | `WinPrep Reset.lnk` | `reset --verbose` |
| `tray` | `WinPrep Tray.lnk` | `tray --backup --verbose` |

#### ショートカットの仕様

- **確認プロンプトあり**（`-y` は付けません。非対話で使いたい場合だけ手動で `-y` を追加してください）
- **`--auto-close` なし**（実行結果を確認したあとキー入力で閉じます）
- 作成した `.lnk` は **User 権限で起動** します。`*` 付きの解放まで行う場合は、ショートカットを「管理者として実行」にしてください
- リンク先は **実行中の `WinPrep.exe` のパス** です。Debug ビルドから作ると Debug 版を指すため、常用・配布用は Release ビルドから作成してください
- アイコンは exe と同階層の `winprep-<preset>.ico` を使用します。見つからない場合は exe に埋め込まれたアイコンを使います

#### 配置先とオプション

配置先オプションを省略すると、デスクトップ（`DesktopDirectory`）に作成します。1 つ以上指定した場合は **指定した場所だけ** に作成します（複数指定可）。

| オプション | 説明 |
|---|---|
| `--desktop` | デスクトップに作成 |
| `--start-menu` | スタートメニュー（`Environment.SpecialFolder.Programs`）に作成 |
| `--path PATH...` | `.lnk` の出力パス、または配置先ディレクトリ（ディレクトリ指定時は既定のファイル名を使用、複数可） |
| `--force`, `-f` | 同名ファイルが存在する場合に上書きする（未指定時は失敗） |

#### 使用例

```powershell
# デスクトップに reset 用ショートカットを作成
WinPrep.exe shortcut reset

# デスクトップとスタートメニューに free 用を作成
WinPrep.exe shortcut free --desktop --start-menu

# 任意パスへ上書き作成
WinPrep.exe shortcut kill --path "D:\Tools\WinPrep Kill.lnk" --force

# トレイ設定クリア用（確認あり・バックアップ付き）を作成
WinPrep.exe shortcut tray
```

---

## 終了コード

| コード | 意味 |
|---|---|
| `0` | 成功 |
| `1` | 引数エラー / 非 Windows / ショートカット作成失敗 |
| `2` | `kill` 段に失敗あり（対象終了失敗、または `explorer` 再起動失敗。User 権限のアクセス拒否は含めない） |
| `3` | `free` 段に失敗あり（`trim` の Failed、または各解放 API の失敗。`trim` の AccessDenied と、権限不足による skip は含めない） |
| `4` | `kill` と `free` の両方に失敗 |
| `5` | 確認プロンプトで中止（`reset` 時は `free` 未実行） |
| `6` | `tray` 失敗（レジストリ削除、または `explorer` 再起動に失敗） |

## ログと注意点

- **ログ出力先**: 実行ログは `%LocalAppData%\WinPrep\logs\` に保存されます。
- **権限**: 通常は User 権限で起動します。`*` 付きの解放は管理者として実行したときだけ行い、User 権限では skip します。
- **メモリ解放の性質**: 空きメモリの表示を盛るためのツールではなく、WS トリムと各種リスト解放を行うコマンドです。`--standby` などの成否は OS バージョンや権限状態に依存します。
- **トリム直後の挙動**: ワーキングセットをトリムした直後は、ページ再読み込みのため一時的に応答性が落ちることがあります。
- **`kill` / `reset` の注意**: 保護対象以外のユーザープロセスをすべて終了します。残したいプロセスがある場合は `--keep` で指定してください。
- **`tray` のバックアップと復元**: `HKCU\Control Panel\NotifyIconSettings` をキーごと削除するため、アイコンの表示/非表示と並び順が初期化されます。元の状態を残したい場合は `--backup` を付けて実行してください（出力された `.reg` ファイルをダブルクリックすると復元できます）。変更先は実行ユーザーの `HKCU` のみです。
