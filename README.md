# vrc-mmd-world

画面は日本語と英語に対応している（A UI in Japanese and English）。エディタは OS の言語、ワールドの中は VRChat の言語設定に合わせ、日本語以外は英語になる。メニュー（`MMD World/…`）の項目名はどの言語でも英語。

VRChat の MMD ワールド（曲に合わせて、参加した人のアバターが MMD のモーションで踊る）の土台。

- `.vmd` を Unity に置くと、Humanoid の AnimationClip として取り込まれる（MMD4Mecanim などの外部ツールは使わない）
- 「MMD World/Build World」で、曲の一覧からステージ・踊る枠・ステーション・操作パネル・お手本の人形を作り直す
- 再生・停止・曲の選択と開始時刻だけを同期し、音・お手本・自分の踊りは各自の手元で時刻から合わせる

## 前提

- Unity 2022.3.22f1、VRChat SDK Worlds 3.10.5（UdonSharp・ClientSim 同梱）
- パッケージは `unity/Packages/vpm-manifest.json` から `vrc-get resolve` で入れる（`com.vrchat.*` はリポジトリに入れない）
- 土台（配るもの）は `unity/Packages/io.github.mooma-0750.mmd-world`（このリポジトリでは embedded のパッケージ）。曲・設定・組み立てでできるもの・シーンは `unity/Assets/MmdWorld`、開発用の道具（`PerfProbe`）と EditMode のテストは `unity/Assets/MmdWorldDev`（配らない）

## マネージャー

「MMD World/Manager」のウィンドウで、ワールドに入れるものをまとめて扱う。変えたら「ワールドを組み立て直す」でシーンに反映する。

| 項目 | できること |
|---|---|
| 曲 | `.vmd` と音声（wav / mp3 / ogg）をドロップすると曲が増える（エクスプローラーからでも Project からでもよい。`Assets/MmdWorld/Songs/<題名>/` に写す）。MMD の配布物をまとめて落としてもよい: 踊りの `.vmd` ごとに1曲になり、表情だけの `.vmd` は踊りに重ね（曲の「表情」）、カメラの `.vmd` は飛ばす。音声が1つなら全部の曲に付ける。題名・音のずれの編集、並べ替え、削除。モーションと音声の長さが食い違うと警告する。音のずれは「合わせる…」で、波形を見ながら合わせられる（下の「音のずれを合わせる」）。複数人のモーションは、パートごとに立ち位置をずらせる |
| 書き出し・読み込み | 曲の一覧を「JSON に書き出す」（題名・モーション・音声・音のずれ・区切り・立ち位置のずれ。素材はパスと GUID で指す）、「JSON から読み込む」（同じモーションの曲に設定を書き戻す。無ければ素材を指して曲を作る）、「素材ごと書き出す」（曲の設定とモーション・音声を .unitypackage にまとめる。スクリプトは入れない。別のプロジェクトで Import すればそのまま曲になる）。着替えの台のアバター ID は入れない |
| お手本のアバター | Humanoid のモデルを登録すると、舞台の奥で曲に合わせて踊る。空なら付属の人形。VMD の表情のうちそのアバターにあるものの数も出る |
| 枠で踊らせるアバター | VRChat のアバター（アバター専用の部品は外して置く）を登録すると、人の代わりに枠で踊らせられる。どの枠で踊らせるかは、ワールドの中で、パネルやタブレットの左の「モデル」の一覧からアバターを押し、続けて枠を押して決める（下の「手元のタブレット」） |
| アバターのプロジェクトから取り込む | PC の VRChat のアバター用プロジェクト（VCC に登録されたものか、フォルダを選ぶ）から、アバターをお手本・枠のアバターとして取り込む（下の「アバターのプロジェクトから取り込む」） |
| 着替えの台 | VRChat にアップロード済みで公開（Public）のアバターの ID を登録すると、着替えの台が置かれる |
| ワールド | 踊る人の枠の数（1〜16）、カウントダウンの秒数、VR で頭も踊りに合わせるか（初期は入れる。切ると視点はヘッドセットのまま、体だけ踊る）、フォルダの .vmd から曲を作る（「フォルダから曲を探す」で、登録する前に一覧を見て選ぶ。組み立てのときに自動で作るのは初期は切る） |

購入したアバターをお手本に入れてワールドを公開すると、多くの規約で再配布にあたる。公開するワールドでは、規約で許されたものだけを使う。

設定は `Assets/MmdWorld/Settings.asset` に入る。同じ操作は `MmdWorldLibrary`（`AddSong`・`RemoveSong`・`Move`・`CheckAvatar`）からも呼べる。

