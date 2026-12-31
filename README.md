# FolderMosaic

どのフォルダが容量を使っているかを、数字と面積で見られる、WindowsとMacのアプリです。

- 左の一覧: フォルダを大きい順に並べ、容量と割合を数字と棒で表示
- 右の図 (ツリーマップ): 面積が大きさを表し、入れ子のフォルダもまとめて表示
- フォルダは青、ファイルはオレンジで表示し、アイコンも付けて区別
- 調べている途中でも結果を表示
- ライト / ダークモードに対応

## ダウンロード

[Releases](https://github.com/kmr-gks/FolderMosaic/releases/latest) からダウンロードしてください。.NETのインストールは不要です。

| パソコン | ファイル |
|---|---|
| Windows 10 / 11 (64ビット) | `FolderMosaic.exe` |
| Mac (Appleシリコン、macOS 15以降) | `FolderMosaic-mac-arm64.zip` |
| Mac (Intel、macOS 15以降) | `FolderMosaic-mac-x64.zip` |

開発元の証明書で署名していないため、初回に警告が出ることがあります。

- Windows: 「WindowsによってPCが保護されました」と出たら、「詳細情報」→「実行」で起動できます。
- Mac: zipを開き、アプリを「アプリケーション」に移します。一度開いて警告を閉じてから、
  「システム設定」→「プライバシーとセキュリティ」→「このまま開く」で起動できます。

## 使い方

フォルダを選んで「調べる」を押します。起動時の引数でフォルダを渡すこともできます。

| 操作 | 動作 |
|---|---|
| クリック | 選択 |
| ダブルクリック、一覧でEnter | フォルダの中を見る |
| Backspace (Macはdelete)、マウスの戻るボタン | 1つ上へ |
| 右クリック | エクスプローラー (MacはFinder) で開く、パスのコピー |
| 「管理者として再起動」 | 今のフォルダを管理者の権限で調べ直す (読み取れないフォルダが減ります) |

シンボリックリンク、ジャンクション、別のディスクのマウント先は、二重に数えないように除外します。
図では枠と余白の分だけ、入れ子の面積が少し小さくなります。正確な値は数字で確認してください。

### Macで読み取れないフォルダを減らす

macOSは、管理者でも「書類」や他のアプリのデータを読ませないことがあります。
「システム設定」→「プライバシーとセキュリティ」→「フルディスクアクセス」でFolderMosaicを許可すると、読めるフォルダが増えます。

## 開発

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) が必要です。

```powershell
dotnet run --project src/FolderMosaic      # Windows版
dotnet run --project src/FolderMosaic.Mac  # Mac版 (画面の確認だけならWindowsでも動きます)
dotnet test tests/FolderMosaic.Core.Tests
dotnet test tests/FolderMosaic.Mac.Tests
```

`main` へのプッシュとプルリクエストごとに、GitHub ActionsがWindowsとMacでテストとアプリの作成を行います。
`v1.2.3` の形のタグをプッシュすると、両方のアプリがReleasesに公開されます。

```powershell
git tag v1.2.3
git push origin v1.2.3
```

- `src/FolderMosaic.Core`: 走査、集計、図の配置計算 (画面に依存しない)
- `src/FolderMosaic`: Windows版の画面 (WPF)
- `src/FolderMosaic.Mac`: Mac版の画面 (Avalonia)
- `packaging/mac`: Macのアプリを組み立てるスクリプト
- `tests/FolderMosaic.Core.Tests`: Coreのテスト
- `tests/FolderMosaic.Mac.Tests`: Mac版の画面を自動で操作するテスト

図の配置には、Bruls、Huizing、van Wijk による squarified treemap (2000年) の手法を使っています。

## ライセンス

[MIT](LICENSE)

[FolderSize](https://github.com/mrange/FolderSize) (Mårten Rånge) に着想を得て、別のアプリとして作りました。
