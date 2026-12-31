# FolderMosaic

どのフォルダが容量を使っているかを、数字と面積で見られるWindowsアプリです。

- 左の一覧: フォルダを大きい順に並べ、容量と割合を数字と棒で表示
- 右の図 (ツリーマップ): 面積が大きさを表し、入れ子のフォルダもまとめて表示
- フォルダは青、ファイルはオレンジで表示し、アイコンも付けて区別
- 調べている途中でも結果を表示
- Windowsのライト / ダークモードに対応

## ダウンロード

[Releases](https://github.com/kmr-gks/FolderMosaic/releases/latest) から `FolderMosaic.exe` をダウンロードして実行してください。
64ビット版のWindows 10 / 11で動き、.NETのインストールは不要です。

署名のないexeなので、初回に「WindowsによってPCが保護されました」と出ることがあります。
「詳細情報」→「実行」で起動できます。

## 使い方

フォルダを選んで「調べる」を押します。起動時の引数でフォルダを渡すこともできます。

| 操作 | 動作 |
|---|---|
| クリック | 選択 |
| ダブルクリック、一覧でEnter | フォルダの中を見る |
| Backspace、マウスの戻るボタン | 1つ上へ |
| 右クリック | エクスプローラーで開く、パスのコピー |
| 「管理者として再起動」 | 今のフォルダを管理者の権限で調べ直す (読み取れないフォルダが減ります) |

シンボリックリンクとジャンクションの先は、二重に数えないように除外します。
図では枠と余白の分だけ、入れ子の面積が少し小さくなります。正確な値は数字で確認してください。

## 開発

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) が必要です。

```powershell
dotnet run --project src/FolderMosaic
dotnet test
```

`main` へのプッシュごとに、GitHub Actionsがテストとexeの作成を行います。
`v1.2.3` の形のタグをプッシュすると、exeがReleasesに公開されます。

```powershell
git tag v1.2.3
git push origin v1.2.3
```

- `src/FolderMosaic.Core`: 走査、集計、図の配置計算 (画面に依存しない)
- `src/FolderMosaic`: WPFの画面
- `tests/FolderMosaic.Core.Tests`: Coreのテスト

図の配置には、Bruls、Huizing、van Wijk による squarified treemap (2000年) の手法を使っています。

## ライセンス

[MIT](LICENSE)

[FolderSize](https://github.com/mrange/FolderSize) (Mårten Rånge) に着想を得て、別のアプリとして作りました。
