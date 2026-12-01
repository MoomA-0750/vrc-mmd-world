# 引き継ぎ（今の状態）

2026-12-01 時点。経過の日誌ではなく、区切りごとに上書きする。

## 目的

VRChat で MMD のモーションを踊れるワールドの土台（`SPEC.md` が仕様の正本）。今回の本人の依頼は、土台を (a) .unitypackage、(b) VCC のリポジトリから入れられる VPM パッケージで配れる形にすること。公開は外に出る操作なので、作るところまで（公開は本人の了承待ち）。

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
- push はしていない（夜間モード）

## 残っていること

- 本人の判断待ち（確認一覧にある）
  - 公開してよいか（Pages の Source を「GitHub Actions」にする操作も本人）。名前 `io.github.mooma-0750.mmd-world` と版 1.0.0 でよいか
  - PerfProbe を配る土台に入れるか（仮は入れない）
  - push してよいか（前からの分に今回の commit も加わった）
  - 前からの: 実機での確かめ（髪・シークの瞬間の姿勢）、Windows の試しのアバターを残すか、「その場」の切り替え方
- 重さの直し（cc8b495〜79b74d8、組み立ての使い回し・マネージャーの保存のまとめなど）は済んで確かめ済み。直していない残る課題（スクリプトを変えたあとのコンパイル・読み直し、表情を重ねたクリップの保存 2.8 秒、アバターの取り込み）は `docs/decisions.md` 2026-12-01「組み立て直し・取り込みが遅い…」の「残る課題」。手を付けるときは `PerfProbe`（今は `unity/Assets/MmdWorldDev/Editor`）で前の値を取ってから
- 確かめていないこと: 0.x の土台が入った作る人のプロジェクトを、実際に 1.0.0 へ上げる流れ（VCC の legacyFiles・.unitypackage の Import）。VCC（ALCOM）から listing を足して入れる流れ（公開していないため）

## 次のセッションが最初にやること

- この文書と確認一覧（phase-board の check）の本人の返事を見る
- 公開してよいと言われたら: 本人が Pages の Source を「GitHub Actions」にしたのを確かめ、push して `gh workflow run release-vpm.yml`。そのあと VCC（ALCOM）で listing を足して、まっさらなプロジェクトに入れて確かめる
- 0.x のプロジェクトからの上げ方を確かめるなら: `git stash` の `before-vpm-move` のころの状態（0.x の置き場所）を写したプロジェクトに、.unitypackage を入れて、マネージャーの知らせと消すボタンを試す

## 注意

- Windows の開発機
  - 作業ツリーの `Settings.asset` は本人の試しの状態（Chocolat 入り、commit していない）。push の前に `$env:TEMP\mmdworld-keep\Settings.asset` へ写し、`git checkout` で戻して push し、写しを戻す（`unity/Packages/packages-lock.json` も Unity が書き換えることがある）
  - 組み立てで変わった生成物の差分は `git stash` に積んである（`vpm-verify generated (session 81cef53c)`・`before-vpm-move …`・前のセッションの `perf-run generated …`。消していない。要らなければ `git stash drop`）
  - まっさらなプロジェクトの確かめは `$WIN_TEMP/mmdworld-fresh-vpm`・`mmdworld-fresh-up` に作った（消した）。作り方はこのセッションの手順を `docs/decisions.md` に書いた
  - パッケージの `Scripts/*.asset` が改行だけの差分になることがある（中身は同じ）
  - 別のプロジェクト（blowup-testbed）の画面付きの Unity が動いていることがある。このプロジェクトの batchmode とはぶつからない
- Windows の試験の流れ: `scripts/win.sh push/test/exec/pull`。画面付きの Unity には `Temp/MmdCommand.txt` で命令を渡す
- 作り方（`BuildStationController`・`SegmentStates`・`WithFace`）を変えたら、`WorldBuilder.Reuse.Version` を上げる
- 動きを変えたら `SPEC.md`・`docs/decisions.md`・`CHANGELOG.md`・`MmdWorldVersion.Version`・パッケージの `package.json` の `version` を同じ commit で直す（`tools/vpm/build.py check`）

## 詳しい資料

- `SPEC.md`: 仕様（「土台を配る」）
- `docs/decisions.md`: 判断と経緯（2026-12-01 の2項）
- `CHANGELOG.md`: 土台の版（1.0.0 の「更新のしかた」）
- `README.md`: 「土台を配る・入れる」
- `AGENTS.md`: 作業の決まり
