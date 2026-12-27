# WINPREP(1)

## NAME

`winprep` — Windows のプロセス一掃とメモリ解放

## SYNOPSIS

```text
WinPrep.exe kill     [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close] [--keep NAME...]
WinPrep.exe free     [--all] [--trim] [--standby] [--system-ws] [--modified] [--standby-low]
                     [--file-cache] [--registry] [--combine] [--volume-cache]
                     [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close]
WinPrep.exe reset    [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close] [--keep NAME...]
WinPrep.exe shortcut <free|kill|reset|tray> [--desktop] [--start-menu] [--path PATH...] [--force|-f]
WinPrep.exe tray     [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close]
                     [--no-restart] [--backup]
```

## DESCRIPTION

WinPrep は、Windows セッション上の不要プロセスを終了し、ワーキングセットや各種メモリリストを解放するための管理者向け CLI です。

サブコマンドは次のとおりです。

| コマンド | 概要 | 管理者 |
|---|---|---|
| `kill` | ユーザーセッション上のプロセスを終了し、`explorer` を再起動する | 必須 |
| `free` | メモリを解放する | 必須 |
| `reset` | `kill` のあと `free` を連続実行する | 必須 |
| `shortcut` | 上記を起動する `.lnk` を作成する | 不要（.lnk 生成のみ） |
| `tray` | 通知領域（タスクトレイ）のアイコン設定をクリアする | 不要（HKCU のみ） |

`kill` / `free` / `reset` は **管理者権限** が必要です（マニフェストで要求）。

### `kill`

現在のユーザーセッションに属するプロセスを終了対象にし、最後に `explorer` を再起動します。

次は終了しません。

- Session 0（サービス）
- セッション骨格（`csrss` / `winlogon` / `dwm` / `fontdrvhost`）
- `explorer`（直後に入れ替え）、`svchost`、`sshd` / `ssh-agent`、本ツール自身
- **起動元プロセス（祖先）** — 親シェルなど、起動経路上のプロセスは残す
- `--keep` で指定したプロセス名

既定では確認プロンプトが出ます。`--yes` / `-y` でスキップできます。

### `free`

メモリを解放します。

解放処理は **明示指定** です。フラグを何も付けないと何もしません（すべて skipped）。  
まとめて実行する場合は `--all` を使います（Mem Reduct 相当の解放 + プロセス WS トリム）。

| フラグ | 内容 |
|---|---|
| `--all` | 下記をすべて実行 |
| `--trim` | プロセス WS トリム |
| `--standby` | スタンバイリスト解放 |
| `--system-ws` | システムワーキングセット解放（MemoryEmptyWorkingSets） |
| `--modified` | Modified List フラッシュ |
| `--standby-low` | Low Priority Standby 解放 |
| `--file-cache` | システムファイルキャッシュ解放 |
| `--registry` | レジストリキャッシュ解放（Windows 8.1+） |
| `--combine` | メモリリスト結合（Windows 10+） |
| `--volume-cache` | ボリュームキャッシュフラッシュ |

### `reset`

次の順で実行します。

1. `kill`（`--yes` / `--keep` 等を引き継ぐ）
2. `explorer` 再起動（kill 内）
3. `free`（**最強固定**: Mem Reduct 相当 + trim。`free --all` 相当）

`kill` の確認で中止した場合、`free` は実行しません。

### `shortcut`

マウスで叩けるように、現在の `WinPrep.exe` を指す `.lnk` を作ります。

| preset | ファイル名 | 埋め込まれる引数 |
|---|---|---|
| `free` | `WinPrep Free.lnk` | `free --all --verbose` |
| `kill` | `WinPrep Kill.lnk` | `kill --verbose` |
| `reset` | `WinPrep Reset.lnk` | `reset --verbose` |
| `tray` | `WinPrep Tray.lnk` | `tray --backup --verbose` |

- **確認あり**（`-y` は付けない）。非対話で使うときだけ自分で `-y` を足す（`apt -y` と同じ）。
- **`--auto-close` なし**（結果を見てキーで閉じる）。
- Target は **今起動している exe のパス**。Debug で作ると Debug を指すので、配布用は Release から作る。
- アイコンは exe と同階層の `winprep-<preset>.ico`（あれば）。無い場合は exe に埋め込んだアイコン。

配置先:

| 指定 | 結果 |
|---|---|
| なし | デスクトップ（`DesktopDirectory`） |
| `--desktop` / `--start-menu` / `--path` | **指定した場所だけ**（複数可） |
| `--start-menu` | `Environment.SpecialFolder.Programs` |
| `--path` | `.lnk` パス、またはディレクトリ（その下に既定名） |
| `--force` / `-f` | 同名を上書き（なければ存在時は失敗） |

### `tray`

`HKCU\Control Panel\NotifyIconSettings` をキーごと削除し、通知領域のアイコン設定を初期状態に戻します。

次の順で実行します。

1. （`--backup` 時）`reg.exe export` で `.reg` に保存
2. `explorer` 停止（`--no-restart` 時はスキップ）
3. キー削除
4. `explorer` 起動（`--no-restart` 時はスキップ）

