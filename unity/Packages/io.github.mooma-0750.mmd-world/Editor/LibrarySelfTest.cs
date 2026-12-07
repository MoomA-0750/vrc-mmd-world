using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Components;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// マネージャーの操作（曲の出し入れ・設定の反映）を、実際にアセットを作って確かめる。
    /// エディタの既定のアセンブリにあるのでテスト用のアセンブリから呼べず、batchmode から
    /// -executeMethod MmdWorld.EditorTools.LibrarySelfTest.RunFromCommandLine で流す。終わると元の状態に戻す。
    /// </summary>
    public static class LibrarySelfTest
    {
        const string SourceVmd = "Assets/MmdWorld/Songs/Wavefile/wavefile_v2.vmd";
        const string SourceAudio = "Assets/MmdWorld/Songs/Wavefile/click_120bpm.wav";
        const string TestAvatarId = "avtr_00000000-0000-0000-0000-000000000000";

        public static void RunFromCommandLine()
        {
            var failures = Run();
            foreach (var f in failures) Debug.LogError("[MmdWorld.SelfTest] 失敗: " + f);
            Debug.Log($"[MmdWorld.SelfTest] 結果: {(failures.Count == 0 ? "成功" : "失敗 " + failures.Count + " 件")}");
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }

        /// <summary>ボーンのキーの無い .vmd を書く（表情「あ」を morphKeys 個、カメラのキーを cameraKeys 個）。</summary>
        static void WriteVmd(string path, int morphKeys, int cameraKeys)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                var header = new byte[30];
                System.Text.Encoding.ASCII.GetBytes("Vocaloid Motion Data 0002").CopyTo(header, 0);
                w.Write(header);
                w.Write(new byte[20]);
                w.Write(0u); // ボーン
                w.Write((uint)morphKeys);
                for (int i = 0; i < morphKeys; i++)
                {
                    var name = new byte[15];
                    name[0] = 0x82; name[1] = 0xA0; // 「あ」（Shift_JIS）
                    w.Write(name);
                    w.Write((uint)(i * 30));
                    w.Write(i == 0 ? 0f : 0.77f);
                }
                w.Write((uint)cameraKeys);
                w.Write(new byte[61 * cameraKeys]);
            }
        }

        public static List<string> Run()
        {
            var failures = new List<string>();
            void Check(bool ok, string what) { if (!ok) failures.Add(what); else Debug.Log("[MmdWorld.SelfTest] ok: " + what); }

            // プロジェクトの外に置いたファイルから足す（エクスプローラーからのドロップと同じ）
            string temp = Path.Combine(Path.GetTempPath(), "MmdWorldSelfTest");
            Directory.CreateDirectory(temp);
            string vmd = Path.Combine(temp, "selftest.vmd");
            string wav = Path.Combine(temp, "selftest.wav");
            File.Copy(SourceVmd, vmd, true);
            File.Copy(SourceAudio, wav, true);
            // 複数人のモーションのパートの代わり（同じ踊りを写したもの）
            string vmdLeft = Path.Combine(temp, "selftest_left.vmd");
            string vmdRight = Path.Combine(temp, "selftest_right.vmd");
            File.Copy(SourceVmd, vmdLeft, true);
            File.Copy(SourceVmd, vmdRight, true);

            // 表情だけ・カメラだけの .vmd（MMD の配布物によく一緒に入っている）
            string faceVmd = Path.Combine(temp, "selftest_face.vmd");
            string cameraVmd = Path.Combine(temp, "selftest_camera.vmd");
            WriteVmd(faceVmd, 2, 0);
            WriteVmd(cameraVmd, 0, 3);
            Check(MmdWorldLibrary.Classify(vmd) == MmdWorldLibrary.VmdKind.Dance, "踊りの .vmd は踊りと分かる");
            Check(MmdWorldLibrary.Classify(faceVmd) == MmdWorldLibrary.VmdKind.Face, "表情だけの .vmd は表情と分かる");
            Check(MmdWorldLibrary.Classify(cameraVmd) == MmdWorldLibrary.VmdKind.Camera, "カメラの .vmd はカメラと分かる");

            MmdWorldLibrary.VmdKind Fake(string p) => p.Contains("face") ? MmdWorldLibrary.VmdKind.Face
                : p.Contains("camera") ? MmdWorldLibrary.VmdKind.Camera : MmdWorldLibrary.VmdKind.Dance;
            var single = MmdWorldManagerWindow.PlanDropped(new[] { "a/x.vmd", "a/song.wav" }, Fake);
            Check(single.Songs.Count == 1 && single.Songs[0].audio == "a/song.wav", "vmd と音声が1つずつなら組になる");
            var bundle = MmdWorldManagerWindow.PlanDropped(new[] { "a/center.vmd", "a/left.vmd", "a/face.vmd", "a/camera.vmd", "a/song.wav" }, Fake);
            Check(bundle.Songs.Count == 2 && bundle.Songs.All(t => t.audio == "a/song.wav" && t.face == "a/face.vmd") && bundle.Skipped.Count == 1,
                  "配布物をまとめて落とすと、踊りごとに曲になり、音声と表情は全部に付き、カメラは飛ばす");
            var multi = MmdWorldManagerWindow.PlanDropped(new[] { "a/m_right.vmd", "a/m_center.vmd", "a/m_left.vmd", "a/other.vmd", "a/song1.vmd", "a/song2.vmd", "a/song.wav" }, Fake);
            var m = multi.Songs.FirstOrDefault(t => t.title == "m");
            Check(m != null && m.vmd == "a/m_center.vmd" && m.parts.SequenceEqual(new[] { "a/m_left.vmd", "a/m_right.vmd" })
                  && multi.Songs.Count(t => t.title != "m") == 3,
                  "名前の末尾だけが違う .vmd は、センター・左・右の順のパートで1曲にまとまる（区切り文字の無い song1・song2 は別の曲）");
            var named = MmdWorldManagerWindow.PlanDropped(new[] { "a/x.vmd", "a/y.vmd", "a/y.ogg", "a/z.wav" }, Fake);
            Check(named.Songs.Count == 2 && named.Songs[0].audio == null && named.Songs[1].audio == "a/y.ogg", "音声が複数なら同じ名前どうしが組になる");
            var faceOnly = MmdWorldManagerWindow.PlanDropped(new[] { "a/face.vmd" }, Fake);
            Check(faceOnly.Songs.Count == 0 && faceOnly.Skipped.Count == 1, "表情だけを落としても曲にはしない");
            bool rejected = false;
            try { MmdWorldLibrary.AddSong(cameraVmd); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "カメラの .vmd は曲として足せない");

            var settings = MmdWorldSettings.LoadOrCreate();
            var saved = (settings.slotCount, settings.countdownSeconds, new List<GameObject>(settings.previewDancers), new List<string>(settings.pedestalAvatarIds));
            var savedSlotAvatars = new List<GameObject>(settings.slotAvatars);
            int before = MmdWorldLibrary.Songs().Count;
            // 並べ替えで変わる既存の曲の順番も、終わったら戻す
            var orders = MmdWorldLibrary.Songs().ToDictionary(s => AssetDatabase.GetAssetPath(s), s => s.order);
            DanceSong song = null;
            string songPath = null;
            try
            {
                song = MmdWorldLibrary.AddSong(vmd, wav, "自己テスト/曲:1", faceVmd, new[] { vmdLeft, vmdRight });
                // シーンを作り直すと、使われていないアセットは外されて参照が切れるので、パスで持っておく
                songPath = AssetDatabase.GetAssetPath(song);
                string dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(song)).Replace('\\', '/');
                Check(MmdWorldLibrary.Songs().Count == before + 1, "曲が1つ増える");
                Check(dir.StartsWith(MmdWorldLibrary.SongsDir + "/") && !dir.Contains(":"), "曲は Songs の下の、使えない文字を除いた名前のフォルダに入る: " + dir);
                Check(song.motion != null && song.motion.humanMotion, "モーションが Humanoid として取り込まれる");
                Check(song.audio != null && song.audio.length > 90f, "音声が入る");
                Check(song.face != null, "表情の .vmd が曲の表情に入る");
                Check(song.parts.Count == 2 && MmdWorldLibrary.Parts(song).Count == 3, "複数人のモーションは2人目以降がパートに入る");
                Check(song.title == "自己テスト/曲:1", "題名はそのまま残る");
                Check(MmdWorldLibrary.Songs().Last() == song, "新しい曲は最後に並ぶ");

                // Android での音声の大きさの目安: 同じ音声の曲を2つ数えても1つ分。品質がいちばん高くても 1 分あたり 2MB 未満
                float one = MmdWorldLibrary.AndroidAudioMegabytes(new[] { song });
                float twice = MmdWorldLibrary.AndroidAudioMegabytes(new[] { song, song });
                Check(one > 0f && Mathf.Approximately(one, twice) && one < song.audio.length / 60f * 2f,
                      $"Android での音声の大きさの目安が出る（{one:F2} MB、同じ音声は1つに数える）");

                MmdWorldLibrary.Move(song, -1);
                Check(MmdWorldLibrary.Songs().IndexOf(song) == before - 1, "▲で1つ前へ動く");

                // アバターのプロジェクトから取り込む: アバターのプロジェクトか、シーンの中の Avatar Descriptor の付いた GameObject の名前を拾えるか（同じ DLL のほかの部品は拾わない）
                string fakeProject = Path.Combine(Path.GetTempPath(), "mmdworld-selftest-avatar");
                Directory.CreateDirectory(Path.Combine(fakeProject, "Packages"));
                Directory.CreateDirectory(Path.Combine(fakeProject, "Assets", "Scene"));
                File.WriteAllText(Path.Combine(fakeProject, "Packages", "vpm-manifest.json"), "{\"dependencies\":{\"com.vrchat.avatars\":{\"version\":\"3.10.5\"}}}");
                File.WriteAllText(Path.Combine(fakeProject, "Assets", "Scene", "a.unity"),
                    "%YAML 1.1\n--- !u!1 &100\nGameObject:\n  m_Name: テストのアバター\n--- !u!114 &101\nMonoBehaviour:\n  m_GameObject: {fileID: 100}\n  m_Script: {fileID: 542108242, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}\n" +
                    "--- !u!1 &200\nGameObject:\n  m_Name: エフェクト\n--- !u!114 &201\nMonoBehaviour:\n  m_GameObject: {fileID: 200}\n  m_Script: {fileID: -1122756469, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}\n");
                var avatars = AvatarImporter.FindAvatars(fakeProject);
                Check(AvatarImporter.IsAvatarProject(fakeProject) && avatars.Count == 1 && avatars[0].name == "テストのアバター" && avatars[0].file == "Assets/Scene/a.unity",
                      "アバターのプロジェクトのシーンから、Avatar Descriptor の付いたアバターだけを見つける: " + string.Join(", ", avatars));
                // シーンに prefab のまま置いたアバター（シーンのファイルに Descriptor が無い）と、prefab の中の Descriptor が stripped で書かれたシーン
                const string avatarPrefabGuid = "0123456789abcdef0123456789abcdef";
                File.WriteAllText(Path.Combine(fakeProject, "Assets", "ベース.prefab"),
                    "%YAML 1.1\n--- !u!1 &500\nGameObject:\n  m_Name: ベース\n--- !u!114 &501\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_GameObject: {fileID: 500}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n" +
                    "  m_Script: {fileID: 542108242, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}\n");
                File.WriteAllText(Path.Combine(fakeProject, "Assets", "ベース.prefab.meta"), "fileFormatVersion: 2\nguid: " + avatarPrefabGuid + "\n");
                string Instance(string id, string rename) => $"--- !u!1001 &{id}\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n" +
                    (rename == null ? "" : $"    - target: {{fileID: 777, guid: {avatarPrefabGuid}, type: 3}}\n      propertyPath: m_IsActive\n      value: 1\n" +
                                           $"    - target: {{fileID: 500, guid: {avatarPrefabGuid}, type: 3}}\n      propertyPath: m_Name\n      value: {rename}\n" +
                                           $"    - target: {{fileID: 778, guid: {avatarPrefabGuid}, type: 3}}\n      propertyPath: m_Name\n      value: Armature(服)\n") +
                    $"  m_SourcePrefab: {{fileID: 100100000, guid: {avatarPrefabGuid}, type: 3}}\n";
                File.WriteAllText(Path.Combine(fakeProject, "Assets", "Scene", "衣装A.unity"), "%YAML 1.1\n" + Instance("900", "衣装Aのアバター"));
                File.WriteAllText(Path.Combine(fakeProject, "Assets", "Scene", "素のまま.unity"), "%YAML 1.1\n" + Instance("910", null));
                File.WriteAllText(Path.Combine(fakeProject, "Assets", "Scene", "衣装B.unity"), "%YAML 1.1\n" + Instance("920", "衣装Bのアバター") +
                    "--- !u!1 &921 stripped\nGameObject:\n  m_CorrespondingSourceObject: {fileID: 500, guid: " + avatarPrefabGuid + ", type: 3}\n  m_PrefabInstance: {fileID: 920}\n" +
                    "--- !u!114 &922 stripped\nMonoBehaviour:\n  m_PrefabInstance: {fileID: 920}\n  m_GameObject: {fileID: 921}\n  m_Script: {fileID: 542108242, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}\n");
                avatars = AvatarImporter.FindAvatars(fakeProject);
                string Found(string file) => string.Join("/", avatars.Where(a => a.file == file).Select(a => a.name));
                Check(Found("Assets/Scene/衣装A.unity") == "衣装Aのアバター" && Found("Assets/Scene/素のまま.unity") == "ベース" && Found("Assets/Scene/衣装B.unity") == "衣装Bのアバター" && Found("Assets/ベース.prefab") == "ベース",
                      "シーンに prefab のまま置いたアバターも、シーンで付けた名前で見つける: " + string.Join(", ", avatars));

                // 同じ名前のアバターを別のシーンから取り込むと、シーンの名前を付けた別のフォルダになる。同じシーンからなら同じフォルダ
                string importDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), AvatarImporter.ImportRoot);
                var manifestA = new AvatarImporter.Manifest { name = "自己テストのアバター" };
                var jobA = new AvatarImporter.Job { project = fakeProject, candidate = new AvatarImporter.Candidate { file = "Assets/Scene/衣装A.unity" } };
                var jobB = new AvatarImporter.Job { project = fakeProject, candidate = new AvatarImporter.Candidate { file = "Assets/Scene/衣装B.unity" } };
                string first = AvatarImporter.ImportName(jobA, manifestA);
                Directory.CreateDirectory(Path.Combine(importDir, first));
                File.WriteAllText(Path.Combine(importDir, first, AvatarImporter.SourceMarker), AvatarImporter.SourceKey(jobA, manifestA));
                string again = AvatarImporter.ImportName(jobA, manifestA);
                string other = AvatarImporter.ImportName(jobB, manifestA);
                Directory.Delete(Path.Combine(importDir, first), true);
                Check(first == "自己テストのアバター" && again == first && other == "自己テストのアバター_衣装B",
                      $"同じ名前のアバターは、別のシーンからならシーンの名前を付けて分ける: {first} / {again} / {other}");
                Directory.Delete(fakeProject, true);

                // 音のずれを合わせるウィンドウが使う、モーションの動きの大きさ
                var activity = AudioOffsetWindow.MotionActivity(song.motion);
                Check(activity.Length > 60 * 60 && activity.Max() <= 1f && activity.Count(v => v > 0.3f) > 100, $"モーションの動きの大きさが読める（{activity.Length} 個、山 {activity.Count(v => v > 0.3f)} 個）");

                // 書き出しと読み込み: JSON に書いてから題名・音のずれ・立ち位置を変え、読み込むと元に戻る（同じモーションの曲に書き戻す）
                string json = Path.Combine(Path.GetTempPath(), "mmdworld-selftest.json");
                song.audioOffset = 0.12f;
                song.partOffsets = new List<Vector3> { Vector3.zero, new Vector3(1f, 0f, 2f) };
                EditorUtility.SetDirty(song);
                MmdWorldExport.ExportJson(json);
                int songsBeforeImport = MmdWorldLibrary.Songs().Count;
                song.title = "変えた題名";
                song.audioOffset = 9f;
                song.partOffsets = new List<Vector3>();
                var imported = MmdWorldExport.ImportJson(json);
                Check(imported.added == 0 && imported.updated == songsBeforeImport && imported.missing.Count == 0 && MmdWorldLibrary.Songs().Count == songsBeforeImport,
                      $"JSON から読み込むと、同じモーションの曲に書き戻す（足した {imported.added}・書き戻した {imported.updated}・見つからない {imported.missing.Count}）");
                Check(song.title == "自己テスト/曲:1" && Mathf.Approximately(song.audioOffset, 0.12f) && song.partOffsets.Count == 2 && song.partOffsets[1] == new Vector3(1f, 0f, 2f)
                      && song.parts.Count == 2 && song.face != null && song.audio != null, "JSON の往復で題名・音のずれ・立ち位置・パート・表情・音声が戻る");
                File.Delete(json);
                string package = Path.Combine(Path.GetTempPath(), "mmdworld-selftest.unitypackage");
                var packed = MmdWorldExport.ExportPackage(package);
                Check(File.Exists(package) && packed.Contains(AssetDatabase.GetAssetPath(song)) && packed.Contains(AssetDatabase.GetAssetPath(song.motion))
                      && packed.Contains(AssetDatabase.GetAssetPath(song.audio)) && !packed.Any(p => p.EndsWith(".cs") || p.EndsWith(".dll")),
                      $"素材ごとの書き出しに、曲の設定・モーション・音声が入り、スクリプトは入らない（{packed.Count} ファイル）");
                File.Delete(package);
                string framework = Path.Combine(Path.GetTempPath(), "mmdworld-selftest-framework.unitypackage");
                var frameworkAssets = MmdWorldExport.ExportFramework(framework);
                Check(File.Exists(framework) && frameworkAssets.Contains(MmdWorldVersion.PackageRoot + "/Scripts/DanceSystem.cs") && frameworkAssets.Contains(MmdWorldVersion.PackageRoot + "/Vmd/Editor/VmdImporter.cs")
                      && frameworkAssets.Contains(MmdWorldVersion.PackageRoot + "/Editor/WorldBuilder.cs") && frameworkAssets.Contains(MmdWorldVersion.PackageRoot + "/package.json")
                      && frameworkAssets.Contains(MmdWorldVersion.ManifestPath) && !frameworkAssets.Any(p => p.Contains("PerfProbe") || p.StartsWith("Assets/"))
                      && !frameworkAssets.Any(p => p.StartsWith(MmdWorldLibrary.SongsDir) || p.Contains("/LocalOnly/") || p.Contains("/Generated/") || p.EndsWith(".unity") || p == MmdWorldSettings.AssetPath),
                      $"土台の書き出しに、パッケージ（スクリプト・道具・VMD の取り込み・package.json・ファイルの一覧）が入り、曲・アバター・シーン・設定・開発用の道具は入らない（{frameworkAssets.Count} ファイル）");
                File.Delete(framework);
                song.audioOffset = 0f;
                song.partOffsets = new List<Vector3>();
                EditorUtility.SetDirty(song);

                var mannequin = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MmdWorld/Generated/Mannequin.prefab");
                var mc = MmdWorldLibrary.CheckAvatar(mannequin, new[] { song });
                Check(mc.IsHumanoid && !mc.HasFaceMesh && mc.MorphsWanted > 20, $"人形は Humanoid・表情のメッシュ無し・曲の表情は {mc.MorphsWanted} 個");

                Check(MmdWorldLibrary.IsValidAvatarId(TestAvatarId) && !MmdWorldLibrary.IsValidAvatarId("avtr_xyz"), "アバター ID の形を見分ける");

                // 設定がシーンに反映されるか
                settings.slotCount = 6;
                settings.countdownSeconds = 5f;
                settings.pedestalAvatarIds = new List<string> { TestAvatarId, "not-an-id" };
                var local = FindLocalAvatar();
                settings.previewDancers = local != null ? new List<GameObject> { local, null } : new List<GameObject>();
                // 枠で踊らせるアバター: 人形の prefab（と、あれば手元のアバター）。同じものを2回入れても1体だけ置く
                var mannequinPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MmdWorld/Generated/Mannequin.prefab");
                settings.slotAvatars = local != null ? new List<GameObject> { mannequinPrefab, local, mannequinPrefab } : new List<GameObject> { mannequinPrefab, mannequinPrefab };
                EditorUtility.SetDirty(settings);
                // 2人目の立ち位置を右に 0.5m・前に 0.25m ずらす（y は使わない）
                song.partOffsets = new List<Vector3> { Vector3.zero, new Vector3(0.5f, 9f, 0.25f) };
                EditorUtility.SetDirty(song);
                WorldBuilder.Build();
                {
                    // 材料が同じなら、組み立て直しても区切りの Controller・表情を重ねたクリップを作り直さず使い回す（GUID も変わらない）
                    string Guid0() => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).First().segmentControllers[0]));
                    string firstGuid = Guid0();
                    WorldBuilder.Build();
                    var (created, reused) = WorldBuilder.LastReuse;
                    Check(created == 0 && reused > 0 && Guid0() == firstGuid, $"組み立て直しで、材料の変わらない Controller を使い回す（作った {created}・使い回した {reused}）");
                    // 材料（設定）を変えたら作り直し、要らなくなったものは消す
                    const string stalePath = "Assets/MmdWorld/Generated/Station/SelfTestUnused.controller";
                    UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(stalePath);
                    settings = MmdWorldSettings.LoadOrCreate();
                    settings.faceOverFx = !settings.faceOverFx;
                    EditorUtility.SetDirty(settings);
                    WorldBuilder.Build();
                    var (createdAfterChange, _) = WorldBuilder.LastReuse;
                    bool staleGone = AssetDatabase.LoadMainAssetAtPath(stalePath) == null;
                    settings = MmdWorldSettings.LoadOrCreate();
                    settings.faceOverFx = !settings.faceOverFx;
                    EditorUtility.SetDirty(settings);
                    WorldBuilder.Build();
                    var (createdBack, _) = WorldBuilder.LastReuse;
                    settings = MmdWorldSettings.LoadOrCreate();
                    Check(createdAfterChange > 0 && createdBack > 0 && staleGone,
                          $"設定を変えると Controller を作り直し（変えたとき {createdAfterChange}・戻したとき {createdBack}）、要らなくなった Controller は消す（{(staleGone ? "消えた" : "残った")}）");
                }
                var slots = UnityEngine.Object.FindObjectsOfType<DanceSlot>(true);
                Check(slots.Length == 6, "枠が6つになる: " + slots.Length);
                {
                    // 足した曲のステーションのクリップに、表情の .vmd の「あ」（30 フレームで 0.77。ブレンドシェイプの重みは 0〜100 なので 77）が重なっている
                    var sys = UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).First();
                    int index = Array.IndexOf(sys.songTitles, "自己テスト/曲:1");
                    var controller = index >= 0 ? sys.segmentControllers[sys.trackSegmentStart[sys.songPartStart[index]]] as UnityEditor.Animations.AnimatorController : null;
                    Check(index >= 0 && sys.songPartCount[index] == 3 && sys.trackNames[sys.songPartStart[index] + 1] == "selftest_left" && sys.stageOrigin != null,
                          "複数人の曲はパートの数だけトラックがあり、立ち位置の原点がある");
                    Check(index >= 0 && sys.TrackFor(index, 4) == sys.songPartStart[index] + 1, "枠5 は 2人目のパートを踊る（枠の順に割り当てて繰り返す）");
                    Check(index >= 0 && sys.trackOffsets.Length == sys.trackNames.Length && sys.trackOffsets[sys.songPartStart[index] + 1] == new Vector3(0.5f, 0f, 0.25f)
                          && sys.trackOffsets[sys.songPartStart[index] + 2] == Vector3.zero, "パートごとの立ち位置のずれがトラックに入る（y は 0、書いていないパートは 0）");
                    var clip = controller != null ? MmdWorld.Vmd.SegmentStates.Dance(controller).motion as AnimationClip : null;
                    var binding = clip != null ? AnimationUtility.GetCurveBindings(clip).FirstOrDefault(b => b.propertyName == "blendShape.あ") : default;
                    var curve = clip != null && binding.propertyName != null ? AnimationUtility.GetEditorCurve(clip, binding) : null;
                    Check(curve != null && Mathf.Abs(curve.Evaluate(1f) - 77f) < 0.5f,
                          $"表情の .vmd がステーションのクリップに重なる（クリップ {(clip != null ? clip.name : "なし")}、1秒の「あ」= {(curve != null ? curve.Evaluate(1f).ToString("F1") : "無し")}）");
                }
                int songCount = MmdWorldLibrary.Songs().Count;
                Check(slots.All(s => s.stations.Length == 2 && s.stations.All(st => st != null) && s.stationRoot != null), "どの枠にもステーションが2つ（交互に乗り換える用）ある");
                var pedestals = UnityEngine.Object.FindObjectsOfType<VRCAvatarPedestal>(true);
                Check(pedestals.Length == 1 && pedestals[0].blueprintId == TestAvatarId, "形の正しい ID の台だけが1つ置かれる");
                var system = UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).First();
                int segTotal = MmdWorldLibrary.Songs().Sum(sg => MmdWorldLibrary.Segments(sg).Count * MmdWorldLibrary.Parts(sg).Count);
                Check(system.segmentControllers.Length == segTotal && system.segmentControllers.All(c => c != null), $"区切り × パートの数だけ Controller がある: {system.segmentControllers.Length}");
                Check(system.inPlaceControllers.Length == segTotal && system.inPlaceControllers.All(c => c != null) && system.inPlaceControllers[0] != system.segmentControllers[0],
                      "「その場」用の Controller も同じ数だけある（移動ありとは別）");
                {
                    // 遅れを取り戻す版: 区切りごとに、区切りの時刻から 0.25 秒ずつ先から始まる（曲の終わりは越えない）
                    int lagPer = WorldBuilder.CatchUpVariants - 1;
                    var seg1 = system.segmentControllers[1] as UnityEditor.Animations.AnimatorController;
                    var lag2 = system.lagControllers.Length > 1 * lagPer + 1 ? system.lagControllers[1 * lagPer + 1] as UnityEditor.Animations.AnimatorController : null;
                    var s1 = seg1 != null ? MmdWorld.Vmd.SegmentStates.Dance(seg1) : null;
                    var l2 = lag2 != null ? MmdWorld.Vmd.SegmentStates.Dance(lag2) : null;
                    float length = s1 != null && s1.motion != null ? ((AnimationClip)s1.motion).length : 0f;
                    float diff = s1 != null && l2 != null ? (MmdWorld.Vmd.SegmentStates.NormalizedStart(lag2) - MmdWorld.Vmd.SegmentStates.NormalizedStart(seg1)) * length : -1f;
                    Check(system.lagControllers.Length == segTotal * lagPer && system.lagInPlaceControllers.Length == segTotal * lagPer
                          && system.lagControllers.All(c => c != null) && system.catchUpVariants == WorldBuilder.CatchUpVariants
                          && Mathf.Abs(diff - 2 * WorldBuilder.CatchUpStep) < 0.01f && l2.motion == s1.motion,
                          $"遅れを取り戻す版の Controller が区切りごとに {lagPer} 個あり、0.25 秒ずつ先から始まる（2つ目の版は {diff:F3} 秒先）");
                    // 表情を FX より優先する: 踊りの Controller で FX の重みを 0 にし、降りる前の Controller で 1 に戻す（アバターの SDK があるときだけ）
                    var layerControl = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("VRC.SDK3.Avatars.Components.VRCPlayableLayerControl")).FirstOrDefault(t => t != null);
                    if (layerControl != null && settings.faceOverFx)
                    {
                        float FxWeight(RuntimeAnimatorController c)
                        {
                            var ac = c as UnityEditor.Animations.AnimatorController;
                            var b = ac != null ? MmdWorld.Vmd.SegmentStates.Dance(ac).behaviours.FirstOrDefault(x => x.GetType() == layerControl) : null;
                            return b != null ? (float)layerControl.GetField("goalWeight").GetValue(b) : -1f;
                        }
                        Check(FxWeight(system.segmentControllers[0]) == 0f && FxWeight(system.lagInPlaceControllers[0]) == 0f && FxWeight(system.restoreControllers[0]) == 1f,
                              "踊りの Controller はアバターの FX の重みを 0 にし、降りる前の Controller で 1 に戻す");
                    }
                    // 降りる前に座り直すのは、枠ごとの戻す専用のステーション（Controller を組み立てで入れたまま、誰の手元でも差し替えない）
                    if (system.restoreControllers.Length > 0)
                        Check(slots.All(s => s.restoreStation != null && s.restoreStation.animatorController == system.restoreControllers[0] && !s.stations.Contains(s.restoreStation)),
                              "どの枠にも、戻す Controller が入ったままの、戻す専用のステーションがある");
                    Check(system.lagControllers.Concat(system.lagInPlaceControllers).Cast<UnityEditor.Animations.AnimatorController>()
                          .All(c => MmdWorld.Vmd.SegmentStates.NormalizedStart(c) < 1f), "遅れを取り戻す版は曲の終わりを越えない");
                    Check(system.segmentControllers.Concat(system.lagControllers).Cast<UnityEditor.Animations.AnimatorController>()
                          .All(c => MmdWorld.Vmd.SegmentStates.Dance(c).cycleOffset == 0f && c.layers[0].stateMachine.defaultState.name == MmdWorld.Vmd.SegmentStates.StartState),
                          "区切りの Controller は、ステートの cycleOffset ではなく、Start から Dance への遷移の offset で頭出しする（VRChat のステーションは cycleOffset を無視した）");
                }
                int timesTotal = MmdWorldLibrary.Songs().Sum(sg => MmdWorldLibrary.Segments(sg).Count);
                Check(system.segmentCount.Length == songCount && system.segmentTimes.Length == timesTotal && system.segmentTimes[system.segmentStart.Last()] == 0f, "区切りの表が曲ごとに 0 秒から並ぶ");
                Check(Mathf.Approximately(system.countdownSeconds, 5f), "カウントダウンの秒数が入る");
                Check(system.driveWhileDancing == settings.driveWhileDancing && Mathf.Approximately(system.driveSpeed, settings.driveSpeed)
                      && Mathf.Approximately(system.driveRadius, settings.driveRadius), "踊りながら動く設定（入れるか・速さ・距離）がワールドに入る");
                Check(system.songTitles.Contains("自己テスト/曲:1"), "足した曲がパネルの曲に入る");
                int expectedSlotAvatars = local != null ? 2 : 1;
                Check(system.slotAvatars.Length == expectedSlotAvatars && system.slotAvatarNames.Length == expectedSlotAvatars, "枠で踊らせるアバターが置かれる（重複は1体）: " + system.slotAvatars.Length);
                Check(system.slotAvatars.All(a => a != null && !a.gameObject.activeSelf && a.runtimeAnimatorController != null), "枠のアバターは最初は隠れていて、踊りの Animator が付いている");
                Check(system.slotAvatars.All(a => a.cullingMode == AnimatorCullingMode.AlwaysAnimate && a.GetComponentsInChildren<SkinnedMeshRenderer>(true).All(r => r.updateWhenOffscreen)),
                      "枠のアバターは見えていなくても動き続け、踊りで動いてもメッシュが消えない（毎フレーム見える範囲を測り直す）");
                var previewStates = ((UnityEditor.Animations.AnimatorController)system.slotAvatars.First().runtimeAnimatorController).layers[0].stateMachine.states.Select(st => st.state.name).ToList();
                Check(Enumerable.Range(0, system.trackNames.Length).All(t => previewStates.Contains("Track" + t) && previewStates.Contains("Track" + t + "_InPlace")),
                      "枠のアバターの Controller に、トラックごとの移動ありと「その場」のステートがある");
                Check(system.uiCopies == 2 && system.slotTexts.Length == 8 && system.songRowTexts.Length == 14 && system.modelRowTexts.Length == 14
                      && UnityEngine.Object.FindObjectsOfType<DanceButton>(true).Count(b => b.eventName == nameof(DanceSystem.SlotButton)) == 8,
                      "タブレットと舞台の横のパネルの両方に、枠の列（4つ）と左右の一覧（7行ずつ）がある");
                Check(system.permissions != null && system.permissions.system == system
                      && UnityEngine.Object.FindObjectsOfType<DanceButton>(true).Count(b => b.eventName == nameof(DanceSystem.ToggleLeftList)) == 2,
                      "操作の権限が置かれ、タブレットとパネルの左の一覧の見出しが「人と権限」への切り替えボタンになる");
                var tablet = UnityEngine.Object.FindObjectsOfType<DanceTablet>(true).First();
                // スマホ用の「メニュー」ボタンは除く
                var panelButtons = UnityEngine.Object.FindObjectsOfType<DanceButton>(true).Where(b => !tablet.buttons.Contains(b) && b.target != tablet).ToList();
                Check(panelButtons.Count == tablet.buttons.Length - 1 && panelButtons.All(b => b.GetComponent<Collider>() != null && b.target == system),
                      "舞台の横のパネルは、タブレットと同じボタン（「閉じる」以外）を、当たり判定つきで持つ");
                Check(panelButtons.All(b => b.GetComponent<Collider>().isTrigger) && GameObject.Find("Panel").GetComponentsInChildren<Collider>(true).All(c => c.isTrigger),
                      "舞台の横のパネルの当たり判定はトリガーだけ（体当たりしてもすり抜ける）");
                Check(GameObject.Find("Mirror") == null, "客席の鏡は置かない");
                Check(tablet.buttonColliders.Length == tablet.buttons.Length && tablet.buttonColliders.All(c => c != null && c.isTrigger && !c.enabled)
                      && tablet.touchToggle != null && !tablet.touchToggle.activeSelf && tablet.touchToggle.GetComponentInChildren<DanceButton>(true).eventName == nameof(DanceTablet.Toggle),
                      "スマホ用: タブレットのボタンに（ふだんは切った）当たり判定があり、「メニュー」ボタンがある");
                Check(!GameObject.Find("Floor").GetComponent<Renderer>().enabled && GameObject.Find("Floor").GetComponent<Collider>() != null, "床は見えないが、当たり判定はある");
                var pads = UnityEngine.Object.FindObjectsOfType<DanceSlot>(true).Select(s => s.pad != null && s.pad.sharedMaterial != null ? s.pad.sharedMaterial.shader.name : "(なし)").ToList();
                Check(pads.All(n => n == "VRChat/Mobile/Standard Lite"), "台座などのマテリアルは Quest 向けの軽いシェーダー: " + string.Join(", ", pads.Distinct()));
                Check(UnityEngine.Object.FindObjectsOfType<DanceButton>(true).All(b => b.eventName != nameof(DanceSlot.NextAvatar)), "枠ごとの、アバターを順に切り替えるボタンは無い");
                if (local != null)
                {
                    var placed = system.slotAvatars.First(a => a.name == local.name).gameObject;
                    int avatarParts = placed.GetComponentsInChildren<Component>(true).Count(c => c != null && (c.GetType().FullName ?? "").StartsWith("VRC.SDK3.Avatars"));
                    Check(avatarParts == 0, "手元のアバターからアバター専用の部品が外れている");
                }
                if (local != null)
                    Check(system.previewDancers.Length == 1 && system.previewDancers[0].name.Contains(local.name), "お手本に手元のアバターが入る（空の欄は飛ばす）");
                else
                    Check(system.previewDancers.Length == 1 && system.previewDancers[0].name.Contains("Mannequin"), "お手本が空なら付属の人形");

                CheckFrameworkUpdate(Check);
            }
            catch (Exception e)
            {
                failures.Add("例外: " + e);
            }
            finally
            {
                if (songPath != null)
                {
                    string dir = Path.GetDirectoryName(songPath).Replace('\\', '/');
                    MmdWorldLibrary.RemoveSong(AssetDatabase.LoadAssetAtPath<DanceSong>(songPath));
                    Check(!AssetDatabase.IsValidFolder(dir), "消すと曲のフォルダごと無くなる");
                    Check(MmdWorldLibrary.Songs().Count == before, "曲の数が元に戻る");
                }
                // シーンを作り直すと設定のアセットも外されて参照が切れるので、読み直してから戻す
                settings = MmdWorldSettings.LoadOrCreate();
                (settings.slotCount, settings.countdownSeconds, settings.previewDancers, settings.pedestalAvatarIds) = saved;
                settings.slotAvatars = savedSlotAvatars;
                foreach (var pair in orders)
                {
                    var s = AssetDatabase.LoadAssetAtPath<DanceSong>(pair.Key);
                    if (s == null || s.order == pair.Value) continue;
                    s.order = pair.Value;
                    EditorUtility.SetDirty(s);
                }
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
                // 土台の更新の確かめで動かした、組み立てた部分の親の位置を戻してから組み立て直す
                foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                    if (root.name == WorldBuilder.GeneratedRootName) root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                WorldBuilder.Build();
                Directory.Delete(temp, true);
            }
            return failures;
        }

        /// <summary>
        /// 土台を新しくして組み立て直しても、作る人のワールドが壊れないか（docs/decisions.md 2026-10-16）。
        /// 親の外に置いたもの・ワールド ID・親の位置が残る、前の版のシーンを移せる、前の版から残ったファイルを見分けて消せる、前の形の設定を移せる。
        /// </summary>
        static void CheckFrameworkUpdate(Action<bool, string> check)
        {
            const string TestWorldId = "wrld_00000000-0000-0000-0000-000000000000";
            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects().Where(r => r.name == WorldBuilder.GeneratedRootName).ToList();
            check(roots.Count == 1 && roots[0].GetComponentInChildren<DanceSystem>(true) != null
                  && scene.GetRootGameObjects().All(r => r == roots[0] || r.GetComponentInChildren<VRC.SDKBase.VRC_SceneDescriptor>(true) != null || r.GetComponent<Light>() != null),
                  "組み立てたものは1つの親の下にまとまり、親の外は VRCWorld と明かりだけ");

            // 作る人が飾りを置き、ワールド ID を入れ、ギミックを動かしてから組み立て直す
            var pipeline = UnityEngine.Object.FindObjectsOfType<VRC.Core.PipelineManager>(true).FirstOrDefault();
            string savedId = pipeline != null ? pipeline.blueprintId : null;
            // 組み立てはシーンを開き直すので、前に取った参照は切れる（null と比べると切れたかどうかになる）。あったかどうかを先に覚える
            bool hadPipeline = pipeline != null;
            var decoration = new GameObject("SelfTestDecoration");
            if (pipeline != null)
            {
                pipeline.blueprintId = TestWorldId;
                EditorUtility.SetDirty(pipeline);
            }
            roots[0].transform.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 90f, 0f));
            // 1.0 で組み立てたシーン（親の名前が前のもの）からの組み立て直しも、同じ扱いになること
            roots[0].name = WorldBuilder.OldGeneratedRootName;
            EditorSceneManager.SaveScene(scene);
            try
            {
                WorldBuilder.Build();
                scene = EditorSceneManager.GetActiveScene();
                var after = scene.GetRootGameObjects();
                var newRoots = after.Where(r => r.name == WorldBuilder.GeneratedRootName).ToList();
                check(after.Any(r => r.name == "SelfTestDecoration"), "組み立て直しても、親の外に置いたものは残る");
                check(newRoots.Count == 1 && (newRoots[0].transform.position - new Vector3(3f, 0f, 2f)).sqrMagnitude < 1e-6f
                      && Quaternion.Angle(newRoots[0].transform.rotation, Quaternion.Euler(0f, 90f, 0f)) < 0.01f, "組み立て直しても、親の位置と向きは保つ");
                var pipelines = UnityEngine.Object.FindObjectsOfType<VRC.Core.PipelineManager>(true);
                check(!hadPipeline || (pipelines.Length == 1 && pipelines[0].blueprintId == TestWorldId), "組み立て直しても、VRCWorld は1つのままで、ワールド ID が残る: " + string.Join(", ", pipelines.Select(p => p.gameObject.name + "=" + p.blueprintId)));
                check(UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).Length == 1 && UnityEngine.Object.FindObjectsOfType<Light>(true).Length == 1, "組み立て直しても、ギミックと明かりは増えない");
                var system = UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).First();
                check(system.frameworkVersion == MmdWorldVersion.Version && MmdWorldSettings.LoadOrCreate().builtFrameworkVersion == MmdWorldVersion.Version
                      && !MmdWorldVersion.NeedsRebuild(MmdWorldSettings.LoadOrCreate()), "組み立てた土台の版がワールドと設定に入る");
                check(system.textsJa[DanceSystem.T_play] == "▶ 再生" && system.textsEn[DanceSystem.T_play] == "▶ Play" && system.textsJa.Length == system.textsEn.Length
                      && system.textsEn.All(t => !string.IsNullOrEmpty(t)) && system.fixedTexts.Length == system.fixedTextIds.Length && system.fixedTexts.All(t => t != null)
                      && system.fixedButtons.Length == system.fixedButtonIds.Length && system.fixedButtons.All(b => b != null), "ワールドの画面の日本語と英語の文言が入る");
                var gate = new RebuildCheck();
                var texts = system.textsEn;
                check(gate.OnBuildRequested(VRC.SDKBase.Editor.BuildPipeline.VRCSDKRequestedBuildType.Scene), "組み立てたワールドはビルドできる");
                system.textsEn = null;
                check(RebuildCheck.MissingTexts(system), "文言の入っていない（前の版で組み立てた）ワールドを見分ける");
                system.textsEn = texts;

                // 前の版（シーンを丸ごと作り直していたころ）のシーン: 親が無く、組み立てたものがシーンの直下に並ぶ
                var root = newRoots[0];
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var child in root.transform.Cast<Transform>().ToList()) child.SetParent(null, true);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(GameObject.Find("SelfTestDecoration"));
                EditorSceneManager.SaveScene(scene);
                WorldBuilder.Build();
                scene = EditorSceneManager.GetActiveScene();
                check(UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).Length == 1 && scene.GetRootGameObjects().Count(r => r.name == WorldBuilder.GeneratedRootName) == 1
                      && UnityEngine.Object.FindObjectsOfType<VRC.Core.PipelineManager>(true).Length == (hadPipeline ? 1 : 0),
                      "前の版のシーンを組み立て直すと、ギミックが1つの親の下にまとまり、VRCWorld は残る: DanceSystem " + UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).Length
                      + " / シーンの直下 " + string.Join(", ", scene.GetRootGameObjects().Select(r => r.name)) + " / PipelineManager " + UnityEngine.Object.FindObjectsOfType<VRC.Core.PipelineManager>(true).Length);
            }
            finally
            {
                var deco = GameObject.Find("SelfTestDecoration");
                if (deco != null) UnityEngine.Object.DestroyImmediate(deco);
                // 変えたことを知らせないと、VRCWorld（プレハブ）の変更として保存されない
                foreach (var p in UnityEngine.Object.FindObjectsOfType<VRC.Core.PipelineManager>(true))
                {
                    p.blueprintId = savedId ?? "";
                    EditorUtility.SetDirty(p);
                }
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            }

            // 前の版から残ったファイル: 一覧に無い土台のファイルを見分けて消す。一覧が無ければ（開発用のリポジトリ）何も出さない
            var manifestBackup = MmdWorldVersion.BackupManifest();
            if (manifestBackup == null) check(MmdWorldVersion.StaleFiles().Count == 0, "土台のファイルの一覧が無ければ、古いファイルは無いとみなす");
            const string stalePath = MmdWorldVersion.PackageRoot + "/Editor/SelfTestStale.txt";
            try
            {
                MmdWorldVersion.WriteManifest(MmdWorldVersion.ManifestPath, MmdWorldVersion.FrameworkFiles());
                AssetDatabase.ImportAsset(MmdWorldVersion.ManifestPath);
                File.WriteAllText(stalePath, "前の版の土台のファイルの代わり");
                AssetDatabase.ImportAsset(stalePath);
                var stale = MmdWorldVersion.StaleFiles();
                check(stale.Count == 1 && stale[0] == stalePath && MmdWorldVersion.ManifestVersion() == MmdWorldVersion.Version, "一覧に無い土台のファイルを、前の版のものと見分ける: " + string.Join(", ", stale));
                check(MmdWorldVersion.DeleteStaleFiles() == 1 && !File.Exists(stalePath) && MmdWorldVersion.StaleFiles().Count == 0, "前の版のファイルを消せる（一覧にあるものは消さない）");
            }
            finally
            {
                AssetDatabase.DeleteAsset(stalePath);
                MmdWorldVersion.RestoreManifest(manifestBackup);
            }
            check(UnityEngine.Object.FindObjectsOfType<VRC.Core.PipelineManager>(true).All(p => p.blueprintId == (savedId ?? "")), "確かめのあと、ワールド ID を元に戻す");
            check(manifestBackup == null ? !File.Exists(MmdWorldVersion.ManifestPath) && !File.Exists(MmdWorldVersion.ManifestPath + ".meta")
                                         : File.ReadAllText(MmdWorldVersion.ManifestPath) == manifestBackup[0], "確かめのあと、一覧を元に戻す（無かったら残さない）");

            // 0.x の置き場所（Assets/MmdWorld/Scripts など）に残った土台のファイルを見つけて、それだけを消す（作る人が置いたファイルは残す）。
            // 前の置き場所に本物が残っていたり、Assets/MmdWorld/Editor が既にあったりするプロジェクトでは、作る人のものを壊さないよう試さない
            const string legacyDir = "Assets/MmdWorld/Editor";
            const string legacyFile = legacyDir + "/FrameworkManifest.txt"; // 0.x の .unitypackage に入っていた一覧（コンパイルされないので試しに置ける）
            const string ownFile = legacyDir + "/SelfTestOwnFile.txt";
            var legacyBefore = MmdWorldVersion.LegacyFilesPresent();
            check(legacyBefore.Count == 0, "開発用のプロジェクトには、前の置き場所の土台が無い: " + string.Join(", ", legacyBefore));
            if (legacyBefore.Count == 0 && !Directory.Exists(legacyDir))
            {
                try
                {
                    Directory.CreateDirectory(legacyDir);
                    File.WriteAllText(legacyFile, "version 0.2.1");
                    File.WriteAllText(ownFile, "作る人が置いたファイルの代わり");
                    AssetDatabase.Refresh();
                    check(MmdWorldVersion.LegacyFilesPresent().SequenceEqual(new[] { legacyFile }), "前の置き場所に残った土台のファイルを見つける（作る人のファイルは数えない）");
                    check(MmdWorldVersion.DeleteLegacyFiles() == 1 && !File.Exists(legacyFile) && File.Exists(ownFile) && AssetDatabase.IsValidFolder(legacyDir),
                          "前の置き場所の土台のファイルだけを消し、作る人のファイルとそのフォルダは残す");
                    File.WriteAllText(legacyFile, "version 0.2.1");
                    AssetDatabase.DeleteAsset(ownFile);
                    AssetDatabase.Refresh();
                    check(MmdWorldVersion.DeleteLegacyFiles() == 1 && !AssetDatabase.IsValidFolder(legacyDir) && AssetDatabase.IsValidFolder(MmdWorldVersion.PackageRoot + "/Editor"),
                          "土台のファイルを消して空になった前の置き場所のフォルダは消す。パッケージの土台は消さない");
                }
                finally
                {
                    if (AssetDatabase.IsValidFolder(legacyDir)) AssetDatabase.DeleteAsset(legacyDir);
                }
            }

            // 版を持つ前の設定を、今の形に移す
            var old = ScriptableObject.CreateInstance<MmdWorldSettings>();
            old.dataVersion = 0;
            old.Migrate();
            check(old.dataVersion == MmdWorldSettings.CurrentDataVersion, "版を持つ前の設定を、今の形に移す");
            UnityEngine.Object.DestroyImmediate(old);
        }

        static GameObject FindLocalAvatar()
        {
            if (!AssetDatabase.IsValidFolder("Assets/LocalOnly")) return null;
            foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/LocalOnly" }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var animator = go != null ? go.GetComponent<Animator>() : null;
                if (animator != null && animator.avatar != null && animator.avatar.isHuman) return go;
            }
            return null;
        }
    }
}
