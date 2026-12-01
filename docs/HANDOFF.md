# 引き継ぎ（今の状態）

2026-12-01 時点。経過の日誌ではなく、区切りごとに上書きする。

## 目的

VRChat で MMD のモーションを踊れるワールドの土台（`SPEC.md` が仕様の正本）。今回の本人の依頼は次の2つ。

1. ワールドの組み立て直し・取り込みが遅い
2. エディタのパネル（自作のウィンドウなど）が重い

原因を実測して直した。

## どこまでできたか

- 直して commit した（土台 0.2.1、`cc8b495`〜この引き継ぎの commit）。独立のレビューの指摘（印を書く時機・SDK の GUID・まとめて消す・自己テストの確かめ）も直した（`e8126bf`）。push はしていない（夜間モードのため）
  - 組み立て直しで、材料の変わらない区切りの Controller・表情を重ねたクリップを使い回す（`WorldBuilder.Reuse`、印は `Generated/BuildKeys.txt`）。作るときは取り込みをまとめる
  - マネージャーで打つたびに保存・数え直しをしない（保存は打ち終わって1秒後かウィンドウを離れたとき）
  - 音のずれのウィンドウが、描くたびに曲の一覧を探し、再生中は毎フレームシーンを探していたのをやめた（この直しは `67d8340` に混ざって入った）
  - 重さを測る `Editor/PerfProbe.cs` と、組み立ての各段の時間のログ（`[MmdWorld.Perf]`）を足した
- 実測（前 → 後）は、`docs/decisions.md` の 2026-12-01 の項にある
  - 組み立て直し: 10〜15 秒 → 2.7 秒
  - 1文字打つ: 111ms → 2.2ms
  - 全ウィンドウを描く: 43〜80ms → 12〜14ms
- 自己テスト（使い回しの確かめを足した）と、EditMode のテスト 21 件が Windows で通った

## 残っていること

- 残る課題（直していない）は `docs/decisions.md` 2026-12-01 の「残る課題」に書いた。主なものは次のとおり
  - スクリプトを変えたあとのコンパイル・読み直し（17 秒＋10〜21 秒）。ほとんどは SDK・U# の分
  - 表情を重ねたクリップのテキスト保存（1つ 2.8 秒）
  - アバターの取り込み（テクスチャの取り込み直し）
- 前からの本人の判断待ち（確認一覧にある）
  - push してよいか。今回の commit も加わった
  - 実機での確かめ（髪・シークの瞬間の姿勢）
  - Windows の試しのアバター（Chocolat・Chocolat_Meira）を残すか消すか
  - 「その場」を全体で切り替えるか、枠ごとにするか

## 次のセッションが最初にやること

- この文書と、確認一覧（phase-board の check）の本人の返事を見る
- push してよいと言われたら push する
- 残る課題に進むなら、`PerfProbe` で前の値を取ってから直す（`docs/decisions.md` に前後を書く）

## 注意

- Windows の開発機の状態
  - 作業ツリーは `e8126bf` 相当（計測・自己テストで組み立てた生成物の差分が残っている）
  - `Settings.asset` は本人の試しの状態（Chocolat 入り、commit していない）のまま戻してある
  - 計測で組み立てた生成物は `git stash` に積んである（`perf-run generated …`・`before-perf-2026-12-01 …`。消していない。要らなければ `git stash drop`）
  - 画面付きの Unity は、計測で起動して、最後に閉じた（シーンは保存しなかった。組み立てで作り直されるもの）
- Windows の試験の流れ
  - `scripts/win.sh push/test/exec/pull` を使う
  - 作業ツリーに差分があると push が拒まれる。差分は `Settings.asset` を写してから stash し、送ったあとで戻す
  - 画面付きの Unity には `Temp/MmdCommand.txt` で命令を渡す
  - 画面の取得と操作は `scripts/wincua.py` で行う
  - `ssh … pwsh -Command -` に複数行のループを渡すときは、閉じた `}` のあとに空行を入れる
- 作り方（`BuildStationController`・`SegmentStates`・`WithFace`）を変えたら、`WorldBuilder.Reuse.Version` を上げる（上げないと前の Controller を使い回す）
- 動きを変えたら `SPEC.md`・`docs/decisions.md`・`CHANGELOG.md`・`MmdWorldVersion.Version` を同じ commit で直す（`AGENTS.md`）

## 詳しい資料

- `SPEC.md`: 仕様
- `docs/decisions.md`: 判断と経緯（今回の実測は 2026-12-01）
- `CHANGELOG.md`: 土台の版
- `AGENTS.md`: 作業の決まり
