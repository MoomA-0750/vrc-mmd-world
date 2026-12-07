# 引き継ぎ（今の状態）

2026-12-08 時点。経過の日誌ではなく、区切りごとに上書きする。

## 目的

VRChat で MMD のモーションを踊れるワールドの土台（`SPEC.md` が仕様の正本）。土台を .unitypackage と VPM パッケージで配る形を作り、12-03 に本人の了承を得て 1.0.0 を公開した。

## どこまでできたか

- 土台を `unity/Packages/io.github.mooma-0750.mmd-world`（embedded のパッケージ）へ `git mv` で移した。GUID は変えていない。作る人のもの（`Songs`・`Settings.asset`・`Generated`・シーン）は `unity/Assets/MmdWorld` のまま
- asmdef: `MmdWorld.Runtime`（U# の部品。U# 用の定義 `MmdWorld.Runtime.USharp.asset`）・`MmdWorld.Editor`・`MmdWorld.Vmd.Editor`。開発用は `unity/Assets/MmdWorldDev`（`PerfProbe`・EditMode のテスト、asmdef `MmdWorld.Dev.Editor`）
- package.json（`vpmDependencies` は `com.vrchat.worlds >=3.10.5`、`legacyFiles` で 0.x の土台のファイルだけを VCC が消す）。版は 1.0.0（CHANGELOG に「更新のしかた」）
- 0.x の置き場所に土台が残っていると、マネージャーが赤く知らせて消すボタンを出す（自己テストで確かめる）
- `tools/vpm/build.py`: `check`（版のそろい）、`build`（`out/vpm` に VPM の zip・.unitypackage・index.json。Unity なし。同じ中身なら同じ zip）
- `.github/workflows/release-vpm.yml`: 手で動かしたときだけ、Release に zip と .unitypackage、Pages に index.json を置く
- 前からの不具合を直した: 0.x の .unitypackage にアバターの書き出し用スクリプト（`AvatarExporter~`）が入っていなかった → `Editor/AvatarExporter/MmdWorldAvatarExport.cs.txt`
- 確かめたこと（Windows の Unity、最後の commit `6d2833a` で）: EditMode のテスト 21 件、自己テスト（前の置き場所の片付け・一覧を戻すことを含む）、組み立て、エディタの「土台を書き出す」。まっさらなプロジェクト2つ（VPM の zip を展開／`build.py` の .unitypackage を Import）でコンパイルが通り、組み立ててシーンができた（zip を展開した直後の初めての起動だけは U# が最初のコンパイルを見送って落ちる。2回目の起動で通る。`docs/decisions.md` に書いた）
- 独立のレビュー（change-reviewer）の指摘は、重いものから全部直した（`docs/decisions.md` の同じ項）
- 12-03 公開した（`docs/decisions.md` 2026-12-03）
  - push 済み。Release `v1.0.0`（VPM の zip と .unitypackage）、一覧 `https://mooma-0750.github.io/vrc-mmd-world/index.json`
  - 本人用の開発の一覧を新しいリポジトリ `MoomA-0750/mooma-vpm-dev`（`~/Documents/git-cloned/mooma-vpm-dev`）に作った。URL `https://mooma-0750.github.io/mooma-vpm-dev/index.json`。Release の zip を6時間ごとに拾う
  - .unitypackage は Release の添付に置く（仮決定）。PerfProbe は配るものに入れない（仮決定）
  - 両方の一覧が取れ、zip・.unitypackage が落とせ、SHA256 が一致することを確かめた。vrc-get 1.9.2（VCC と同じ VPM の仕組み）で、両方の一覧をそれぞれ足し、空のプロジェクトに入れられた（依存の VRChat SDK - Worlds 3.10.6 も入り、入った中身はリポジトリのパッケージと同じ）。Unity でそのプロジェクトを開いてのコンパイルは、1.0.0 の確かめ（zip の展開）で済んでいる

- 12-05 画面の日本語の見直し（本人の依頼）: ワールドとエディタの画面・ダイアログ・作る人に見える警告を、共通の決まり「アプリの画面の日本語」に合わせて直し、土台を 1.0.1 にした（commit `da32dc4`）。範囲・決め方・前後の一覧は `docs/ui-text-review.md`、理由は `docs/decisions.md` 2026-12-05。Windows の Unity（`da32dc4`）で、EditMode のテスト 21 件・自己テスト・組み立て（U# のコンパイルを含む）が通った。ワールドのパネルの文字が枠に収まるかは、文字数から見積もった（案内の文は2行、権限の表示は前と同じか短い）だけで、画面では見ていない
  - appshelf には載せない（端末に入れるアプリの棚で、このリポジトリは VPM のパッケージ。前から載っていない）
  - Windows に送るとき、Windows の作業ツリーの差分（生成物と本人の試しの Settings.asset）を `git stash` に積んで送り、すぐ `git stash pop` で戻した。組み立てで変わった生成物は、前と同じく Windows の作業ツリーに置いたまま（commit しない）
  - 公開は 1.1.0 に含めた（1.0.1 は単独では出していない）

