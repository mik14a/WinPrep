# WINPREP(1)

## NAME

`winprep` — Windows のプロセス一掃とメモリ解放

## SYNOPSIS

```text
WinPrep.exe kill  [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close] [--keep NAME...]
WinPrep.exe free  [--all] [--trim] [--standby] [--system-ws] [--modified] [--standby-low]
                  [--file-cache] [--registry] [--combine] [--volume-cache]
                  [--dry-run|-n] [--verbose|-v] [--auto-close]
WinPrep.exe reset [--yes|-y] [--dry-run|-n] [--verbose|-v] [--auto-close] [--keep NAME...]
```

## DESCRIPTION

WinPrep は、Windows セッション上の不要プロセスを終了し、ワーキングセットや各種メモリリストを解放するための管理者向け CLI です。

サブコマンドは次の3つです。

| コマンド | 概要 |
|---|---|
| `kill` | ユーザーセッション上のプロセスを終了し、`explorer` を再起動する |
| `free` | メモリを解放する |
| `reset` | `kill` のあと `free` を連続実行する |

いずれも **管理者権限** が必要です（マニフェストで要求）。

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

## EXIT STATUS

| code | 意味 |
|---|---|
| 0 | 成功 |
| 1 | 引数エラー / 非 Windows / 非管理者 |
| 2 | kill 段に失敗あり（対象終了失敗、または explorer 再起動失敗） |
| 3 | free 段に失敗あり（trim の Failed、または各解放 API 失敗。trim の AccessDenied は含めない） |
| 4 | kill と free の両方に失敗 |
| 5 | 確認プロンプトで中止（`reset` 時は free 未実行） |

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