削除されるもの:

- アイコン 1 件ごとのサブキー（`ExecutablePath` / `IconGuid` / `IsPromoted` / `StartPos` / `IconSnapshot` など。ビルドや版数の変わるパスで増殖し、消えない残骸になる）
- 直下の `UIOrderList`（並び順）、`Version`、`MigrationStatus`

対象は実行ユーザーの `HKCU` だけで、特権は不要（`app.manifest` のため結果として昇格実行になるが、書き込むのは同じユーザーの `HKCU`）。`explorer` を再起動しないと反映されません。

## OPTIONS

### 共通

| オプション | 説明 |
|---|---|
| `--verbose`, `-v` | Trace を Verbose にする（経過・個別結果）。既定は Information（件数・合計） |
| `--dry-run`, `-n` | 実処理せず予定のみ表示 |
| `--auto-close` | 終了時のキー待ちをしない |
| `-h`, `--help`, `/?` | ヘルプ |

### kill / reset

| オプション | 説明 |
|---|---|
| `--yes`, `-y` | 確認プロンプトをスキップ |
| `--keep NAME...` | 終了対象から外すプロセス名（`.exe` 可。`--keep A B` または `--keep A --keep B`） |

### free

上記 DESCRIPTION の各フラグを参照。

### shortcut

| オプション | 説明 |
|---|---|
| `preset` | `free` / `kill` / `reset` / `tray` |
| `--desktop` | デスクトップに作成 |
| `--start-menu` | スタートメニュー（Programs）に作成 |
| `--path PATH` | 出力パスまたはディレクトリ（複数可） |
| `--force`, `-f` | 同名を上書き |

### tray

| オプション | 説明 |
|---|---|
| `--no-restart` | `explorer` を再起動しない（次回ログオン等で反映） |
| `--backup` | 削除前に `%LocalAppData%\WinPrep\backup\notifyiconsettings-<日時>-<PID>.reg` へ書き出す |

## EXIT STATUS

| code | 意味 |
|---|---|
| 0 | 成功 |
| 1 | 引数エラー / 非 Windows / 非管理者 |
| 2 | kill 段に失敗あり（対象終了失敗、または explorer 再起動失敗） |
| 3 | free 段に失敗あり（trim の Failed、または各解放 API 失敗。trim の AccessDenied は含めない） |
| 4 | kill と free の両方に失敗 |
| 5 | 確認プロンプトで中止（`reset` 時は free 未実行） |
| 6 | tray 失敗（レジストリ削除、または explorer 再起動に失敗） |

## EXAMPLES

```text
# スタンバイだけ解放
WinPrep.exe free --standby

# メモリ解放を一通り実行
WinPrep.exe free --all

# 詳細ログ付き
WinPrep.exe free --standby --verbose

# プロセス一掃 + メモリ解放
WinPrep.exe reset -y

# 特定プロセスは残して一掃
WinPrep.exe reset -y --keep notepad

# プロセスだけ終了
WinPrep.exe kill -y
WinPrep.exe kill -y --verbose
WinPrep.exe kill -y --keep notepad calc

# 予定確認のみ
WinPrep.exe free --all --dry-run --verbose
WinPrep.exe reset -n

# デスクトップに reset 用ショートカット
WinPrep.exe shortcut reset

# デスクトップとスタートメニューに free 用
WinPrep.exe shortcut free --desktop --start-menu

# 任意パス（上書き）
WinPrep.exe shortcut kill --path "D:\Tools\WinPrep Kill.lnk" --force

# トレイ設定クリア用（確認あり・バックアップ付き）
WinPrep.exe shortcut tray

# トレイアイコン設定をクリア（確認あり / explorer 再起動あり）
WinPrep.exe tray
WinPrep.exe tray -y --backup

# 何を消すか中身を見たい
WinPrep.exe tray -n -v

# 設定だけ消して explorer は触らない
WinPrep.exe tray -y --no-restart
```

## BUILD

```text
dotnet build -c Release
```

成果物は `bin/Release/net48/WinPrep.exe` です。

## REQUIREMENTS

- Windows
- .NET Framework 4.8
- 管理者権限

## NOTES

- ログは `%LocalAppData%\WinPrep\logs\` に出力されます。
- 「空きメモリの数値を盛る」ツールではなく、WS トリムと各種リスト解放を行うコマンドです。
- `--standby` 等の成否は OS バージョンや権限状態に依存します。
- トリム直後は一時的に応答性が落ちることがあります。
- `kill` / `reset` は保護対象以外のユーザープロセスを終了します。必要なプロセスは `--keep` で残してください。
- `tray` は `HKCU\Control Panel\NotifyIconSettings` をキーごと削除します。アイコンの表示/非表示と並び順が初期化されるので、状態を残したいときは `--backup` を付けてから実行してください（出力された `.reg` をダブルクリックで復元できます）。
- `tray` が書き込むのは実行ユーザーの `HKCU` だけです。