- 12-08 画面を日本語と英語の両対応にした（本人の依頼、土台 1.1.0、commit `2cf6e41`・`0e5f38b`）。仕様は `SPEC.md`「画面の言語」、決め方は `docs/decisions.md` 2026-12-08、足し方の決まりは `AGENTS.md`「画面の文言」
  - Windows の Unity で、コンパイル（U# を含む）・EditMode テスト 22 件・自己テスト（`-mmdLang ja` と `en`）・組み立てが通った。パネル（Play モード、英語と日本語に切り替え）・タブレット・マネージャー・音のずれの窓・Inspector（設定・曲・.vmd）の英語の表示を画像で確かめた。ダイアログと、VRChat の実機で言語の設定を変えたときの切り替えは見ていない
  - 独立のレビュー（change-reviewer）の指摘を直した: 組み立て直していないワールドのビルドを止める（`RebuildCheck`）・親の名前の `/` を外す。直したあと EditMode テスト 22 件と自己テスト（日英）が通った
  - Windows の作業ツリーは、送る前に積んだ本人の未 commit の状態（Settings.asset の試し・生成物）を `git stash pop` で戻した。`Generated/BuildKeys.txt` は消した（次の組み立てで全部作り直す）。次に開いたら組み立て直す
- 12-08 朝、本人の了承で 1.1.0 を push・公開した（Release `v1.1.0`、公開の一覧と開発の一覧の両方に反映。`docs/decisions.md` 2026-12-08「公開した」に確かめた内容と戻し方）

## 残っていること

- 本人の判断待ち（確認一覧にある）
  - 前からの: 実機での確かめ（髪・シークの瞬間の姿勢）、Windows の試しのアバターを残すか、「その場」の切り替え方
- 重さの直し（cc8b495〜79b74d8、組み立ての使い回し・マネージャーの保存のまとめなど）は済んで確かめ済み。直していない残る課題（スクリプトを変えたあとのコンパイル・読み直し、表情を重ねたクリップの保存 2.8 秒、アバターの取り込み）は `docs/decisions.md` 2026-12-01「組み立て直し・取り込みが遅い…」の「残る課題」。手を付けるときは `PerfProbe`（今は `unity/Assets/MmdWorldDev/Editor`）で前の値を取ってから
- 確かめていないこと: 0.x の土台が入った作る人のプロジェクトを、実際に 1.0.0 へ上げる流れ（VCC の legacyFiles・.unitypackage の Import）。VCC（ALCOM）から listing を足して入れる流れ（vrc-get では確かめた。ALCOM・VCC の画面からは未確認だが、同じ一覧と zip を使う）
- 1.1.0 で本人に見てもらうと良いこと: VRChat の実機で言語の設定を変えたときにパネル・タブレットが切り替わるか

## 次のセッションが最初にやること

- この文書と確認一覧（phase-board の check）の本人の返事を見る
- 次の版を出すとき: 版を上げて push、`gh workflow run release-vpm.yml`。開発の一覧へすぐ載せるなら `gh workflow run build-listing.yml -R MoomA-0750/mooma-vpm-dev`
- 0.x のプロジェクトからの上げ方を確かめるなら: `git stash` の `before-vpm-move` のころの状態（0.x の置き場所）を写したプロジェクトに、.unitypackage を入れて、マネージャーの知らせと消すボタンを試す

## 注意

- 画面の文言を足すときは `Localization` の `ja.json`・`en.json` の両方に足し、`python3 tools/vpm/build.py check` で確かめる
- ワールドの中の文言を足すと `DanceSystem` の項目の定義（`DanceSystem.asset`）が変わるので、Windows で組み立てたあと取り込んで commit する

- Windows の開発機
  - 作業ツリーの `Settings.asset` は本人の試しの状態（Chocolat 入り、commit していない）。Windows から push するときは、前に `$env:TEMP\mmdworld-keep\Settings.asset` へ写し、`git checkout` で戻して push し、写しを戻す（`unity/Packages/packages-lock.json` も Unity が書き換えることがある）
  - 組み立てで変わった生成物の差分は `git stash` に積んである（`vpm-verify generated (session 81cef53c)`・`before-vpm-move …`・前のセッションの `perf-run generated …`。消していない。要らなければ `git stash drop`）
  - まっさらなプロジェクトの確かめは `$WIN_TEMP/mmdworld-fresh-vpm`・`mmdworld-fresh-up` に作った（消した）。作り方はこのセッションの手順を `docs/decisions.md` に書いた
  - パッケージの `Scripts/*.asset` が改行だけの差分になることがある（中身は同じ）
  - 別のプロジェクト（blowup-testbed）の画面付きの Unity が動いていることがある。このプロジェクトの batchmode とはぶつからない
- Windows の試験の流れ: `scripts/win.sh push/test/exec/pull`。画面付きの Unity には `Temp/MmdCommand.txt` で命令を渡す
- 作り方（`BuildStationController`・`SegmentStates`・`WithFace`）を変えたら、`WorldBuilder.Reuse.Version` を上げる
- 動きを変えたら `SPEC.md`・`docs/decisions.md`・`CHANGELOG.md`・`MmdWorldVersion.Version`・パッケージの `package.json` の `version` を同じ commit で直す（`tools/vpm/build.py check`）

## 詳しい資料

- `SPEC.md`: 仕様（「土台を配る」）
- `docs/decisions.md`: 判断と経緯（2026-12-01 の2項、2026-12-03 の公開）
- `CHANGELOG.md`: 土台の版と「更新のしかた」
- `README.md`: 「土台を配る・入れる」
- `AGENTS.md`: 作業の決まり
