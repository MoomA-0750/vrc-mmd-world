# 画面の文言の見直し（2026-12-05、土台 1.0.1）

共通の決まり「アプリの画面の日本語（UI の文言）」に合わせて、画面に出る日本語を洗い出して直した記録。

## 見た範囲

- ワールドの中の画面（パネル・タブレット・枠の表示・状態の文字・権限の表示）: `Scripts/DanceSystem.cs`・`DancePermissions.cs`・`DanceSlot.cs`・`DanceTablet.cs`、`Editor/WorldBuilder.cs` が作るボタンと案内
- エディタの画面: マネージャー（`MmdWorldManagerWindow.cs`）、音のずれの窓（`AudioOffsetWindow.cs`）、ダイアログ（`EditorUtility.DisplayDialog`）、ファイルを選ぶ窓の題、メニュー、進み具合の表示
- Inspector の説明（`MmdWorldSettings.cs`・`DanceSong.cs` の Tooltip）
- 作る人に見えるエラー・警告（マネージャーに出る例外の文、組み立ての警告、アバターの取り込みの知らせ、`MmdWorldAvatarExport.cs.txt`）

## 直さなかったもの

- 開発用の記録（`Debug.Log` の「自動確認」「位置」「タブレット: 指先」など、`DevCommands`・`PerfProbe`・自己テスト・EditMode のテスト）: 画面ではなく、エージェントや開発者が読むログ。文の形を変えると、ログを読む確かめの手順に響くので残した
- 組み立てが作る部品の Inspector の説明（`DanceSystem`・`DanceTablet`・`DanceSlot` などの Tooltip）: 組み立てで作り直す中身で、作る人が触る所ではない
- 言葉そのもの: 「土台」「組み立て」「枠」「お手本」は、この土台の仕組みの名前として README・SPEC で使っているので変えていない。ボタンの「ワールドを組み立て直す」も同じ
- すでに決まりに合っていたもの（「削除」「閉じる」「▶ 再生」「■ 停止」「その場: オン/オフ」「曲がありません」など）

## 決め方

- 確かめ・案内・知らせは丁寧語（「〜しますか？」「〜しました」「〜できません」「〜してください」）。「〜が無い」「〜ではない」は「〜がありません」「〜ではありません」
- ボタンは短い名詞・動詞（「〜を削除」「〜を追加」「〜を選択…」「曲に保存」「キャンセル」）。ファイルを選ぶ窓が開くボタンは「…」を付ける
- 消す→削除、足す→追加、写す→コピー、版→バージョン、やめる→キャンセル、入れる/切る（切り替え）→オン/オフ、初期→既定
- ワールドの権限の表示は 管理→管理者、操作できる→操作可、見るだけ→閲覧のみ

## 前後の一覧

「⏎」は改行。`{…}` はあとで入る値。

