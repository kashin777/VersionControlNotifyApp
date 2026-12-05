# VersionControlNotifyApp

GitやSubversion(SVN)のリポジトリを監視し、更新（新規コミット）があった際にデスクトップ通知を行うWindowsアプリケーションです。

## 主な機能

- **マルチリポジトリ監視**: GitおよびSubversionリポジトリを複数登録して同時に監視できます。
- **デスクトップ通知**: 更新を検知すると、トレイアイコンからの通知やポップアップで知らせます。
- **更新履歴の閲覧**: アプリ内で最近のコミットログ（作成者、日時、メッセージ）を確認できます。
- **多言語対応**: 日本語および英語のUIをサポートしています。

## 技術スタック

- **フレームワーク**: .NET 10 / WinUI 3 (Windows App SDK)
- **言語**: C# 13
- **ライブラリ**:
  - [LibGit2Sharp](https://github.com/libgit2/libgit2sharp): Gitリポジトリ操作用
  - [SharpSvn](https://sharpsvn.open.collab.net/): Subversionリポジトリ操作用
  - [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon): タスクトレイアイコンおよび通知用
  - [Microsoft.Extensions.Configuration](https://learn.microsoft.com/dotnet/core/extensions/configuration): 設定管理（JSON）

## 動作環境

- Windows 10 バージョン 1809 (10.0.17763.0) 以降

