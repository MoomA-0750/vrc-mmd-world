# 引き継ぎ（今の状態）

2026-11-18 時点。経過の日誌ではなく、区切りごとに上書きする。

## 目的

VRChat で MMD のモーションを踊れるワールドの土台（`SPEC.md` が仕様の正本）。今回は、本人から頼まれた5件を直した。直した5件は、ワールドのアバターの髪が消える、同じプロジェクトの複数シーンからのアバターの取り込み、シーク後の踊りの時刻と同期と位置、区切りやループのつなぎ目で視点が戻される、ワールドのアバターに「その場」が効かない、である。

## どこまでできたか

- 5件とも直して commit した（`8bec3e2`・`c38c387`・`3a76d40`、土台 0.2.0）。push はまだしていない
- 確かめたこと:
  - 自己テストと、EditMode のテスト 21 件が通った
  - 仮想の VR（`tools/vrsim-hmd`・`scripts/vrsim.py`）で次を確かめた
    - シークのあと、曲の途中から踊る
    - 視点が戻されない
    - 視点の補正が揺れない
  - デスクトップの2つの client で次を確かめた
    - ループのつなぎ目が同じ秒に来る
    - ワールドのアバターが同期し、「その場」が効く
  - 実物の取り込み: Chocolat を gleipnir と Meira の2つのシーンから取り込み、それぞれ自分の焼いたものを指す、別々の prefab になった
- 髪が消える件は、数値で確かめた（`DevCommands.AvatarBoundsBatch`）。目では見ていない
- 経緯と、試して駄目だったことは `docs/decisions.md` の 2026-11-17 の項にある

## 残っていること・本人の判断待ち（確認一覧にも記録済み）

1. ワールドのアバターの「その場」を、全体で一緒に切り替えるか、枠ごとにするか
   - 今は、操作の権限がある人が押すと全部が一緒に切り替わる
2. 上の3つの commit と、この引き継ぎの commit を push してよいか
3. 実機で見てもらうこと
   - 髪が消えないか
   - シークした瞬間に、変な姿勢が一瞬見えないか（Start→Dance の約 0.01 秒）
4. Windows の開発用プロジェクトの後片付け
   - `Settings.asset` に、試しで取り込んだ Chocolat と Chocolat_Meira が残っている
   - GUI の Unity も開いたまま
   - 残すか消すかは本人が決める

## 次のセッションが最初にやること

- この文書と、確認一覧（phase-board の check）にある本人の返事を見る
- 返事に応じて動く
  - 「その場」を枠ごとにする場合: `DanceSystem.ToggleInPlace`、`DanceSlot.SetAvatarInPlace`、`SPEC.md` を直す
  - push してよいと言われたら push する
- 裏で動いている処理は無い

## 注意

- Windows の試験の流れ:
  - `scripts/win.sh push/test/exec/pull` を使う
  - GUI の Unity には `Temp/MmdCommand.txt` で命令を渡す
  - 画面の取得と操作は `scripts/wincua.py` で行う
  - GUI の Unity は、手前に無いと命令を処理しない。また「scene changed on disk」の画面で止まる（Enter で閉じる）
- Windows から pull すると `ProjectSettings.asset` に iPhone の差分が出る。毎回捨てる
- SteamVR の設定は `tools/vrsim-hmd/install.sh restore` で元に戻してある
- 動きを変えたら `SPEC.md`・`docs/decisions.md`・`CHANGELOG.md`・`MmdWorldVersion.Version` を同じ commit で直す（`AGENTS.md`）

## 詳しい資料

- `SPEC.md`: 仕様
- `docs/decisions.md`: 判断と経緯
- `CHANGELOG.md`: 土台の版
- `AGENTS.md`: 作業の決まり