| ファイル | 前 | 後 |
| --- | --- | --- |
| AudioOffsetWindow.cs | 曲がありません。マネージャーで曲を足してください | 曲がありません。マネージャーで曲を追加してください |
| AudioOffsetWindow.cs | 音をモーションより何秒遅らせるか。音が早いときは + | 音をモーションより何秒遅らせるか。音が早いときは + にします |
| AudioOffsetWindow.cs | 曲に入っている値: {_song.audioOffset:0.000} 秒 | 曲に保存されている値: {_song.audioOffset:0.000} 秒 |
| AudioOffsetWindow.cs | 曲に入っている値と同じ | 曲に保存されている値と同じです |
| AudioOffsetWindow.cs | 曲に入れる | 曲に保存 |
| AudioOffsetWindow.cs | ■ 止める | ■ 停止 |
| AudioOffsetWindow.cs | シーンの Humanoid のモデル（お手本など）。再生中・再生位置を動かしたときに、そのときのポーズにする。空ならシーンのお手本を探す | シーンの Humanoid のモデル（お手本など）です。再生中や再生位置を動かしたときに、その時刻のポーズにします。空のときはシーンのお手本を使います |
| AudioOffsetWindow.cs | 音の山（拍）と、動きの山（振りの区切り）がそろうように、ずれを変える。音が動きより早く聞こえるときは + にする。 | 音の山（拍）と、動きの山（振りの区切り）がそろうように、ずれを調整します。音が動きより早く聞こえるときは + にします。 |
| AudioOffsetWindow.cs | 再生すると、シーンのモデルが踊り、音声もずれを入れて鳴る（Scene ビューか Game ビューで見る）。 | 再生すると、シーンのモデルが踊り、音声もずれを入れて鳴ります（Scene ビューか Game ビューで確認できます）。 |
| AudioOffsetWindow.cs | モーションの動きを読めませんでした（Humanoid のクリップではない） | モーションの動きを読み込めませんでした（Humanoid のクリップではありません） |
| AudioOffsetWindow.cs | 音声の波形を読むには、音声の Import Settings で Load Type を Decompress On Load にする必要があります（再生はできます） | 音声の波形を読むには、音声の Import Settings で Load Type を Decompress On Load にしてください（再生はできます） |
| AudioOffsetWindow.cs | 音声の波形を読めませんでした（再生はできます） | 音声の波形を読み込めませんでした（再生はできます） |
| MmdWorldAvatarExport.cs.txt | VRChat のアバター SDK が無いプロジェクト | VRChat のアバター SDK がないプロジェクトです |
| MmdWorldAvatarExport.cs.txt | {file} に {name} という名前のアバターが無い（あるのは {string.Join( | {file} に {name} という名前のアバターがありません（あるのは {string.Join( |
| MmdWorldAvatarExport.cs.txt | {file} に {name} という名前のアバター（VRC Avatar Descriptor）が無い | {file} に {name} という名前のアバター（VRC Avatar Descriptor）がありません |
| AvatarImporter.cs | アバターのプロジェクトの Unity {version} が見つからない（Unity Hub で入れる） | アバターのプロジェクトの Unity {version} が見つかりません（Unity Hub でインストールしてください） |
| AvatarImporter.cs | VRChat のアバター用のプロジェクトではない:  | VRChat のアバター用のプロジェクトではありません:  |
| AvatarImporter.cs | NDMF が無いプロジェクトなので、Modular Avatar などは適用せずにそのまま取り込んだ | NDMF がないプロジェクトのため、Modular Avatar などは適用せずにそのまま取り込みました |
| AvatarImporter.cs | パッケージ {pkg.name} は見た目に関係しないので入れない（{string.Join( | パッケージ {pkg.name} は見た目に関係しないため、入れませんでした（{string.Join( |
| AvatarImporter.cs | 前に取り込んだアバターの生成物と GUID が重なったので、{remap.Count} 個を付け替えた | 前に取り込んだアバターの生成物と GUID が重なったため、{remap.Count} 個を付け替えました |
| AvatarImporter.cs | 取り込んだ prefab を読めない:  | 取り込んだ prefab を読み込めません:  |
| DanceSong.cs | 複数人のモーションの、2人目以降のパート（.vmd を取り込んだ AnimationClip）。枠1 が motion、枠2 がここの1つ目…と順に踊る。立ち位置はモーションに入っている位置（ステージの中央が原点） | 複数人のモーションの、2人目以降のパート（.vmd を取り込んだ AnimationClip）。枠1 が motion、枠2 がここの1つ目…と順に踊ります。立ち位置はモーションに入っている位置です（ステージの中央が原点） |
| DanceSong.cs | 複数人のモーションの、パートごとの立ち位置のずれ（メートル。x: 踊る人から見て右、z: 前＝客席の方。y は使わない）。0 番目が motion（1人目）、1 番目が parts の1つ目…。配布物の立ち位置がきれいに合っていないときに直す | 複数人のモーションの、パートごとの立ち位置のずれ（メートル。x: 踊る人から見て右、z: 前＝客席の方。y は使わない）。0 番目が motion（1人目）、1 番目が parts の1つ目…。配布物の立ち位置がきれいに合っていないときに調整します |
| DanceSong.cs | 表情だけの .vmd を取り込んだ AnimationClip（配布物で表情が別になっているとき）。組み立てのとき、モーションの表情をこれで上書きする | 表情だけの .vmd を取り込んだ AnimationClip（配布物で表情が別になっているとき）。組み立てのとき、モーションの表情をこれで上書きします |
| DanceSong.cs | シーク・範囲再生の区切りの間隔（秒）。区切りの時刻から踊りを始め直すので、細かいほど Controller が増える | シーク・範囲再生の区切りの間隔（秒）。区切りの時刻から踊りを始め直すため、細かいほど Controller が増えます |
| DanceSong.cs | 区切りの時刻（秒）を直接並べる（フレーズの頭など）。空なら seekStep ごと。0 秒は必ず入る | 区切りの時刻（秒）を直接指定します（フレーズの頭など）。空のときは seekStep ごとに区切ります。0 秒は必ず入ります |
| MmdWorldExport.cs | 土台 {MmdWorldVersion.Version} の {assets.Count} ファイルを書き出しました（曲・アバター・シーン・設定は入れていません）。⏎{path} | 土台 {MmdWorldVersion.Version} の {assets.Count} ファイルを書き出しました（曲・アバター・シーン・設定は含みません）。⏎{path} |
| MmdWorldLibrary.cs | アバター SDK の VRCSDK3A.dll を選ぶ（アバター用のプロジェクトの Packages/com.vrchat.avatars/Runtime/VRCSDK/Plugins/） | アバター SDK の VRCSDK3A.dll を選択（アバター用のプロジェクトの Packages/com.vrchat.avatars/Runtime/VRCSDK/Plugins/） |
| MmdWorldLibrary.cs | VRCSDK3A.dll を選んでください（選んだのは  | VRCSDK3A.dll を選択してください（選択したファイル:  |
| MmdWorldLibrary.cs | {Path.GetFileName(vmdPath)} は{KindName(kind)}なので、曲にはできません | {Path.GetFileName(vmdPath)} は{KindName(kind)}のため、曲にできません |
| MmdWorldLibrary.cs | （踊りの .vmd と一緒にドロップするか、曲の「表情」に入れる） | （踊りの .vmd と一緒にドロップするか、曲の「表情」に入れてください） |
| MmdWorldLibrary.cs | フォルダ {folder} が無い | フォルダ {folder} がありません |
| MmdWorldManagerWindow.cs | 前の版（0.x）の土台のファイルが、前の置き場所に {legacy.Count} 個残っています。1.0.0 から土台はパッケージ（ | 前のバージョン（0.x）の土台のファイルが、前の置き場所に {legacy.Count} 個残っています。1.0.0 から土台はパッケージ（ |
| MmdWorldManagerWindow.cs | ⏎消したあと、.unitypackage で入れた人は、この版の .unitypackage をもう一度 Import してください（曲・設定・シーンは消えません）。 | ⏎削除したあと、.unitypackage で入れた場合は、このバージョンの .unitypackage をもう一度 Import してください（曲・設定・シーンは消えません）。⏎削除するのは土台のファイルだけです。自分で置いたファイルは残ります。 |
| MmdWorldManagerWindow.cs | 前の置き場所の土台を消す（土台のファイルだけ。自分で置いたファイルは残る） | 前の場所にある土台のファイルを削除 |
| MmdWorldManagerWindow.cs | {MmdWorldVersion.DeleteLegacyFiles()} 個消しました | {MmdWorldVersion.DeleteLegacyFiles()} 個のファイルを削除しました |
| MmdWorldManagerWindow.cs | 前の版の土台のファイルが {stale.Count} 個残っています（今の版 {MmdWorldVersion.Version} では消したもの）。残っているとコンパイルできないことがあります。⏎ | 前のバージョンの土台のファイルが {stale.Count} 個残っています（現在のバージョン {MmdWorldVersion.Version} では削除したもの）。残っているとコンパイルできないことがあります。⏎ |
| MmdWorldManagerWindow.cs | 前の版のファイルを消す | 前のバージョンのファイルを削除 |
| MmdWorldManagerWindow.cs | {MmdWorldVersion.DeleteStaleFiles()} 個消しました | {MmdWorldVersion.DeleteStaleFiles()} 個のファイルを削除しました |
| MmdWorldManagerWindow.cs | VR 用の部品（アバター SDK の VRCSDK3A.dll）がありません。このままでは、VR で踊りが体に乗らず（その場で足踏みのようになる）、降りてもトラッキングが戻りません。⏎ | VR 用の部品（アバター SDK の VRCSDK3A.dll）がありません。このままでは、VR で踊りが体に乗らず（その場で足踏みのようになります）、降りてもトラッキングが戻りません。⏎ |
| MmdWorldManagerWindow.cs | VRCSDK3A.dll を選んで入れる | VRCSDK3A.dll を追加… |
| MmdWorldManagerWindow.cs | VRCSDK3A.dll を入れました。スクリプトの読み込みが終わったら、ワールドを組み立て直してください | VRCSDK3A.dll を追加しました。スクリプトの読み込みが終わったら、ワールドを組み立て直してください |
| MmdWorldManagerWindow.cs | 曲を消す | 曲を削除 |
| MmdWorldManagerWindow.cs | 「{song.DisplayTitle}」を消します。Songs の下のこの曲のフォルダ（モーションと音声も）ごと消えます。 | 「{song.DisplayTitle}」を削除しますか？⏎Songs の下のこの曲のフォルダ（モーションと音声も含む）ごと削除されます。 |
| MmdWorldManagerWindow.cs | 消す | 削除 |
| MmdWorldManagerWindow.cs | やめる | キャンセル |
| MmdWorldManagerWindow.cs | 曲を消しました。「ワールドを組み立て直す」でシーンに反映されます | 曲を削除しました。「ワールドを組み立て直す」でシーンに反映されます |
| MmdWorldManagerWindow.cs | 表情だけの .vmd が別になっているとき。モーションの表情をこれで上書きする | 表情だけの .vmd が別になっているときに使います。モーションの表情をこれで上書きします |
| MmdWorldManagerWindow.cs | 複数人のモーションのとき。枠1 がモーション、枠2 がここの1つ目 …と順に踊る。立ち位置は .vmd に入っている位置 | 複数人のモーションのときに使います。枠1 がモーション、枠2 がここの1つ目 …と順に踊ります。立ち位置は .vmd に入っている位置です |
| MmdWorldManagerWindow.cs | 配布物の立ち位置がきれいに合っていないときに直す。右: 踊る人から見て右が +、前: 客席の方が + | 配布物の立ち位置がきれいに合っていないときに調整します。右: 踊る人から見て右が +、前: 客席の方が + |
| MmdWorldManagerWindow.cs | 音をモーションより何秒遅らせるか。音が早いときは + | 音をモーションより何秒遅らせるか。音が早いときは + にします |
| MmdWorldManagerWindow.cs | 音声の波形とモーションの動きを並べて見ながら、再生して合わせるウィンドウを開く | 音声の波形とモーションの動きを並べて見ながら、再生して合わせるウィンドウを開きます |
| MmdWorldManagerWindow.cs | シーク・範囲再生・途中からの参加の区切り。細かいほどステーション用の Controller が増える。区切りの時刻を直接並べたいときは曲のアセットの seekPoints に入れる | シーク・範囲再生・途中からの参加の区切りです。細かいほどステーション用の Controller が増えます。区切りの時刻を直接指定するときは、曲のアセットの seekPoints に入れてください |
| MmdWorldManagerWindow.cs | このモーションは踊りではありません（表情だけ・カメラなど）。組み立てでは飛ばします。消すか、踊りの曲の「表情」に入れてください | このモーションは踊りではありません（表情だけ・カメラなど）。組み立てでは読み飛ばします。削除するか、踊りの曲の「表情」に入れてください |
| MmdWorldManagerWindow.cs | この下だけを探す（Assets/ から書く） | このフォルダの下だけを探します（Assets/ から始まるパス） |
| MmdWorldManagerWindow.cs | 組み立てのとき、探すフォルダの、まだ曲になっていない .vmd から曲を作る（下の「フォルダから曲を探す」と同じ決め方）。切っておけば、自分で足した曲だけになる | 組み立てのとき、探すフォルダの、まだ曲になっていない .vmd から曲を作ります（下の「フォルダから曲を探す」と同じ決め方）。オフにすると、自分で追加した曲だけになります |
| MmdWorldManagerWindow.cs | 探すフォルダの、まだ曲になっていない .vmd から作れる曲を一覧にする。登録は一覧を見てから選ぶ | 探すフォルダの、まだ曲になっていない .vmd から作れる曲を一覧にします。登録する曲は一覧から選べます |
| MmdWorldManagerWindow.cs | なし（同じフォルダに音声が無いか、2つ以上ある） | なし（同じフォルダに音声がないか、2つ以上あります） |
| MmdWorldManagerWindow.cs | 選んだ {_detectedPicked.Count(x => x)} 曲を登録する | 選んだ {_detectedPicked.Count(x => x)} 曲を登録 |
| MmdWorldManagerWindow.cs | 曲を {added.Count} つ登録しました（{string.Join( | {added.Count} 曲を登録しました（{string.Join( |
| MmdWorldManagerWindow.cs | VRChat のアバター用に改変したプロジェクトから、アバターを取り込む。Modular Avatar などは NDMF の手動ベイクで適用した完成形を取り込み、使っているファイルも一緒に写す（Assets/LocalOnly/Avatars の下。リポジトリには入らない）。 | VRChat のアバター用に改変したプロジェクトから、アバターを取り込みます。Modular Avatar などは NDMF の手動ベイクで適用した完成形を取り込み、使っているファイルも一緒にコピーします（Assets/LocalOnly/Avatars の下。リポジトリには入りません）。 |
| MmdWorldManagerWindow.cs | 取り込むあいだ（数分）は、そのプロジェクトを Unity で開かないでおく | 取り込みが終わるまで（数分）、そのプロジェクトを Unity で開かないでください |
| MmdWorldManagerWindow.cs | （VCC に登録されたアバターのプロジェクトが無い） | （VCC に登録されたアバターのプロジェクトがありません） |
| MmdWorldManagerWindow.cs | フォルダを選ぶ… | フォルダを選択… |
| MmdWorldManagerWindow.cs | )}に取り込みました（写したファイル {result.copied}、ワールドに元からあったもの {result.skipped} | )}に取り込みました（コピーしたファイル {result.copied}、ワールドに元からあったもの {result.skipped} |
| MmdWorldManagerWindow.cs | 題名・モーション・音声・音のずれ・立ち位置のずれなどを書き出す。素材はパスと GUID で指すだけ | 題名・モーション・音声・音のずれ・立ち位置のずれなどを書き出します。素材はパスと GUID で指すだけで、中身は含みません |
| MmdWorldManagerWindow.cs | 曲の設定とモーション・音声を .unitypackage にまとめる。別のプロジェクトで Import すれば曲がそのまま入る（スクリプトは入れない） | 曲の設定とモーション・音声を .unitypackage にまとめます。別のプロジェクトで Import すると曲がそのまま入ります（スクリプトは含みません） |
| MmdWorldManagerWindow.cs | 書き出した JSON の設定を戻す。同じモーションの曲は書き戻し、無ければ JSON が指す素材で曲を作る | 書き出した JSON の設定を戻します。同じモーションの曲は書き戻し、なければ JSON が指す素材で曲を作ります |
| MmdWorldManagerWindow.cs | 読み込みました: 足した曲 {r.added}、書き戻した曲 {r.updated} | 読み込みました: 追加した曲 {r.added}、書き戻した曲 {r.updated} |
| MmdWorldManagerWindow.cs | .vmd と音声（wav / mp3 / ogg）をここにドロップ（配布物をまとめてでもよい）⏎踊りの .vmd ごとに曲を足す。表情だけの .vmd は踊りに重ね、カメラの .vmd は飛ばす。音声が1つなら全部に付ける | .vmd と音声（wav / mp3 / ogg）をここにドロップしてください（配布物をまとめてドロップできます）⏎踊りの .vmd ごとに曲を追加します。表情だけの .vmd は踊りに重ね、カメラの .vmd は読み飛ばします。音声が1つなら全部の曲に付けます |
| MmdWorldManagerWindow.cs | 曲を {added.Count} つ足しました（{string.Join( | {added.Count} 曲を追加しました（{string.Join( |
| MmdWorldManagerWindow.cs | 足せませんでした:  | 追加できませんでした:  |
| MmdWorldManagerWindow.cs | {Path.GetFileName(face)}（表情だけのモーション。踊りの .vmd と一緒にドロップする） | {Path.GetFileName(face)}（表情だけのモーションです。踊りの .vmd と一緒にドロップしてください） |
| MmdWorldManagerWindow.cs | 舞台の奥で曲に合わせて踊るモデル（Humanoid の FBX や prefab）。空なら付属の人形。⏎ | 舞台の奥で曲に合わせて踊るモデル（Humanoid の FBX や prefab）です。空のときは付属の人形が踊ります。⏎ |
| MmdWorldManagerWindow.cs | ＋ お手本を足す | ＋ お手本を追加 |
| MmdWorldManagerWindow.cs | ワールドに入れておき、人と同じ枠で踊らせるアバター。どの枠で踊らせるかは、ワールドの中でタブレットの「選ぶ」から決めます（人が入っている枠には出ません）。⏎ | ワールドに入れておき、人と同じ枠で踊らせるアバターです。どの枠で踊らせるかは、ワールドの中でパネル（タブレット）の左の一覧からアバターを選び、枠を押して決めます（人が入っている枠には出ません）。⏎ |
| MmdWorldManagerWindow.cs | ＋ 枠で踊らせるアバターを足す | ＋ 枠で踊らせるアバターを追加 |
| MmdWorldManagerWindow.cs | 表情のメッシュ（Body）が無いので表情は動きません | 表情のメッシュ（Body）がないため、表情は動きません |
| MmdWorldManagerWindow.cs | （無いもの: {string.Join( | （足りないもの: {string.Join( |
| MmdWorldManagerWindow.cs | ⏎Assets/LocalOnly/ のモデルです。リポジトリに入らないので、ほかの人の手元ではシーンから抜けます | ⏎Assets/LocalOnly/ のモデルです。リポジトリに入らないため、ほかの人の手元ではシーンから抜けます |
| MmdWorldManagerWindow.cs | VRChat にアップロード済みで公開（Public）のアバターの ID（avtr_...）。触るとそのアバターに着替えられる台が置かれます。 | VRChat にアップロード済みで、公開（Public）のアバターの ID（avtr_...）です。触るとそのアバターに着替えられる台が置かれます。 |
| MmdWorldManagerWindow.cs | ID の形が違います（avtr_ と36文字の英数字・ハイフン） | ID の形式が正しくありません（avtr_ と36文字の英数字・ハイフン） |
| MmdWorldManagerWindow.cs | ＋ 着替えの台を足す | ＋ 着替えの台を追加 |
| MmdWorldManagerWindow.cs | 入れると頭も振り付けどおりに動く（今は視点も一緒に揺れる）。切ると、頭（視点）はヘッドセットのまま、体だけ踊る | オンにすると、頭も振り付けどおりに動きます（今は視点も一緒に揺れます）。オフにすると、頭（視点）はヘッドセットのまま、体だけ踊ります |
| MmdWorldManagerWindow.cs | 踊っている間、アバターの FX レイヤーを止めて、MMD の表情を出す（FX が表情を上書きするアバターでも表情が動く）。FX にある服の切り替えなども、踊っている間は止まる。（ワールドからは戻せない。ほかの人の手元では、降りたあとも FX が止まったままになり、ジェスチャーの表情や服の切り替えが見えなくなる。着替え直すまで戻らない） | 踊っている間、アバターの FX レイヤーを止めて、MMD の表情を出します（FX が表情を上書きするアバターでも表情が動きます）。FX にある服の切り替えなども、踊っている間は止まります。（ワールドからは戻せません。ほかの人の手元では、降りたあとも FX が止まったままになり、ジェスチャーの表情や服の切り替えが見えなくなります。着替え直すまで戻りません） |
| MmdWorldManagerWindow.cs | 踊っている間も、スティック・WASD で自分の枠ごと動ける。動いた分は全員に同期され、VR の視点も一緒に動く。止めると枠に戻る | 踊っている間も、スティック・WASD で自分の枠ごと動けます。動いた分は全員に同期され、VR の視点も一緒に動きます。止めると枠に戻ります |
| MmdWorldManagerWindow.cs | Play で確かめる | Play で確認 |
| MmdWorldSettings.cs | お手本として舞台の横で踊らせる Humanoid のモデル。空なら付属の人形 | お手本として舞台で踊らせる Humanoid のモデル。空のときは付属の人形が踊ります |
| MmdWorldSettings.cs | ワールドに入れて、人と同じ枠で踊らせるアバター（Humanoid のモデルや VRChat のアバターの prefab）。どの枠で踊らせるかはタブレットの「選ぶ」で決める | ワールドに入れて、人と同じ枠で踊らせるアバター（Humanoid のモデルや VRChat のアバターの prefab）。どの枠で踊らせるかは、ワールドの中でパネルの左の一覧から選びます |
| MmdWorldSettings.cs | VR で踊っているとき、頭も踊りに合わせるか（初期は入れる）。今は、入れると振り付けの頭の動きで視点も揺れる。切ると、頭（視点）はヘッドセットのまま、体だけ踊る | VR で踊っているとき、頭も踊りに合わせるか（既定はオン）。今は、オンにすると振り付けの頭の動きで視点も揺れます。オフにすると、頭（視点）はヘッドセットのまま、体だけ踊ります |
| MmdWorldSettings.cs | 踊っている間、アバターの FX レイヤーを止めて、MMD の表情を出すか（初期は切る）。FX が表情を上書きするアバターでも表情が動く。FX にある服の切り替えなども、踊っている間は止まる。（ワールドからは戻せない。ほかの人の手元では、降りたあとも FX が止まったままになり、ジェスチャーの表情や服の切り替えが見えなくなる。着替え直すまで戻らない） | 踊っている間、アバターの FX レイヤーを止めて、MMD の表情を出すか（既定はオフ）。FX が表情を上書きするアバターでも表情が動きます。FX にある服の切り替えなども、踊っている間は止まります。（ワールドからは戻せません。ほかの人の手元では、降りたあとも FX が止まったままになり、ジェスチャーの表情や服の切り替えが見えなくなります。着替え直すまで戻りません） |
| MmdWorldSettings.cs | 踊っている間も、スティック・WASD で自分の枠ごと動き、動いた先で踊り続けられるようにするか（初期は切る）。動いた分は全員に同期され、VR の視点も一緒に動く | 踊っている間も、スティック・WASD で自分の枠ごと動き、動いた先で踊り続けられるようにするか（既定はオフ）。動いた分は全員に同期され、VR の視点も一緒に動きます |
| MmdWorldSettings.cs | 組み立てのとき、まだ曲になっていない .vmd を autoAddFolder の下から探して、曲を自動で作るか。切っておけば、マネージャーで足した曲だけになる | 組み立てのとき、まだ曲になっていない .vmd を autoAddFolder の下から探して、曲を自動で作るか。オフにすると、マネージャーで追加した曲だけになります |
| MmdWorldSettings.cs | autoAddSongs で .vmd を探すフォルダ（この下だけを探す） | autoAddSongs で .vmd を探すフォルダ（このフォルダの下だけを探します） |
| MmdWorldSettings.cs | マネージャーで消した曲のモーション。autoAddSongs を入れていても、これは曲に戻さない | マネージャーで削除した曲のモーション。autoAddSongs がオンでも、これは曲に戻しません |
| MmdWorldSettings.cs | 着替え用の台に置くアバターの ID（avtr_...）。VRChat にアップロード済みで、公開（Public）のアバターだけが使える | 着替え用の台に置くアバターの ID（avtr_...）。VRChat にアップロード済みで、公開（Public）のアバターだけが使えます |
| MmdWorldSettings.cs | この設定の形の版（土台が読み込むときに今の形に移す。手で変えない） | この設定のデータのバージョン（土台が読み込むときに今の形に移します。手で変更しないでください） |
| MmdWorldSettings.cs | 最後にワールドを組み立てたときの土台の版。今の版と違えば、マネージャーが組み立て直しを促す（手で変えない） | 最後にワールドを組み立てたときの土台のバージョン。現在のバージョンと違うと、マネージャーが組み立て直しを促します（手で変更しないでください） |
| WorldBuilder.cs | [MmdWorld] 「{song.DisplayTitle}」は踊りのモーションではない（表情だけ・カメラなど）ので飛ばす。マネージャーで消すか、踊りの曲の「表情」に入れる | [MmdWorld] 「{song.DisplayTitle}」は踊りのモーションではない（表情だけ・カメラなど）ため、読み飛ばしました。マネージャーで削除するか、踊りの曲の「表情」に入れてください |
| WorldBuilder.cs | [MmdWorld] 「{song.DisplayTitle}」はモーションが短すぎる（区切りが無い）ので飛ばす | [MmdWorld] 「{song.DisplayTitle}」はモーションが短すぎる（区切りがない）ため、読み飛ばしました |
| WorldBuilder.cs | [MmdWorld] VRCAnimatorTrackingControl が無いので、VR では踊りが頭・手・足のトラッキングに上書きされる。アバターの SDK の VRCSDK3A.dll を Assets/LocalOnly/ に入れる（README） | [MmdWorld] VRCAnimatorTrackingControl がないため、VR では踊りが頭・手・足のトラッキングに上書きされます。アバター SDK の VRCSDK3A.dll を Assets/LocalOnly/ に入れてください（README） |
| WorldBuilder.cs | [MmdWorld] VRCAnimatorTrackingControl が無いので、VR では踊りが頭・手・足のトラッキングに上書きされる。アバターの SDK の VRCSDK3A.dll を Assets/LocalOnly/ に入れる（README） | [MmdWorld] VRCAnimatorTrackingControl がないため、VR では踊りが頭・手・足のトラッキングに上書きされます。アバター SDK の VRCSDK3A.dll を Assets/LocalOnly/ に入れてください（README） |
| WorldBuilder.cs | このまま組み立てると、VR では踊りが体に乗らず（その場で足踏みのようになる）、降りてもトラッキングが戻りません。⏎⏎ | このまま組み立てると、VR では踊りが体に乗らず（その場で足踏みのようになります）、降りてもトラッキングが戻りません。⏎⏎ |
| WorldBuilder.cs | アバター用のプロジェクトの Packages/com.vrchat.avatars/Runtime/VRCSDK/Plugins/VRCSDK3A.dll を選ぶと、Assets/LocalOnly/ に写して使います（リポジトリには入りません）。 | アバター用のプロジェクトの Packages/com.vrchat.avatars/Runtime/VRCSDK/Plugins/VRCSDK3A.dll を選ぶと、Assets/LocalOnly/ にコピーして使います（リポジトリには入りません）。⏎⏎このまま組み立てますか？ |
| WorldBuilder.cs | DLL を選んで入れる | DLL を追加… |
| WorldBuilder.cs | やめる | キャンセル |
| WorldBuilder.cs | VRCSDK3A.dll を入れました。スクリプトの読み込みが終わったら、もう一度組み立ててください。 | VRCSDK3A.dll を追加しました。スクリプトの読み込みが終わったら、もう一度組み立ててください。 |
| WorldBuilder.cs | [MmdWorld] お手本の {m.name} は Humanoid ではないので置かない | [MmdWorld] お手本の {m.name} は Humanoid ではないため、置きませんでした |
| WorldBuilder.cs | [MmdWorld] 枠で踊らせるアバターの {m.name} は Humanoid ではないので置かない | [MmdWorld] 枠で踊らせるアバターの {m.name} は Humanoid ではないため、置きませんでした |
| WorldBuilder.cs | [MmdWorld] {model.name} からワールドで使えない部品を {removed} 個外した | [MmdWorld] {model.name} からワールドで使えない部品を {removed} 個外しました |
| WorldBuilder.cs | [MmdWorld] アバター ID の形が違うので台を置かない:  | [MmdWorld] アバター ID の形式が正しくないため、着替えの台を置きませんでした:  |
| WorldBuilder.cs | [MmdWorld] 前の版で組み立てたシーンなので、VRCWorld と明かりのほかは作り直す | [MmdWorld] 前のバージョンで組み立てたシーンのため、VRCWorld と明かりのほかは作り直します |
| WorldBuilder.cs | 枠の「空き」を押すとそこで踊る（自分の枠をもう一度押すとやめる）。左でアバターを選んでから枠を押すと、その枠に置く | 枠の「空き」を押すと、そこで踊ります（自分の枠をもう一度押すとやめます）。左でアバターを選んでから枠を押すと、その枠に置きます |
| DancePermissions.cs | 管理 | 管理者 |
| DancePermissions.cs | 操作できる | 操作可 |
| DancePermissions.cs | 見るだけ | 閲覧のみ |
| DanceSystem.cs | 権限を変えられるのは管理の人だけです | 権限を変更できるのは管理者だけです |
| DanceSystem.cs | 操作の権限がありません（見るだけ） | 操作の権限がありません（閲覧のみ） |
| DanceSystem.cs | （ワールドに⏎アバター無し） | （アバターが⏎ありません） |
| DanceSystem.cs | 置く枠を押す | 置く枠を選択 |
| DanceSystem.cs | 初期:  | 既定:  |
| DanceSystem.cs | マスター（管理） | マスター（管理者） |
| DanceSystem.cs | はじまるまで  | 開始まで  |
