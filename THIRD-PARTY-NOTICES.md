# サードパーティ ライセンス通知

本プロジェクト **VersionControlNotifyApp** のソースコードは、リポジトリ直下の [LICENSE](LICENSE)（MIT License）で公開されています。

ただし、本アプリは以下のサードパーティ コンポーネントを利用しており、それらにはそれぞれのライセンスが適用されます。本プロジェクトの MIT License は、これらのコンポーネントのライセンスを置き換えるものではありません。

## 直接依存ライブラリ

| コンポーネント | バージョン | ライセンス | 備考 |
| --- | --- | --- | --- |
| [LibGit2Sharp](https://github.com/libgit2/libgit2sharp) | 0.32.0 | MIT | Git 操作 |
| [libgit2](https://github.com/libgit2/libgit2)（LibGit2Sharp.NativeBinaries 経由） | 2.0.324 | GPL-2.0（リンク例外付き） | 下記「libgit2 について」を参照 |
| [SharpSvn](https://github.com/AmpScm/SharpSvn) | 1.14005.390 | Apache-2.0 | Subversion 操作。Subversion 本体を含む |
| [H.NotifyIcon.WinUI](https://github.com/HavenDV/H.NotifyIcon) | 2.4.1 | MIT | タスクトレイアイコン・通知 |
| [Microsoft.WindowsAppSDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) | 2.7.0 | Microsoft Software License Terms | WinUI 3・アプリ通知・ウィンドウ管理。再頒布可能なバイナリを含む |
| [Microsoft.Extensions.Configuration.Json](https://learn.microsoft.com/dotnet/core/extensions/configuration) | 10.0.0 | MIT | 現在のコードでは未使用 |

## 主な推移的依存関係

| コンポーネント | ライセンス |
| --- | --- |
| H.NotifyIcon / H.GeneratedIcons.System.Drawing | MIT |
| Microsoft.Extensions.* | MIT |
| Microsoft.Web.WebView2 | BSD-3-Clause |
| Microsoft.Win32.SystemEvents | MIT |
| System.Drawing.Common | MIT |
| System.Numerics.Tensors | MIT |
| Microsoft.Windows.AI.MachineLearning | Microsoft Software License Terms |
| Microsoft.WindowsAppSDK.*（Base / Foundation / WinUI / Runtime など） | Microsoft Software License Terms |

## ビルド時のみ使用するパッケージ

以下はビルド・復元時に使用され、通常の配布物には含まれません。

| コンポーネント | ライセンス |
| --- | --- |
| Microsoft.NET.ILLink.Tasks | MIT |
| Microsoft.Windows.SDK.BuildTools | Microsoft Windows SDK ライセンス |
| Microsoft.Windows.SDK.BuildTools.MSIX | Microsoft Windows SDK ライセンス |
| Microsoft.Windows.SDK.BuildTools.WinApp | MIT |

## libgit2 について

libgit2 は **GNU General Public License v2（リンク例外付き）** で提供されています。

リンク例外により、コンパイル済みの libgit2 を他のプログラムにリンクし、その組み合わせを libgit2 のライセンスに由来する制限なしで配布できます。そのため、本アプリ本体を MIT License で配布することは可能です。

ただし、libgit2 自体を改変した場合は、その改変部分に GPLv2 の条件が適用されます。本プロジェクトでは libgit2 のソースコードを改変せず、NuGet パッケージのバイナリをそのまま利用しています。

## バイナリを配布する場合

GitHub でソースコードを公開するだけの場合、各依存パッケージのライセンスは NuGet パッケージに含まれる情報および上記リンク先で確認できます。

実行ファイルを配布する場合は、少なくとも以下を publish フォルダーに同梱してください。

- 本プロジェクトの `LICENSE`
- この `THIRD-PARTY-NOTICES.md`
- Apache-2.0 のライセンス全文（SharpSvn / Subversion）
- libgit2 のライセンス全文（GPLv2 + リンク例外）
- Microsoft Windows App SDK / WebView2 など Microsoft コンポーネントのライセンス条件

Apache-2.0 のライセンス全文: <https://www.apache.org/licenses/LICENSE-2.0>

libgit2 のライセンス全文: <https://github.com/libgit2/libgit2/blob/main/COPYING>

LibGit2Sharp のライセンス全文: <https://github.com/libgit2/libgit2sharp/blob/master/LICENSE.md>

SharpSvn のライセンス情報: <https://github.com/AmpScm/SharpSvn>

H.NotifyIcon のライセンス全文: <https://github.com/HavenDV/H.NotifyIcon/blob/main/LICENSE>

Windows App SDK のライセンス: NuGet パッケージ内の `license.txt`、または <https://learn.microsoft.com/windows/apps/windows-app-sdk/>

## 参考

- MIT License: <https://opensource.org/license/mit>
- Apache License 2.0: <https://www.apache.org/licenses/LICENSE-2.0>
- GNU GPL v2: <https://www.gnu.org/licenses/old-licenses/gpl-2.0.html>
