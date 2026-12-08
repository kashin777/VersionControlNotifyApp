# VersionControlNotifyApp

![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![WinUI 3](https://img.shields.io/badge/WinUI-3-0F6CBD)
![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4)

Git / Subversion (SVN) リポジトリの更新をバックグラウンドで監視し、新しいコミット・リビジョンを検知すると Windows の通知で知らせるデスクトップアプリです。WinUI 3 製で、ウィンドウを閉じてもタスクトレイに常駐して監視を続けます。

![MainPage](./imgs/MainPage.png)
![HistoryPage](./imgs/HistoryPage.png)

## 主な機能

- **Git / SVN のマルチリポジトリ監視** — 複数のリポジトリを登録し、一定間隔で最新リビジョンを確認します。
- **更新のデスクトップ通知** — 新しいコミット・リビジョンを検知すると、コミットメッセージとコミット ID を Windows の通知センターへ通知します。通知をクリックすると履歴画面が開きます。通知領域（アクションセンター）に通知を残すかどうかも切り替えられます。
- **通知の除外条件（全リポジトリ共通）** — 指定したユーザー ID（完全一致）やコミットメッセージ（部分一致）に該当する更新を通知から除外できます。
- **最新コミットメッセージの表示** — 設定画面のリポジトリ一覧に、最新リビジョン・最終確認日時とあわせてそのリビジョンのコミットメッセージを表示します。
- **コミット / リビジョン履歴の閲覧** — `git log` / `svn log` 相当の履歴を作成者・日時・メッセージ付きで表示します。リポジトリごとの絞り込みや表示件数の変更も可能です。
- **タスクトレイ常駐** — ウィンドウを閉じても監視を継続します。トレイメニューから設定画面を開く、今すぐチェック、終了ができます。
- **日本語 / 英語 UI** — OS の言語を自動検出、または設定画面から手動で切り替えられます。
- **リポジトリをすぐ開く** — ローカルパスは VS Code（未インストール時はエクスプローラー）、http/https の URL は既定のブラウザで開きます。
- **表示順の並べ替え** — 設定画面の一覧をドラッグ＆ドロップして並べ替えられます。
- **単一インスタンス** — アプリの二重起動を抑止します。

## 動作環境

| 項目 | 内容 |
| --- | --- |
| OS | Windows 10 バージョン 1809 (10.0.17763) 以降 / Windows 11 |
| アーキテクチャ | x64 / x86 / ARM64 |
| ランタイム | 配布ビルドは self-contained のため、.NET ランタイムの別途インストールは不要 |

## 使い方

1. アプリを起動します。起動直後はタスクトレイに常駐し、約 3 秒後に最初のチェックを実行します。
2. **「リポジトリを追加」** から、表示名・種類（Git / SVN）・URL を入力して保存します。
   - 認証が必要な HTTPS リポジトリでは、ユーザー名とパスワード（トークン）を設定できます。
   - ローカルリポジトリのパスも指定できます。
3. 必要に応じて **チェック間隔（分）** と **履歴の表示件数** を変更します。既定値はそれぞれ 5 分、20 件です。
4. **「除外条件」** から、全リポジトリ共通で通知から除外するユーザー ID（1 行に 1 件、完全一致）やコミットメッセージ（1 行に 1 件、部分一致）を設定できます。
5. **「通知領域に通知を残す」** のチェックボックスで、通知バナー表示後にアクションセンターへ通知を残すかどうかを切り替えられます。
6. **「今すぐチェック」** で即時に更新を確認できます。
7. 一覧のボタンから、リポジトリのオープン・履歴表示・編集・削除ができます。
8. ウィンドウを閉じてもアプリは終了しません。終了する場合は、タスクトレイのアイコンを右クリックして **「終了」** を選択してください。

### HTTPS リポジトリの証明書

- HTTPS 接続では、サーバー証明書が Windows で信頼されている必要があります。社内 CA や自己署名証明書を使う場合は、その CA 証明書を Windows の **「信頼されたルート証明機関」** 証明書ストアにインポートしてください。現在のユーザーまたはローカル コンピューターのストアに登録できます。
- 証明書を登録してもエラーになる場合は、接続先ホスト名が証明書の SAN（Subject Alternative Name）に含まれていること、有効期限が切れていないことを確認してください。

### 更新検知について

- Git はリモートの参照（最新コミット）を、SVN は最新リビジョンを確認し、更新があった場合はコミットメッセージと作成者情報も取得します（Git はローカルキャッシュを利用します）。
- リポジトリを登録した直後の初回チェックでは、その時点のリビジョンとコミットメッセージを記録するため通知は行いません。次回以降、リビジョンが変わったときに除外条件に一致しない場合のみ通知します。
- 通知は Windows のアプリ通知を使用し、本文に「`コミットメッセージ (コミットID)`」を表示します。「通知領域に通知を残す」をオフにすると、表示後まもなく通知領域から自動的に削除されます。

### 履歴画面

- 設定画面の時計アイコン、または通知のクリックから開きます。
- Git の履歴取得時は、初回にリポジトリを bare clone してローカルキャッシュを作成し、以降は fetch して表示します。大きなリポジトリでは初回取得に時間がかかる場合があります。
- **「キャッシュを削除して再取得」** で Git のローカルキャッシュを削除し、最新の状態から取得し直せます。

## 設定ファイル

設定は実行ファイルの場所に依存せず、次のフォルダに保存されます。

```text
%LOCALAPPDATA%\VersionControlNotifyApp\
```

| ファイル | 内容 |
| --- | --- |
| `usersettings.json` | 監視間隔、除外条件、通知領域保持設定、リポジトリ一覧、認証情報、最後に確認したリビジョン・コミットメッセージなど |
| `history.json` | 監視チェックの実行履歴（最新 10 件） |
| `language.json` | UI の言語設定（`auto` / `ja-JP` / `en-US`） |

Git の履歴表示用キャッシュは次のフォルダに作成されます。

```text
%LOCALAPPDATA%\VCN\G\
```

> [!WARNING]
> `usersettings.json` のパスワードは平文で保存されます。共用 PC などでは認証情報の扱いに注意してください。

## ビルド

### 必要なもの

- Windows 10 バージョン 1809 以降
- [.NET SDK 10.0.404](https://dotnet.microsoft.com/download/dotnet/10.0)（`global.json` でバージョンを固定しています）
- NuGet パッケージ取得のためのインターネット接続

### ソースから実行

```powershell
git clone https://github.com/kashin777/VersionControlNotifyApp.git
cd VersionControlNotifyApp
dotnet build VersionControlNotifyApp.csproj -c Debug
dotnet run --project VersionControlNotifyApp.csproj
```

Visual Studio Code を使用する場合は、同梱の `.vscode/launch.json`（`WinApp: Launch and Attach`）から起動できます。

### 配布用ビルド

```powershell
dotnet publish VersionControlNotifyApp.csproj -c Release -r win-x64 -p:PublishTrimmed=false
```

- `win-x64` は `win-x86` / `win-arm64` に置き換えられます。
- WinUI 3 およびネイティブ依存関係の互換性のため、配布時は `PublishTrimmed=false` を推奨します。
- 出力先は `bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\` です。

## プロジェクト構成

```text
VersionControlNotifyApp.csproj   プロジェクト設定（.NET 10 / WinUI 3）
App.xaml / App.xaml.cs           アプリ起動、トレイアイコン、単一インスタンス制御
MainWindow.xaml(.cs)             メインウィンドウとページナビゲーション
MainPage.xaml(.cs)               リポジトリ監視設定画面
HistoryPage.xaml(.cs)            コミット / リビジョン履歴画面
Models/                          リポジトリ設定・履歴・ログのモデル
Services/
  AppPaths.cs                    設定ファイルの保存先解決
  ConfigService.cs               設定・履歴の読み書き
  LocalizationService.cs         日本語 / 英語のリソース管理
  MonitorService.cs              定期監視ループと更新検知
  NotificationService.cs         Windows 通知 / トレイ通知
  RepositoryLauncher.cs          エディター・エクスプローラー・ブラウザー起動
  VcsService.cs                  Git / SVN のリビジョン・ログ取得
Resources/                       英語・日本語の UI 文字列
Assets/                          アイコン・タイル画像
```

## 技術スタック

- **フレームワーク**: .NET 10 / WinUI 3 (Windows App SDK)
- **言語**: C# 13
- **主なライブラリ**:
  - [LibGit2Sharp](https://github.com/libgit2/libgit2sharp) — Git リポジトリの参照・ログ取得
  - [SharpSvn](https://github.com/AmpScm/SharpSvn) — Subversion のリビジョン・ログ取得
  - [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) — タスクトレイアイコンと通知
  - [Microsoft.WindowsAppSDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) — WinUI 3、アプリ通知、ウィンドウ管理

## 注意事項・既知の制限

- 認証情報は `usersettings.json` に平文で保存されます。
- 配布用実行ファイルにはコード署名を行っていないため、初回起動時に Windows SmartScreen の警告が表示される場合があります。
- 初回チェックでは通知されません（基準リビジョンの記録のみ）。
- Git の履歴表示では、リポジトリの bare clone をローカルに保持します。
- 自動テストは含まれていません。

## ライセンス

本プロジェクトのソースコードは [MIT License](LICENSE) の下で公開されています。

利用しているサードパーティ ライブラリには、それぞれのライセンスが適用されます。詳細と配布時の注意事項は [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) を参照してください。

## 謝辞

本アプリは以下のオープンソースプロジェクトを利用しています。

- [LibGit2Sharp](https://github.com/libgit2/libgit2sharp)
- [SharpSvn](https://github.com/AmpScm/SharpSvn)
- [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon)
- [Windows App SDK](https://github.com/microsoft/WindowsAppSDK)