VR 用の部品（アバター SDK の VRCSDK3A.dll、下の「VR で踊らせるのに要るもの」）が無いプロジェクトでは、マネージャーの一番上に赤い表示と「VRCSDK3A.dll を追加…」ボタンが出る。エディタから組み立てるときも確かめる（無いまま組み立てると、VR では足踏みになり、降りてもトラッキングが戻らない）。

組み立てでは、踊りでない曲（表情だけ・カメラの `.vmd` を曲にしたもの）と、短すぎて区切りが無い曲は飛ばす。フォルダに置いた `.vmd` を自動で曲にするときも、表情だけ・カメラの `.vmd` は曲にしない。

## 土台を配る・入れる

土台は VPM のパッケージ `io.github.mooma-0750.mmd-world`（表示名「MMD World」）。中身は `Scripts`（U# のギミック。asmdef `MmdWorld.Runtime` と U# 用の定義）・`Editor`（道具。`MmdWorld.Editor`）・`Vmd/Editor`（VMD の取り込み。`MmdWorld.Vmd.Editor`）。曲・アバター・シーン・`Generated`・`Settings.asset` は入らない。要るのは VRChat SDK - Worlds 3.10.5 以上（UdonSharp 入り。package.json の `vpmDependencies`）。

入れ方（作る人）:

