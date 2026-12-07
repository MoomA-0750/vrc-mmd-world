# vrc-mmd-world のエージェント向け指示

## 仕様の管理

- このリポジトリは試作しながら仕様を詰める。仕様の正本は`SPEC.md`
- 動きを変えたら、同じcommitで`SPEC.md`を直す。履歴は書かず、今の状態に書き換える
- 判断の理由、試してやめたことは`docs/decisions.md`に日付付きで追記する
- `SPEC.md`の各項目には「確定」か「仮」を付ける。「確定」の項目には、外から見た動きを確かめる自動テストを付ける。自動テストが難しいものは、確かめる手順を書けば確定にしてよい
- 迷っていることは`SPEC.md`末尾の「未決事項」に書き、本人に確認する

## 画面の文言（日本語・英語）

- 画面に出す文言はコードに直接書かず、`unity/Packages/io.github.mooma-0750.mmd-world/Localization` の `ja.json`・`en.json` の両方に足す（`python3 tools/vpm/build.py check` が、キーの抜け・使っていないキー・`{0}` の違いで止まる）
- エディタは `L.T`・`L.N`（複数形）・`L.Content`（項目名と説明）で引く。ワールドの中は `DanceSystem.T(T_<名前>)`（辞書のキーは `world.<名前>`。`T_` の番号は 0 からの連番）
- メニューの項目名は英語で固定する（道筋が言語で変わらないように）。開発用の `Debug.Log`・`DevCommands`・自己テスト、組み立てが作る部品の Tooltip は日本語のままでよい

## 土台の版と更新のしかた

- ほかの人が土台を入れて作ったワールドを、新しい版へ上げやすく保つ（`SPEC.md`「土台を新しくする」）
- 作る人のワールドに影響する変更をしたら、`unity/Packages/io.github.mooma-0750.mmd-world/Editor/MmdWorldVersion.cs` の `Version` と、同じパッケージの `package.json` の `version` を同じ版に上げ（`python3 tools/vpm/build.py check` で確かめる）、`CHANGELOG.md` の先頭に版と「更新のしかた」（作る人がすること。無ければ「組み立て直すだけ」）を書く。影響するのは、設定（`MmdWorldSettings`）・曲（`DanceSong`）の項目、シーンの作り、土台のパッケージ（`unity/Packages/io.github.mooma-0750.mmd-world` の `Scripts`・`Editor`・`Vmd/Editor`）のファイルの追加・削除・改名、Udon の同期する変数
- 組み立て直すだけで済むなら minor か patch、作る人の手作業が要るなら major を上げる
- 設定・曲の項目の名前を変えるときは `[FormerlySerializedAs]` を付ける。意味や形を変えるときは `MmdWorldSettings.CurrentDataVersion` を上げ、`Migrate` に前の形から移す処理を足す（自己テストに移し方の確かめを足す）
- 組み立ては、シーンの「MmdWorld (rebuilt on build - 組み立てで作り直す)」の中だけを作り直す。その外（作る人のもの）を組み立てで消したり変えたりしない
- 土台のフォルダの外（`Songs`・`Settings.asset`・`LocalOnly`）は作る人のものなので、土台の更新で書き換えない
- 開発用の道具（`PerfProbe` など）と EditMode のテストは `unity/Assets/MmdWorldDev` に置き、配る土台のパッケージに入れない。配るもの（VPM の zip・.unitypackage・index.json）は `tools/vpm/build.py build` で作る。公開（`.github/workflows/release-vpm.yml`）は本人の了承を得てから
