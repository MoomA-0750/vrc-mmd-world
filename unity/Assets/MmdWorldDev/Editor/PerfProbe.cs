using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// 開発用（配る土台のパッケージには入れない。Assets/MmdWorldDev にある）。
    /// エディタの重さを測る（組み立て・.vmd の取り込み・マネージャーのウィンドウ）。結果は [MmdWorld.Perf] の行でコンソールに出し、Temp/MmdPerf.txt にも書く。
    /// - batchmode: -executeMethod MmdWorld.EditorTools.PerfProbe.MeasureBatch（ライブラリの処理・.vmd の取り込み直し・組み立て）
    /// - 開いているエディタ: Temp/MmdCommand.txt に PerfWindow（マネージャーの描き直し・題名を打ったとき・ウィンドウに戻ったとき）
    /// </summary>
    [InitializeOnLoad]
    public static class PerfProbe
    {
        static PerfProbe()
        {
            DevCommands.Extra["PerfWindow"] = _ => MeasureWindow();
        }

        public const string ResultFile = "Temp/MmdPerf.txt";
        static readonly List<string> Lines = new List<string>();

        static void Report(string line)
        {
            Lines.Add(line);
            Debug.Log("[MmdWorld.Perf] " + line);
        }

        static void Flush()
        {
            Directory.CreateDirectory("Temp");
            File.WriteAllLines(ResultFile, Lines);
            Lines.Clear();
        }

        /// <summary>f を n 回呼んだ1回あたりのミリ秒。</summary>
        static double Time(Action f, int n = 1)
        {
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < n; i++) f();
            return sw.Elapsed.TotalMilliseconds / n;
        }

        public static void MeasureBatch()
        {
            try
            {
                MeasureLibrary();
                MeasureVmdImport();
                MeasureMerge();
                Report($"組み立て {Time(WorldBuilder.Build) / 1000:F2}s（内訳は直前の「組み立て 計」の行）");
                Report($"組み立て2回目 {Time(WorldBuilder.Build) / 1000:F2}s");
                // 材料の印を消して、区切りの Controller・表情を重ねたクリップを全部作り直すとき（土台を上げた最初の組み立て・曲を全部入れ替えたとき）
                File.Delete("Assets/MmdWorld/Generated/BuildKeys.txt");
                Report($"組み立て（全部作り直す） {Time(WorldBuilder.Build) / 1000:F2}s");
                Flush();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Flush();
                EditorApplication.Exit(1);
            }
        }

        /// <summary>マネージャーが描き直しのたびに数え直すもの（MmdWorldManagerWindow.Rebuild）と、アバターの確かめ。</summary>
        public static void MeasureLibrary()
        {
            var settings = MmdWorldSettings.LoadOrCreate();
            List<DanceSong> songs = null;
            Report($"Songs() {Time(() => songs = MmdWorldLibrary.Songs(), 5):F1}ms（{songs.Count} 曲）");
            Report($"StaleFiles() {Time(() => MmdWorldVersion.StaleFiles(), 5):F1}ms");
            Report($"FrameworkFiles() {Time(() => MmdWorldVersion.FrameworkFiles(), 5):F1}ms");
            Report($"AndroidAudioMegabytes {Time(() => MmdWorldLibrary.AndroidAudioMegabytes(songs), 5):F1}ms");
            Report($"IsDance・Segments（全曲） {Time(() => { foreach (var s in songs) { MmdWorldLibrary.IsDance(s); MmdWorldLibrary.Segments(s); } }, 5):F1}ms");
            foreach (var model in settings.previewDancers.Concat(settings.slotAvatars).Where(m => m != null))
                Report($"CheckAvatar({model.name}) {Time(() => MmdWorldLibrary.CheckAvatar(model, songs), 3):F1}ms");
            Report($"MmdWorldSettings.LoadOrCreate {Time(() => MmdWorldSettings.LoadOrCreate(), 5):F1}ms");
            Report($"AssetDatabase.SaveAssets（変更なし） {Time(AssetDatabase.SaveAssets, 5):F1}ms");
        }

        /// <summary>曲の .vmd を1つずつ取り込み直す時間。</summary>
        public static void MeasureVmdImport()
        {
            foreach (var song in MmdWorldLibrary.Songs())
                foreach (var clip in MmdWorldLibrary.Parts(song).Append(song.face).Where(c => c != null))
                {
                    string path = AssetDatabase.GetAssetPath(clip);
                    Report($".vmd の取り込み {path} {Time(() => AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate)) / 1000:F2}s（{new FileInfo(path).Length / 1024} KB）");
                }
        }

        /// <summary>
        /// 開いている全部のウィンドウ（Scene・Game・Inspector・VRChat SDK など）を1回描く時間。どれが重いかを見る。
        /// 何も選ばないときと、シーンの DanceSystem・設定・曲を選んだとき（Inspector に出る）で測る。後ろに隠れたタブは描かれないので、Inspector は前に出してから測り、最後に元のタブへ戻す。
        /// </summary>
        static void MeasureAllWindows()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var repaintNow = typeof(EditorWindow).GetMethod("RepaintImmediately", any);
            var windows = Resources.FindObjectsOfTypeAll<EditorWindow>().Where(w => w != null && w.GetType() != typeof(MmdWorldManagerWindow)).ToList();
            var inspectorType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
            var focused = EditorWindow.focusedWindow;
            var inspector = windows.FirstOrDefault(w => w.GetType() == inspectorType);
            if (inspector != null) inspector.Focus();
            var targets = new List<(string name, UnityEngine.Object obj)>
            {
                ("何も選ばない", null),
                ("DanceSystem", UnityEngine.Object.FindObjectsOfType<DanceSystem>(true).Select(d => d.gameObject).FirstOrDefault()),
                ("設定", MmdWorldSettings.LoadOrCreate()),
                ("曲", MmdWorldLibrary.Songs().FirstOrDefault()),
            };
            foreach (var (name, obj) in targets)
            {
                Selection.activeObject = obj;
                foreach (var w in windows) repaintNow.Invoke(w, null);
                var times = windows.Select(w => (w, ms: Time(() => repaintNow.Invoke(w, null), 5))).OrderByDescending(x => x.ms).ToList();
                Report($"全ウィンドウを描く（{name}） 計 {times.Sum(x => x.ms):F1}ms: " + string.Join("、", times.Where(x => x.ms >= 0.5).Select(x => $"{x.w.GetType().Name}「{x.w.titleContent.text}」 {x.ms:F1}ms")));
            }
            Selection.activeObject = null;
            if (focused != null) focused.Focus();
        }

        /// <summary>表情を重ねたクリップを作る各段（WorldBuilder.WithFace と同じ手順）。曲の1つ目のモーションを、体にも表情にも使う。</summary>
        public static void MeasureMerge()
        {
            var body = MmdWorldLibrary.Songs().Select(s => s.motion).FirstOrDefault(c => c != null);
            if (body == null) return;
            var face = body;
            AnimationClip merged = null;
            EditorCurveBinding[] bindings = null;
            AnimationCurve[] curves = null;
            double tInst = Time(() => merged = UnityEngine.Object.Instantiate(body));
            double tBind = Time(() => bindings = AnimationUtility.GetCurveBindings(face).Where(b => b.type == typeof(SkinnedMeshRenderer)).ToArray());
            double tGet = Time(() => curves = bindings.Select(b => AnimationUtility.GetEditorCurve(face, b)).ToArray());
            double tSet = Time(() => AnimationUtility.SetEditorCurves(merged, bindings, curves));
            const string path = "Assets/MmdWorld/Generated/PerfMerge.anim";
            double tCreate = Time(() => AssetDatabase.CreateAsset(merged, path));
            AssetDatabase.DeleteAsset(path);
            Report($"表情を重ねる: 複製 {tInst:F0}ms、表情のカーブを探す {tBind:F0}ms、読む {tGet:F0}ms（{bindings.Length} 本）、入れる {tSet:F0}ms、保存 {tCreate:F0}ms（{body.name}、全カーブ {AnimationUtility.GetCurveBindings(body).Length} 本）");
        }

        /// <summary>開いているエディタで、マネージャーのウィンドウを描く重さを測る。</summary>
        public static void MeasureWindow()
        {
            try
            {
                MeasureLibrary();
                var window = EditorWindow.GetWindow<MmdWorldManagerWindow>("MMD World");
                window.position = new Rect(window.position.x, 80, Mathf.Max(window.position.width, 720), 1000);
                window.Focus();
                var type = typeof(MmdWorldManagerWindow);
                const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var repaintNow = typeof(EditorWindow).GetMethod("RepaintImmediately", any);
                void Call(string name) => type.GetMethod(name, any)?.Invoke(window, null);
                void Draw() => repaintNow.Invoke(window, null);

                Draw();
                Report($"描き直し（変わったものなし） {Time(Draw, 20):F1}ms");
                Report($"描き直し（ウィンドウに戻ったとき OnFocus） {Time(() => { Call("OnFocus"); Draw(); }, 5):F1}ms");
                Report($"描き直し（Project が変わったとき OnProjectChange） {Time(() => { Call("OnProjectChange"); Draw(); }, 5):F1}ms");
                // 曲の題名を1文字打ったとき: 題名を書き換えて保存し（OnGUI と同じ）、Project が変わった知らせと描き直しが来る
                var song = MmdWorldLibrary.Songs().FirstOrDefault();
                if (song != null)
                {
                    string title = song.title;
                    // OnGUI が1文字ごとにすること: 直す前は保存して Project が変わった知らせで数え直す。直したあとは保存を待つ（SaveSoon）だけ
                    var saveSoon = type.GetMethod("SaveSoon", any);
                    Action perKey = saveSoon != null ? () => saveSoon.Invoke(window, null) : () => { AssetDatabase.SaveAssets(); Call("OnProjectChange"); };
                    try
                    {
                        Report($"題名を1文字打ったとき {Time(() => { song.title += "x"; EditorUtility.SetDirty(song); perKey(); Draw(); }, 10):F1}ms（{(saveSoon != null ? "保存は打ち終わってから" : "1文字ごとに保存")}）");
                    }
                    finally
                    {
                        // 途中で失敗しても、題名は必ず元に戻して保存する（足した x が作る人の曲に残らないように）
                        song.title = title;
                        EditorUtility.SetDirty(song);
                        Call("SaveNow");
                        AssetDatabase.SaveAssets();
                    }
                }
                window.Close();
                MeasureAllWindows();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Report("失敗: " + e.Message);
            }
            Flush();
        }
    }
}