- VCC・ALCOM: リポジトリ `https://mooma-0750.github.io/vrc-mmd-world/index.json` を足し、ワールドのプロジェクトに「MMD World」を入れる
- .unitypackage: [Releases](https://github.com/MoomA-0750/vrc-mmd-world/releases) から `io.github.mooma-0750.mmd-world-<版>.unitypackage` を落として Import する。`Packages/io.github.mooma-0750.mmd-world` に入る

どちらも、入れたらマネージャー（「MMD World/Manager」）で曲を足して「ワールドを組み立て直す」を押す。VR で踊らせるには、上の「VR で踊らせるのに要るもの」の DLL も入れる。

配るものの作り方（土台を直す側）:

```bash
python3 tools/vpm/build.py check   # package.json・MmdWorldVersion.Version・CHANGELOG.md の先頭の版がそろっているか
python3 tools/vpm/build.py build   # out/vpm に VPM の zip・.unitypackage・index.json（VPM のリポジトリの一覧）を作る
```

Unity なしで作れる（git で管理しているファイルだけを入れ、同じ中身なら同じ zip になる）。エディタの「MMD World/Export Framework (.unitypackage)」でも同じ形の .unitypackage を書き出せる。

公開は `.github/workflows/release-vpm.yml` を手で動かす（Actions の画面か `gh workflow run release-vpm.yml`）。GitHub Release `v<版>` に zip と .unitypackage を置き、前の一覧に今の版を足した index.json を GitHub Pages に置く。同じ版の Release があれば止まる（同じ版で中身を変えない）。Pages の Source は「GitHub Actions」にしてある。本人用の開発の一覧 [mooma-vpm-dev](https://github.com/MoomA-0750/mooma-vpm-dev)（`https://mooma-0750.github.io/mooma-vpm-dev/index.json`）は、Release の zip を6時間ごとに拾う（すぐ載せるなら `gh workflow run build-listing.yml -R MoomA-0750/mooma-vpm-dev`）。

## 土台を新しくする（作ったワールドの更新）

組み立ては、シーンの「MmdWorld (rebuilt on build - 組み立てで作り直す)」の中だけを作り直す。飾り・明かり・VRCWorld（出現位置とワールド ID）はこの外に置けば、組み立て直しても土台を新しくしても残る。ギミックの置き場所を変えたいときは、この親ごと動かす（位置と向きは組み立て直しても保つ）。親の中に手で置いたものと、親の中のものを指す参照は、組み立て直すと消える。

| 何 | どこ | 土台を新しくすると |
|---|---|---|
| 土台 | `Packages/io.github.mooma-0750.mmd-world`（0.x では `Assets/MmdWorld/Scripts`・`Editor`・`Vmd/Editor`） | 新しい版に置き換わる（自分のファイルは置かない） |
| 曲・設定・アバター | `Songs`・`Settings.asset`・`Assets/LocalOnly` | そのまま（設定は読み込むときに今の形へ移る） |
| 組み立てでできるもの | `Generated`・シーンの親の中 | 組み立て直すと作り直される |
| ワールドの作り込み | シーンの親の外 | そのまま |

手順:

1. `CHANGELOG.md` で、今の版から新しい版までの「更新のしかた」を読む（手作業が要る変更があれば書いてある）
2. VCC・ALCOM で入れた人は、そこで新しい版に上げる。.unitypackage の人は、新しい版の .unitypackage を Import する
3. マネージャーを開き、「前の置き場所に残っています」と出たら「前の場所にある土台のファイルを削除」（.unitypackage の人はそのあともう一度 Import）、「前のバージョンの土台のファイルが残っています」と出たら「前のバージョンのファイルを削除」、「土台が … に変わりました」と出たら「ワールドを組み立て直す」を押す
4. いつもどおりアップロードする（ワールド ID は VRCWorld に残っているので、同じワールドの更新になる）

土台を直す側の決まり（`AGENTS.md`）: 作る人のワールドに影響する変更は、`Editor/MmdWorldVersion.cs` の版を上げて `CHANGELOG.md` に書き、`package.json` の `version` も同じ版にする（`tools/vpm/build.py check` で確かめる）。設定の項目の名前を変えるときは `[FormerlySerializedAs]` を付けるか、`MmdWorldSettings.dataVersion` を上げて `Migrate` に移し方を足す。

## アバターのプロジェクトから取り込む

マネージャーの「アバターのプロジェクトから取り込む」で、プロジェクトを選んで「アバターを探す」を押すと、シーン・prefab の中の VRC Avatar Descriptor の付いたアバターが並ぶ（ファイルを読むだけで、Unity では開かない）。「お手本に」「枠のアバターに」を押すと取り込む。

1. アバターのプロジェクトを、裏でバッチモードの Unity で開く（取り込むあいだ数分は、そのプロジェクトを Unity で開かないでおく）。書き出し用のスクリプト（土台の `Editor/AvatarExporter/MmdWorldAvatarExport.cs.txt`）を一時的に置いて動かす
2. NDMF があれば手動ベイク（`AvatarProcessor.ManualProcessAvatar`）で、Modular Avatar などをビルドのときと同じように適用した完成形を作る。ワールドで使えない部品（Avatar Descriptor・ツールの部品）は外し、PhysBone は残す
3. 使っているファイルを GUID ごと `Assets/LocalOnly/Avatars/<名前>/` に写す（ワールドに同じ GUID があれば写さない）。パッケージのもののうち見た目に要るもの（lilToon などのシェーダー）は、パッケージのフォルダの形のまま `Assets/LocalOnly/Avatars/_Packages/` に写す（スクリプトは写さない）。VRChat の SDK や FaceEmo などのツールのパッケージは入れない（アバターの SDK はワールドの SDK と同居できない。ワールドの `Packages` は変えない）
4. アバターのプロジェクトに置いたスクリプトと、書き出し・ベイクで増えたものを消し、お手本か枠のアバターに登録する

`Assets/LocalOnly` はリポジトリに入らない。購入したアバターを入れたワールドを公開すると多くの規約で再配布にあたるので、公開するワールドでは規約で許されたものだけを使う。

## 音のずれを合わせる

「MMD World/Align Audio Offset」（マネージャーの曲の「合わせる…」）のウィンドウで、音のずれ（音をモーションより何秒遅らせるか）を合わせる。

- 上に音声の波形、下にモーションの動きの大きさ（Humanoid の筋肉のカーブの変化の合計。振りの止め・跳ねが山になる）を、モーションの時刻でそろえて並べる。ずれを変えると音声の波形が横に動く
- 「▶ ここから再生」で、音声とシーンのモデル（空ならお手本）の踊りを、ずれを入れたまま一緒に流す。波形をクリックすると再生位置が動く
- ±0.01 秒・±0.1 秒のボタンか数値で合わせ、「曲に保存」で曲に保存する
- 波形を読むには、音声の Import Settings の Load Type が Decompress On Load である必要がある（違えば注意が出る。再生はできる）

## 手元のタブレット

踊っている間は体がステーションに固定されて、舞台の横のパネルまで行けないので、手元に浮かぶタブレットでも操作できる（自分の手元にだけ出る）。舞台の横のパネルも同じ画面（「閉じる」とキーの表示が無いだけ）で、クリック（VR ではレーザー）で押す。

| | 出し方 | 押し方 |
|---|---|---|
| VR | 左右どちらかの手のグリップを2回続けて握る（0.5 秒以内。もう一度2回握ると消え、もう一方の手で2回握ると持ち替える）。その手のひらの少し上に、画面が目の方を向いて出て、そのまま手の位置と向きに付いていく（`DanceTablet.vrScale`・`palmHeight`）。同じ手で素早く3回握ると、その手の少し先にワールドに止めて置かれ、握った手の指先で押せる（片手だけで出して押せる。`fixedAhead`）。踊っていないときにスティックで移動しようとすると消える | 手に持っているときはもう一方の手、ワールドに置いたときは握った手の指先の目印（オレンジの小さな球）でボタンの面を押し込む。指先が近づくとボタンが明るくなり、押すと振動する。踊っている間はアバターの手が踊りで動くので、アバターの手ではなく実際のコントローラーの位置を使っている |
| デスクトップ | T キー。踊っていないときに WASD で移動しようとすると消える | 画面についてくるので、ボタンに書いたキーで押す |
| スマホ（タッチ） | 画面の右下の「メニュー」ボタンをタップ | 画面についてくるので、ボタンをタップする |

画面は3つに分かれている。

- **中央**: 曲の題名・状態・シークバー、枠の列、再生などのボタン
  - **枠の列**（F1〜F4、ページ送り F5・F6）: 「空き」を押すと、自分がその枠で踊る。自分の枠をもう一度押すとやめる。ワールドのアバターが置かれた枠を押すと外す。複数人のモーションでは、その枠が踊るパートの名前も出る
  - 再生（1）・停止（2）・区切りのシーク（3・4）・プレビュー（5）・ループ（6）・範囲の開始と終了（7〜0）・閉じる
  - **その場**（K）: オンにすると、振り付けの移動を抜いた踊りで、枠の位置から動かずに踊る（複数人のモーションでも隊形に入らない）。踊っている途中なら次の区切りから。オフ（ふだん）なら、体は振り付けどおり移動する。どちらでも、VR の視点はステーションに付いていて動かない（ステーションは動かさず、移動はアニメーションで出している）。踊る人ごとの選択で、ほかの人からも同じように見える
- **左: モデル**（Z〜M、ページ送り , .）: ワールドのアバター（マネージャーの「枠で踊らせるアバター」）。押してから枠を押すと、その枠で踊らせる。もう一度押すと選ぶのをやめる。ほかの枠で踊っているものは灰色
- **右: 曲**（Q・E・R・Y・U・I・O、ページ送り [ ]）: 押すとその曲にする（再生中は変えられない）。今の曲は黄色。複数人のモーションは人数が付く

指先の目印とコントローラーの位置のずれは、立っている間に、アバターの人差し指の先とコントローラーの位置関係を測って決める（コントローラーの種類ごとに、VRChat が手の位置を合わせているため。`DanceTablet.measureFingerOffset`）。踊っている間はアバターの手が踊りで動くので測らず、最後に測った値を使う。指の骨が無いアバターでは決め打ちの `DanceTablet.fingerOffset` を使う。

## 複数人のモーション

MMD の複数人のダンスは、踊る人ごと（センター・左・右 など）に .vmd が分かれている。曲にパートとして持たせると、枠1 が1人目、枠2 が2人目 …と枠の順に割り当てて同時に踊る（パートより枠が多ければ先頭から繰り返す）。

- 立ち位置は、各パートの .vmd に入っている位置のまま。ステージの中央（枠の並びの真ん中）を原点にして踊るので、隊形や入れ替わりもそのまま出る。枠の位置は「どのパートを踊るか」だけに使う
- マネージャーにまとめてドロップすると、名前の末尾だけが違う .vmd（`_center`・`_left`・`_right`・`_1`・`-L`・`センター`・`左` など）を1曲のパートにまとめる（センター → 左 → 右 → そのほかの順）。曲の「2人目のパート」などの欄でも足せる
- お手本の人形も、先頭から順にパートを踊る
- 「その場」をオンにした人は、隊形の位置ではなく自分の枠の位置でその場で踊る
- 配布物の立ち位置がきれいに合っていないときは、マネージャーの曲の「立ち位置のずれ（m）」で、パートごとに右（踊る人から見て右が +）・前（客席の方が +）にずらす。踊る人・ワールドのアバター・お手本に効く

## VR で踊らせるのに要るもの（アバター SDK の DLL）

VR では、ステーションに座っていても頭・手・足がトラッキングのままで、踊りを上書きする（その場で足踏みするような見た目になる）。座っている間は体を踊りに任せるよう、ステーションの Controller に VRC Animator Tracking Control を付ける。頭も踊りに合わせる。踊っている間、ステーションは動かさず振り付けの移動はアニメーションで出すので、VR の視点は止まったまま、アバターの体と頭だけが踊る。マネージャーの「VR で頭も踊りに合わせる」を切ると、頭（視点）はヘッドセットのまま体だけ踊る。

この部品はアバターの SDK にしかなく、ワールドの SDK には無い（[VRChat への要望](https://feedback.vrchat.com/feature-requests/p/move-vrcanimatortrackingcontrol-to-sdk-base)）。SDK の DLL はこのリポジトリには入れられないので、各自で入れる。

1. アバター用のプロジェクト（VCC で VRChat SDK - Avatars を入れたもの）の `Packages/com.vrchat.avatars/Runtime/VRCSDK/Plugins/VRCSDK3A.dll` を、`unity/Assets/LocalOnly/VRChatAvatarSDK/` にコピーする（LocalOnly はリポジトリに入らない）
2. `MMD World/Build World` を実行する（DLL が無いと警告が出て、トラッキング制御なしで組み立てる。デスクトップでは違いは出ない）

踊りの Controller が全身をアニメーションにしたまま降りると、トラッキングが戻らない。そのため降りるときは、もう一方のステーションへ、全身をトラッキングに戻すだけの Controller（`Generated/Station/Restore.controller`）で乗り換え、0.5 秒後に降りる。

ステーションには出入りを知らせる Udon（`DanceStation`）が付いていて、ワールドが座らせたのではないのに座った場合は、すぐに（トラッキングを戻して）降ろす。出入りは VRChat のログに `[MmdWorld] ステーションに入った / 出た` と出る。

## 踊りながら動く

踊っている間もスティック（VR）・WASD（デスクトップ）で自分の枠ごと動ける。マネージャーの「ワールド」の「踊りながら動ける」（初期は入れる）・速さ・枠から離れられる距離で決める（`DanceSystem.driveWhileDancing`・`driveSpeed`・`driveRadius` に入る）。止めると枠の位置に戻る。踊っている間は、スティック・WASD で動いてもタブレットは消えない。体はステーションに座ったままで、VRChat の歩きの代わりにステーションの親を入力の分だけ動かし、動かした分を枠が同期する（乗り物のワールドと同じ仕組み）。

座っている間は、VR の視点（プレイエリア）もステーションに付いて動く。踊りの移動ではステーションを動かさないので視点は止まったままだが、この機能で動かした分は視点も一緒に動く。VR で部屋の中を実際に歩けば、頭のトラッキングを踊りに渡しているので、アバターは踊り続けたまま視点だけ離れられる。

ステーションは Disable Station Exit にしてあり、スティックを倒しても降りない。降りるのは、枠の台・タブレットの「踊る / やめる」・停止から。

試して採らなかった方法: ステーションの Player Mobility を Mobile にすると、踊りは流れるが、体がステーションから離れた場所に残り、ステーションを動かしても（踊りの軌跡）ついてこなかった。

## 曲を足す（フォルダに置く方法）

ふだんはマネージャーにドロップして足す。フォルダに置いて足したいときは、マネージャーの「ワールド」の「フォルダから曲を探す」を押す。ドロップしたときと同じ決め方（複数人のパート・表情・音声をまとめる）で曲の候補が一覧になり、選んだものだけを、ファイルはその場所のまま曲にする。「組み立てのときに自動で作る」を入れると、組み立てのたびに同じことをする（初期設定では切ってある。以前は `Assets` の下を全部探していて、購入物などの .vmd まで勝手に曲になった）。

1. `.vmd` と音声ファイルを、同じフォルダに入れて「探すフォルダ」（初期値 `Assets/MmdWorld/Songs`）の下に置く（1フォルダ1曲）
2. `MMD World/Build World` を実行する
   - `.vmd` に対応する曲の設定（`DanceSong`）が無ければ、同じフォルダに作られる。音は、そのフォルダに音声が1つだけあれば自動で入る
   - マネージャーで消した曲のモーションは、また曲にはしない（`Settings.asset` の `ignoredMotions` に入る）
   - 題名・音のずれ（`audioOffset`）・並び順（`order`）は `DanceSong` で直し、もう一度組み立てる
3. モーションの見た目が合わないときは、`.vmd` の Inspector で `armAngle`（元のモデルの腕の下がり具合）を変えて Apply する

シーン（`Assets/MmdWorld/Scenes/MmdWorld.unity`）は毎回作り直すので、手で置いたものは残らない。変えたいところは土台の `Editor/WorldBuilder.cs` の方を直す。

## しくみ

ファイルの場所は、土台のパッケージ（`unity/Packages/io.github.mooma-0750.mmd-world`）からのパス。

| 部分 | ファイル | 中身 |
|---|---|---|
| VMD の読み込み | `Vmd/Editor/VmdReader.cs` | ボーン・モーフ・IK の有効/無効を読む。カメラ・照明は読み飛ばす |
| MMD の姿勢 | `Vmd/Editor/MmdSkeleton.cs`, `MmdPoseSolver.cs` | 標準ボーン（全ての親〜指、腰キャンセル・肩C の回転付与）に VMD を当て、足IK・つま先IK を解く |
| Humanoid へ | `Vmd/Editor/MmdHumanoidRig.cs`, `VmdHumanoidBaker.cs` | 同じ寸法の T ポーズのリグへ姿勢を写し、HumanPoseHandler でマッスル値にして 30fps で焼く。足の IK の目標（LeftFootT/Q など）も焼き、ステートの Foot IK で体格の違うアバターでも足が MMD の位置に着くようにする。表情は `Body` の BlendShape のカーブにする |
| 取り込み | `Vmd/Editor/VmdImporter.cs` | `.vmd` 用の ScriptedImporter |
| ギミック（Udon） | `Scripts/DanceSystem.cs`, `DanceSlot.cs`, `DanceButton.cs` | 再生の同期、踊る枠、ボタン |
| 組み立て | `Editor/WorldBuilder.cs`, `MannequinBuilder.cs` | シーン・ステーション用の Animator・お手本の人形を作る |
| 管理 | `Editor/MmdWorldManagerWindow.cs`, `MmdWorldLibrary.cs`, `MmdWorldSettings.cs` | マネージャーのウィンドウと、その操作の本体。`LibrarySelfTest` が batchmode で操作を一通り試す |
| 外からの操作 | `Editor/DevCommands.cs` | 開いているエディタの `Temp/MmdCommand.txt` に処理名（BuildWorld・PlayCheckPreview・BuildAndTest・BuildAndTestAuto・OpenManager など）を書くと実行する |
| 動作確認 | `Editor/PlayModeCheck.cs` | ClientSim の Play モードで「枠に入る → 再生」を自動で行い、様子をログに出す。客席側から舞台を 1.5 秒おきに撮って `unity/Temp/MmdPlayCheck/` に書き出す |
| 重さを測る（開発用・配らない） | `Assets/MmdWorldDev/Editor/PerfProbe.cs` | batchmode の `MeasureBatch`（曲の一覧などの処理・.vmd の取り込み・組み立て）と、開いているエディタへの `PerfWindow` の命令（マネージャー・全ウィンドウを描く時間）。結果は `unity/Temp/MmdPerf.txt`。組み立ては毎回、各段の時間を `[MmdWorld.Perf]` の行でコンソールに出す |

### 踊らせ方

VRChat では、ステーションに座った人のアバターを、そのステーションの Animator Controller で動かせる。ステーションのアニメーションは座った瞬間に先頭から始まり、途中へ飛ばせないので、次のように組み立てている。

- **区切り**：曲を区切り（既定 10 秒ごと。曲の設定の `seekStep`、または `seekPoints` に時刻を直接並べる）に分け、区切りの時刻から始まる Controller を区切りごとに作る（座った次のフレームで「Start」から「Dance」ステートへ移る遷移の offset で開始位置をずらす。ステートの cycleOffset でずらしていたころは、VRChat のステーションでは座るたびにクリップの頭から始まった）
- **ステーション**：枠ごとに2つ（A と B）。区切りをまたぐたびに、全員の手元で両方の Controller をその区切りのものに差し替える
- **シーク**（パネルの「≪ 区切り」「区切り ≫」）：目的の区切りの 0.5 秒手前へ時刻を飛ばし、区切りをまたいだところで、もう一方のステーションへ降りずに乗り換える（降りて座り直すと、一瞬立ち姿勢が見える）
- **範囲再生とループ**（「開始 ◀ ▶」「終了 ◀ ▶」「ループ」）：範囲の開始の区切りから流し、終了の区切りで止める。ループなら開始へシークする
- **途中からの参加**：曲の途中で枠に入った人は、区切りの頭から 1.1 秒以内なら今の区切りから（遅れた分は遅れを取り戻す版で合わせる）、それより遅ければ次の区切りから踊りに入る
- **プレビュー**（「プレビュー」）：再生していないとき、自分の手元だけでお手本が範囲の頭から踊り、音が小さく流れる
- **シークバー**（パネルとタブレット）：曲全体を横幅にして、範囲（開始点〜終了点）を青い帯、区切りを目盛り、今の再生位置（プレビュー中はその位置、止まっているときは範囲の開始点）をオレンジの縦線で示す。表示だけで、触ってシークはできない
- **体の移動と向き**：ステーションは振り付けの移動ごとクリップで踊らせ、曲の間は動かさない。VR の視点はステーションに付いているので、体も頭も振り付けどおりに動き、視点は動かない（仮想の VR で、踊っている間ヘッドセットを止めておくと、ステーションから見た視点は 1mm も動かず、頭の骨は前後 ±0.4m ほど動いた。ほかのクライアントからも体の移動は同じ幅に見えた）。以前は移動を抜いたクリップで踊らせ、ステーションを軌跡どおりに動かしていたが、腰の揺れまでステーションごと動くので VR の視点が揺れた（「座った人の体はステーションに固定され、クリップの移動は効かない」と思っていたのは、Tracking Control が無かったころの確かめ方だった）。「その場」の枠には、移動を抜いたクリップの Controller を使う
- ほかの人の踊りは、見ている人それぞれの手元で、座った合図を受け取った瞬間から再生される。合図が遅れて届いても曲の時刻に合うように、区切りごとの Controller に、区切りの時刻から 0.25 秒ずつ先（1 秒まで）から始まる版（`_Lag1`〜`_Lag4`）も作り、空いているステーションには「区切りの頭から今どれだけたったか」に合う版を毎フレーム入れておく（`DanceSystem.lagControllers`。誰かが座っているステーションは差し替えない）。ほかの人が座ったのが届くと、何秒遅れてどの版で踊り始めたかが `[MmdWorld] ほかの人が座ったのが届いた` でログに出る
- 表情は、アバターの顔のメッシュが `Body` で、MMD の表情名のシェイプキーを持っていれば動く（いわゆる MMD 対応アバター）。アバターの FX レイヤーが表情を上書きする作りでも動くように、踊りの Controller に VRC Playable Layer Control（アバター SDK の部品）を付けて、座っている間はアバターの FX の重みを 0 にし、降りる前に座り直す Controller で 1 に戻す。FX にある服の切り替えなども、踊っている間は止まる。マネージャーの「表情を FX より優先する」で切れる（切ると、FX が表情を上書きするアバターでは VRChat の中で表情が動かない）

### 焼き方を変えたら

Unity は ScriptedImporter の版番号が変わらないと `.vmd` を取り込み直さない。`VmdHumanoidBaker`・`MmdPoseSolver` などの焼き方を変えたら、`VmdImporter.Version` を上げる（上げないと、シーンは古いクリップのまま動く）。

## Quest（Android）とスマホ

同じワールドを PC と Quest（Android）の両方に出せる。スマホの VRChat でも操作できる。

- **軽いシェーダー**: Quest でも重くならないよう、ワールドのマテリアルは VRChat のモバイル用シェーダーを使う（PC でも同じもの）。床は見えなくしてある（当たり判定は残る）。枠の台座は曲が始まったら隠れる
- **曲の音声**: 曲の音声はすべてワールドに入り、最初に全部読み込まれる。Android では圧縮したまま持って、メモリを抑える
- **タッチ操作**: スマホの人は、画面の右下の「メニュー」ボタンでタブレットを出し入れし、ボタンをタップで押す（上の「手元のタブレット」）
- **非公開でアップロード**: 開いている Unity の `Temp/MmdCommand.txt` に `SwitchPlatform android`（PC に戻すなら `windows`）を書いてビルドの対象を切り替え、`UploadPrivate [名前]` を書くと、今の対象で非公開（private）でアップロードする。最初の1回で新しいワールドを作り、ワールド ID は `Assets/LocalOnly/WorldId.txt` に覚える（シーンやリポジトリには残さない）。結果は `Temp/MmdUpload.txt` に出る。`BuildOnly` ならアップロードせずにビルドだけして大きさを確かめられる

Quest やスマホの実機で、踊りや操作が問題なく動くことまで確かめたかは、記録からは分からない。

## 手元のアバターで試す

購入したアバターなど再配布できないものは `unity/Assets/LocalOnly/` に FBX を置く（リポジトリには入らない）。置いたモデルは Humanoid として取り込まれ、次の2か所で使われる。

- テスト：`FootGoalTests.RealAvatar_FeetSlideLessWithFootIk` が、足の滑り・沈み込みと、VMD の表情のうちアバターにあるものの数を記録する（置いていなければ飛ばす）
- Play モードの確認：踊りが始まる瞬間に枠2から順に置かれ、ステーション用の Animator で踊る（VRChat でステーションに座ったときの再現）

## テスト用の素材

`Assets/MmdWorld/Songs/Wavefile/` に次の2つを置いている。

- `wavefile_v2.vmd`：hino 氏の WAVEFILE のモーション。three.js のサンプル（r171）に同梱されていたもの。規約は同じフォルダの `readme_wavefile.txt` にあり、改変・再配布は自由、営利目的の利用は連絡が必要。曲（ラマーズP）の音源は入っていない
- `click_120bpm.wav`：`scripts/make_click_track.py` で作ったクリック音。曲の代わりに、同期を確かめるために使う

## Windows で動かす（開発の流れ）

正本はこの Linux 側のリポジトリ。Unity は Windows 機で動かす。

機械ごとの値（ssh のホスト名・Windows 側の置き場所など）は `scripts/win.env` に書く（`scripts/win.env.example` を写す。リポジトリには入らない）。

```sh
scripts/win.sh setup     # 初回だけ
scripts/win.sh push      # 送る
scripts/win.sh resolve   # VPM パッケージを入れる
scripts/win.sh test      # EditMode のテスト（結果は out/）
scripts/win.sh exec MmdWorld.EditorTools.WorldBuilder.BuildFromCommandLine   # ワールドを組み立てる
scripts/win.sh pull      # Unity が作ったファイル（.meta・生成物）を取ってくる
scripts/wincua.py shot out/screen.png   # Windows の画面を撮る
```

batchmode と、画面付きの Unity を同時に開くことはできない（同じプロジェクトを2つ開けない）。

## 仮想の VR で確かめる

VR でしか起きないこと（握ってタブレットを出す・指で押す・踊りを体に乗せる Tracking Control・降りたあとトラッキングが戻るか）を、ヘッドセットなしで Windows 機で確かめる仕組み。

- **頭**: 自作の仮想 HMD（`tools/vrsim-hmd`、SteamVR のドライバ）。頭の位置と向きを UDP（127.0.0.1:39580）で受け取る。SteamVR の null ドライバは頭が原点から動かせず、VMT を頭にする TrackingOverrides も効かなかったので作った
- **手**: [Virtual Motion Tracker](https://github.com/gpsnmeajp/VirtualMotionTracker)（VMT）の Index 互換コントローラー。位置・グリップ・トリガー・スティックを OSC で送る
- **台本**: `scripts/vrsim.py`（Windows 機で動かす）。`pose`・`move`・`grip`・`wait` などを1行ずつ書いた台本を `play` で流す（例: `scripts/vrsim/tablet-join-leave.txt`）

準備（Windows 機に Visual Studio Build Tools の C++ と VMT を入れてから）:

```sh
tools/vrsim-hmd/install.sh            # 仮想 HMD をビルドして SteamVR に登録し、SteamVR の設定を切り替える（元の設定は steamvr.vrsettings.before-vmt）
python vrsim.py setup                 # 初回だけ（Windows 機で）: VMT の Room Matrix を設定する（無いと VMT が動かない）
tools/vrsim-hmd/install.sh restore    # 実機の VR に戻す（設定を戻し、仮想 HMD と VMT の登録を外す）
```

流れ: SteamVR を起動 → 開いている Unity の `Temp/MmdCommand.txt` に `BuildAndTestVR` を書く（VR で1つ起動し、タブレットの指先の位置と握った回数をログに出す）→ `vrsim.py play 台本` を流し、VRChat のログ（`[MmdWorld] タブレット:`）とヘッドセットの窓（vrcompositor の「Headset Window」）で確かめる。

気をつけること:

- SteamVR のダッシュボードが開いたままだと VRChat の画面が出ない（`vrcmd --hidedashboard` で閉じる）
- `vrsim.py` はコマンドごとに別のプロセスなので、続けて動かすときは台本にまとめて `play` で流す（手の位置を送り続ける）
- VRChat は、ワールドに入ったときの頭の高さでアバターの大きさを合わせるので、ワールドの中の長さは送った長さと違う（ログの「手」の位置で確かめる）

これで見つけて直したこと: 座っている間は VRChat が InputGrab を送らない（グリップの軸を読むようにした）、踊っている間にワールドに置いたタブレットは体から離れていく（ステーションに止めるようにした）、降りるときの瞬間移動で指先がほかのボタンを押していた（手前から押し込んだときだけ押すようにした）。

## ライセンス

MIT（`LICENSE`）。ただし次のものは除く。

- `unity/Assets/MmdWorld/Songs/Wavefile/wavefile_v2.vmd`：hino 氏のモーション。同じフォルダの `readme_wavefile.txt` の規約に従う（改変・再配布は自由、営利目的の利用は作者への連絡が必要）
- VRChat SDK・UdonSharp などのパッケージ：それぞれの規約に従う（リポジトリには入れず、`vrc-get resolve` で入れる）
