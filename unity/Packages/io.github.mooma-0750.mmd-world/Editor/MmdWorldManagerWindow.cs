using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// 曲・お手本のアバター・着替えの台・枠の数をまとめて扱うウィンドウ。
    /// .vmd と音声（エクスプローラーからでも Project からでも）をドロップすると曲が1つ増え、「ワールドを組み立て直す」でシーンに反映される。
    /// </summary>
    public sealed class MmdWorldManagerWindow : EditorWindow
    {
        Vector2 _scroll;
        string _message;
        MessageType _messageType;

        [MenuItem("MMD World/マネージャー", priority = 0)]
        public static void Open() => GetWindow<MmdWorldManagerWindow>("MMD World");

        /// <summary>
        /// 描くのに使う、数えるのが重いもの（曲の一覧・アバターの確かめ・ディスクを読むものなど）。
        /// OnGUI はマウスを動かすだけでも何度も呼ばれるので、毎回は数えない。Project が変わったとき・ウィンドウに戻ったとき・元に戻したとき・ウィンドウで何か変えたときだけ、次の Layout で数え直す。
        /// </summary>
        sealed class View
        {
            public MmdWorldSettings settings;
            public List<DanceSong> songs;
            public List<string> stale;
            public List<string> legacy;
            public float androidMB;
            public readonly Dictionary<DanceSong, bool> isDance = new Dictionary<DanceSong, bool>();
            public readonly Dictionary<DanceSong, int> segments = new Dictionary<DanceSong, int>();
            public int controllers;
        }

        View _view;
        bool _viewDirty = true;
        // アバターの確かめは、モデルと全曲のモーション・表情が同じなら使い回す（曲の題名を打つたびに、モーションの全カーブを読み直さないように）
        readonly Dictionary<GameObject, (string key, MmdWorldLibrary.AvatarCheck check)> _avatarChecks = new Dictionary<GameObject, (string, MmdWorldLibrary.AvatarCheck)>();
        string _avatarCheckKey;
        // VCC に登録されたアバターのプロジェクト（ディスクを読む）。ウィンドウに戻ったときに読み直す
        List<string> _projects;
        // VR 用の部品はスクリプトの読み込み（ドメインの読み直し）でしか変わらない
        static bool? _hasTrackingControl;

        void OnEnable() => Undo.undoRedoPerformed += MarkDirty;
        void OnDisable() { Undo.undoRedoPerformed -= MarkDirty; SaveNow(); }
        void OnProjectChange() { _avatarChecks.Clear(); MarkDirty(); }
        void OnFocus() { _projects = null; MarkDirty(); }
        void OnLostFocus() => SaveNow();

        // 曲・設定の保存は、打ち終わってから（最後の変更から SaveDelay 秒後か、ウィンドウを離れたとき）にまとめる。
        // 1文字打つたびに SaveAssets すると、ファイルの書き出し・取り込み・Project が変わった知らせ・一覧の数え直しが毎回走り、打つのが重くなっていた（2026-12-01）
        const double SaveDelay = 1.0;
        double _saveAt = -1;

        void SaveSoon()
        {
            _saveAt = EditorApplication.timeSinceStartup + SaveDelay;
            EditorApplication.update -= SaveWhenIdle;
            EditorApplication.update += SaveWhenIdle;
        }

        void SaveWhenIdle()
        {
            if (EditorApplication.timeSinceStartup >= _saveAt) SaveNow();
        }

        /// <summary>待っている保存があれば今する（組み立て・書き出しの前、ウィンドウを離れたとき・閉じたとき）。</summary>
        void SaveNow()
        {
            EditorApplication.update -= SaveWhenIdle;
            if (_saveAt < 0) return;
            _saveAt = -1;
            AssetDatabase.SaveAssets();
        }

        void MarkDirty()
        {
            _viewDirty = true;
            Repaint();
        }

        void Rebuild()
        {
            var v = new View { settings = MmdWorldSettings.LoadOrCreate(), songs = MmdWorldLibrary.Songs(), stale = MmdWorldVersion.StaleFiles(), legacy = MmdWorldVersion.LegacyFilesPresent() };
            v.androidMB = MmdWorldLibrary.AndroidAudioMegabytes(v.songs);
            foreach (var song in v.songs)
            {
                v.isDance[song] = MmdWorldLibrary.IsDance(song);
                v.segments[song] = MmdWorldLibrary.Segments(song).Count;
                v.controllers += v.segments[song] * MmdWorldLibrary.Parts(song).Count;
            }
            v.controllers *= 2 * WorldBuilder.CatchUpVariants;
            _avatarCheckKey = string.Join(",", v.songs.Select(sg => $"{(sg.motion != null ? sg.motion.GetInstanceID() : 0)}/{(sg.face != null ? sg.face.GetInstanceID() : 0)}"));
            _view = v;
            _viewDirty = false;
        }

        MmdWorldLibrary.AvatarCheck CheckAvatar(GameObject model)
        {
            if (_avatarChecks.TryGetValue(model, out var cached) && cached.key == _avatarCheckKey) return cached.check;
            var check = MmdWorldLibrary.CheckAvatar(model, _view.songs);
            _avatarChecks[model] = (_avatarCheckKey, check);
            return check;
        }

        void OnGUI()
        {
            // 数え直すのは Layout のときだけ（Layout と Repaint で並ぶものが変わると、Unity が描けなくなる）
            if (_view == null || (_viewDirty && Event.current.type == EventType.Layout)) Rebuild();
            var settings = _view.settings;
            if (settings == null) { Rebuild(); settings = _view.settings; }
            var songs = _view.songs;

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
            DrawTrackingControl();
            DrawFrameworkUpdate(settings);

            DrawSongs(songs);
            EditorGUILayout.Space(12);
            DrawDancers(settings, songs);
            EditorGUILayout.Space(12);
            DrawSlotAvatars(settings, songs);
            EditorGUILayout.Space(12);
            DrawAvatarImport();
            EditorGUILayout.Space(12);
            DrawPedestals(settings);
            EditorGUILayout.Space(12);
            DrawWorld(settings);
            EditorGUILayout.EndScrollView();
        }

        /// <summary>
        /// 土台を新しくしたあとの後始末（CHANGELOG.md の「更新のしかた」）。前の版から残ったファイルがあれば消すボタン、組み立てたときの版と今の版が違えば組み立て直すボタンを出す。
        /// </summary>
        void DrawFrameworkUpdate(MmdWorldSettings settings)
        {
            var legacy = _view.legacy;
            if (legacy.Count > 0)
            {
                EditorGUILayout.HelpBox($"前のバージョン（0.x）の土台のファイルが、前の置き場所に {legacy.Count} 個残っています。1.0.0 から土台はパッケージ（" + MmdWorldVersion.PackageRoot + "）にあり、残っているとコンパイルできないことがあります。\n" +
                                        string.Join("\n", legacy.Take(8)) + (legacy.Count > 8 ? "\n…" : "") + "\n削除したあと、.unitypackage で入れた場合は、このバージョンの .unitypackage をもう一度 Import してください（曲・設定・シーンは消えません）。\n削除するのは土台のファイルだけです。自分で置いたファイルは残ります。", MessageType.Error);
                if (GUILayout.Button("前の場所にある土台のファイルを削除"))
                {
                    Show($"{MmdWorldVersion.DeleteLegacyFiles()} 個のファイルを削除しました", MessageType.Info);
                    MarkDirty();
                }
            }
            var stale = _view.stale;
            if (stale.Count > 0)
            {
                EditorGUILayout.HelpBox($"前のバージョンの土台のファイルが {stale.Count} 個残っています（現在のバージョン {MmdWorldVersion.Version} では削除したもの）。残っているとコンパイルできないことがあります。\n" +
                                        string.Join("\n", stale.Take(8)) + (stale.Count > 8 ? "\n…" : ""), MessageType.Warning);
                if (GUILayout.Button("前のバージョンのファイルを削除"))
                    Show($"{MmdWorldVersion.DeleteStaleFiles()} 個のファイルを削除しました", MessageType.Info);
            }
            if (MmdWorldVersion.NeedsRebuild(settings))
            {
                EditorGUILayout.HelpBox($"土台が {settings.builtFrameworkVersion} から {MmdWorldVersion.Version} に変わりました。CHANGELOG.md の「更新のしかた」を見てから、ワールドを組み立て直してください（シーンの「{WorldBuilder.GeneratedRootName}」の外に置いたものは残ります）。", MessageType.Warning);
                if (GUILayout.Button("ワールドを組み立て直す") && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    SaveNow();
                    WorldBuilder.Build();
                    Show("組み立て直しました（土台 " + MmdWorldVersion.Version + "）", MessageType.Info);
                }
            }
        }

        /// <summary>VR で踊りを体に乗せる部品が無ければ、目立つように出して、入れるボタンを置く。</summary>
        void DrawTrackingControl()
        {
            _hasTrackingControl ??= MmdWorldLibrary.HasTrackingControl();
            if (_hasTrackingControl.Value) return;
            EditorGUILayout.HelpBox("VR 用の部品（アバター SDK の VRCSDK3A.dll）がありません。このままでは、VR で踊りが体に乗らず（その場で足踏みのようになります）、降りてもトラッキングが戻りません。\n" +
                                    "アバター用のプロジェクトの Packages/com.vrchat.avatars/Runtime/VRCSDK/Plugins/VRCSDK3A.dll を入れてから、ワールドを組み立て直してください。", MessageType.Error);
            if (GUILayout.Button("VRCSDK3A.dll を追加…") && MmdWorldLibrary.InstallAvatarSdkDll())
                Show("VRCSDK3A.dll を追加しました。スクリプトの読み込みが終わったら、ワールドを組み立て直してください", MessageType.Info);
            EditorGUILayout.Space(8);
        }

        // ---- 曲 ----

        void DrawSongs(List<DanceSong> songs)
        {
            EditorGUILayout.LabelField($"曲（{songs.Count}）", EditorStyles.boldLabel);
            DrawAndroidSize(songs);
            DrawDropArea();
            DrawExport(songs);

            bool songChanged = false;
            for (int i = 0; i < songs.Count; i++)
            {
                var song = songs[i];
                if (song == null) continue;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        string title = EditorGUILayout.TextField(song.title);
                        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(song, "曲の題名"); song.title = title; EditorUtility.SetDirty(song); songChanged = true; }
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("▲", GUILayout.Width(24))) { MmdWorldLibrary.Move(song, -1); GUIUtility.ExitGUI(); }
                        using (new EditorGUI.DisabledScope(i == songs.Count - 1))
                            if (GUILayout.Button("▼", GUILayout.Width(24))) { MmdWorldLibrary.Move(song, 1); GUIUtility.ExitGUI(); }
                        if (GUILayout.Button("削除", GUILayout.Width(44)) &&
                            EditorUtility.DisplayDialog("曲を削除", $"「{song.DisplayTitle}」を削除しますか？\nSongs の下のこの曲のフォルダ（モーションと音声も含む）ごと削除されます。", "削除", "キャンセル"))
                        {
                            MmdWorldLibrary.RemoveSong(song);
                            Show("曲を削除しました。「ワールドを組み立て直す」でシーンに反映されます", MessageType.Info);
                            GUIUtility.ExitGUI();
                        }
                    }

                    EditorGUI.BeginChangeCheck();
                    var motion = (AnimationClip)EditorGUILayout.ObjectField("モーション", song.motion, typeof(AnimationClip), false);
                    var face = (AnimationClip)EditorGUILayout.ObjectField(new GUIContent("表情（別の .vmd）", "表情だけの .vmd が別になっているときに使います。モーションの表情をこれで上書きします"), song.face, typeof(AnimationClip), false);
                    // 複数人のモーションの 2人目以降。最後の空欄に入れると増え、空にすると減る
                    var parts = new List<AnimationClip>(song.parts ?? new List<AnimationClip>());
                    bool partsChanged = false;
                    for (int p = 0; p <= parts.Count; p++)
                    {
                        var current = p < parts.Count ? parts[p] : null;
                        var picked = (AnimationClip)EditorGUILayout.ObjectField(new GUIContent($"{p + 2}人目のパート", "複数人のモーションのときに使います。枠1 がモーション、枠2 がここの1つ目 …と順に踊ります。立ち位置は .vmd に入っている位置です"), current, typeof(AnimationClip), false);
                        if (picked == current) continue;
                        partsChanged = true;
                        if (p < parts.Count) parts[p] = picked; else parts.Add(picked);
                    }
                    // 複数人のモーションの立ち位置のずれ（パートが2つ以上のときだけ）。0 番目が1人目（モーション）
                    var offsets = new List<Vector3>(song.partOffsets ?? new List<Vector3>());
                    bool offsetsChanged = false;
                    if (parts.Count(c => c != null) > 0)
                    {
                        EditorGUILayout.LabelField(new GUIContent("立ち位置のずれ（m）", "配布物の立ち位置がきれいに合っていないときに調整します。右: 踊る人から見て右が +、前: 客席の方が +"), EditorStyles.miniBoldLabel);
                        int partCount = 1 + parts.Count(c => c != null);
                        for (int p = 0; p < partCount; p++)
                        {
                            var current = p < offsets.Count ? offsets[p] : Vector3.zero;
                            var v = EditorGUILayout.Vector2Field($"　{p + 1}人目（右・前）", new Vector2(current.x, current.z));
                            if (Mathf.Approximately(v.x, current.x) && Mathf.Approximately(v.y, current.z)) continue;
                            offsetsChanged = true;
                            while (offsets.Count <= p) offsets.Add(Vector3.zero);
                            offsets[p] = new Vector3(v.x, 0f, v.y);
                        }
                    }
                    var audio = (AudioClip)EditorGUILayout.ObjectField("音声", song.audio, typeof(AudioClip), false);
                    float offset;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        offset = EditorGUILayout.FloatField(new GUIContent("音のずれ（秒）", "音をモーションより何秒遅らせるか。音が早いときは + にします"), song.audioOffset);
                        using (new EditorGUI.DisabledScope(song.audio == null))
                            if (GUILayout.Button(new GUIContent("合わせる…", "音声の波形とモーションの動きを並べて見ながら、再生して合わせるウィンドウを開きます"), GUILayout.Width(72)))
                                AudioOffsetWindow.Open(song);
                    }
                    float step = EditorGUILayout.FloatField(new GUIContent("区切りの間隔（秒）", "シーク・範囲再生・途中からの参加の区切りです。細かいほどステーション用の Controller が増えます。区切りの時刻を直接指定するときは、曲のアセットの seekPoints に入れてください"), song.seekStep);
                    if (EditorGUI.EndChangeCheck())
                    {
                        // 題名・音のずれ・立ち位置は、数え直すもの（区切り・長さ・踊りか・アバターの表情）に関わらない
                        if (motion != song.motion || face != song.face || partsChanged || audio != song.audio || Mathf.Max(2f, step) != song.seekStep) MarkDirty();
                        Undo.RecordObject(song, "曲の設定");
                        song.motion = motion;
                        song.face = face;
                        if (partsChanged) song.parts = parts.Where(c => c != null).ToList();
                        if (offsetsChanged) song.partOffsets = offsets;
                        song.audio = audio;
                        song.audioOffset = offset;
                        song.seekStep = Mathf.Max(2f, step);
                        EditorUtility.SetDirty(song);
                        songChanged = true;
                    }

                    if (_view.isDance.TryGetValue(song, out bool dance) && !dance)
                        EditorGUILayout.HelpBox("このモーションは踊りではありません（表情だけ・カメラなど）。組み立てでは読み飛ばします。削除するか、踊りの曲の「表情」に入れてください", MessageType.Warning);
                    EditorGUILayout.LabelField($"区切り {(_view.segments.TryGetValue(song, out int segs) ? segs : MmdWorldLibrary.Segments(song).Count)} 個" + (song.seekPoints != null && song.seekPoints.Count > 0 ? "（時刻を直接指定）" : ""), EditorStyles.miniLabel);
                    var (m, a) = MmdWorldLibrary.Lengths(song);
                    string lengths = $"長さ: モーション {Format(m)}" + (song.audio != null ? $" / 音声 {Format(a)}" : " / 音声なし");
                    if (song.audio != null && Mathf.Abs(m - a - song.audioOffset) > 2f)
                        EditorGUILayout.HelpBox(lengths + "。長さが2秒以上違います。別の曲の音声か、音のずれの設定を確かめてください", MessageType.Warning);
                    else
                        EditorGUILayout.LabelField(lengths, EditorStyles.miniLabel);
                }
            }
            if (songChanged) SaveSoon();
        }

        /// <summary>
        /// 曲の音声の、Android（Quest・スマホ）での大きさの合計の目安を出す。曲数では止めず、ワールドの上限に近づいたら注意、超えたら警告にする（決定 2026-10-14）。
        /// </summary>
        void DrawAndroidSize(List<DanceSong> songs)
        {
            float mb = _view.androidMB;
            string text = $"曲の音声の合計（Quest・スマホでの目安）: {mb:F0} MB。Android のワールドは全体で {MmdWorldLibrary.AndroidWorldLimitMB:F0} MB まで（ステージ・アバター・モーションも含む）。" +
                          "正確な大きさは、Android に切り替えて BuildOnly で測れます。";
            if (mb >= MmdWorldLibrary.AndroidWorldLimitMB)
                EditorGUILayout.HelpBox(text + "\n音声だけで上限を超えています。このままでは Quest・スマホ向けにアップロードできません。曲を減らすか、音声の品質を下げてください。", MessageType.Error);
            else if (mb >= MmdWorldLibrary.AndroidAudioWarnMB)
                EditorGUILayout.HelpBox(text + "\n上限に近づいています。", MessageType.Warning);
            else
                EditorGUILayout.LabelField(text, EditorStyles.wordWrappedMiniLabel);
        }

        // フォルダから見つけた曲の候補（「フォルダから曲を探す」を押したときに作り、登録するかやめるまで出す）
        List<PlannedSong> _detected;
        List<bool> _detectedPicked;
        List<string> _detectedSkipped;

        /// <summary>探すフォルダを変えて（null なら今のまま）、「フォルダから曲を探す」を押したところにする（DevCommands から）。</summary>
        public void ShowDetected(string folder)
        {
            var settings = MmdWorldSettings.LoadOrCreate();
            if (!string.IsNullOrEmpty(folder)) { settings.autoAddFolder = folder; Save(settings); }
            _detected = MmdWorldLibrary.DetectSongs(settings, out _detectedSkipped);
            _detectedPicked = _detected.Select(_ => true).ToList();
            // 一覧はウィンドウの一番下（「ワールド」の中）にあるので、大きくして下まで送る
            position = new Rect(position.x, 80, Mathf.Max(position.width, 720), 1000);
            _scroll = new Vector2(0, 100000);
            Repaint();
        }

        /// <summary>
        /// フォルダの .vmd から曲を作る: 探すフォルダ、「フォルダから曲を探す」（登録する前に、どう登録するかの一覧を見せる）、組み立てのときに自動で作るか（初期は切る）。
        /// </summary>
        void DrawDetect(MmdWorldSettings settings)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("フォルダの .vmd から曲を作る", EditorStyles.miniBoldLabel);
            EditorGUI.BeginChangeCheck();
            string folder = EditorGUILayout.TextField(new GUIContent("探すフォルダ", "このフォルダの下だけを探します（Assets/ から始まるパス）"), settings.autoAddFolder);
            bool autoAdd = EditorGUILayout.Toggle(new GUIContent("組み立てのときに自動で作る", "組み立てのとき、探すフォルダの、まだ曲になっていない .vmd から曲を作ります（下の「フォルダから曲を探す」と同じ決め方）。オフにすると、自分で追加した曲だけになります"), settings.autoAddSongs);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(settings, "ワールドの設定");
                settings.autoAddFolder = folder;
                settings.autoAddSongs = autoAdd;
                Save(settings);
                _detected = null;
            }
            if (GUILayout.Button(new GUIContent("フォルダから曲を探す", "探すフォルダの、まだ曲になっていない .vmd から作れる曲を一覧にします。登録する曲は一覧から選べます")))
            {
                _detected = MmdWorldLibrary.DetectSongs(settings, out _detectedSkipped);
                _detectedPicked = _detected.Select(_ => true).ToList();
            }
            if (_detected == null) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (_detected.Count == 0) EditorGUILayout.LabelField("まだ曲になっていない踊りの .vmd はありませんでした", EditorStyles.wordWrappedMiniLabel);
                for (int i = 0; i < _detected.Count; i++)
                {
                    var d = _detected[i];
                    _detectedPicked[i] = EditorGUILayout.ToggleLeft(d.title + (d.parts.Count > 0 ? $"（{d.parts.Count + 1}人）" : ""), _detectedPicked[i], EditorStyles.boldLabel);
                    using (new EditorGUI.IndentLevelScope())
                    {
                        EditorGUILayout.LabelField("モーション", d.vmd, EditorStyles.miniLabel);
                        for (int p = 0; p < d.parts.Count; p++) EditorGUILayout.LabelField($"{p + 2}人目", d.parts[p], EditorStyles.miniLabel);
                        EditorGUILayout.LabelField("表情", string.IsNullOrEmpty(d.face) ? "なし" : d.face, EditorStyles.miniLabel);
                        EditorGUILayout.LabelField("音声", string.IsNullOrEmpty(d.audio) ? "なし（同じフォルダに音声がないか、2つ以上あります）" : d.audio, EditorStyles.miniLabel);
                    }
                }
                if (_detectedSkipped != null && _detectedSkipped.Count > 0)
                    EditorGUILayout.LabelField("曲にしないもの: " + string.Join("、", _detectedSkipped), EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!_detectedPicked.Any(x => x)))
                        if (GUILayout.Button($"選んだ {_detectedPicked.Count(x => x)} 曲を登録"))
                        {
                            var added = _detected.Where((_, k) => _detectedPicked[k]).Select(d => MmdWorldLibrary.CreateSongInPlace(d).DisplayTitle).ToList();
                            Show($"{added.Count} 曲を登録しました（{string.Join("、", added)}）。ファイルはその場所のまま使います。「ワールドを組み立て直す」でシーンに反映されます", MessageType.Info);
                            _detected = null;
                            GUIUtility.ExitGUI();
                        }
                    if (GUILayout.Button("閉じる")) _detected = null;
                }
            }
        }

        // アバターのプロジェクトから取り込む: 選んだプロジェクト・見つけたアバター・書き出し中の仕事
        string _avatarProject;
        List<AvatarImporter.Candidate> _avatarCandidates;
        static AvatarImporter.Job _avatarJob;

        /// <summary>PC のアバターのプロジェクトから、アバターをお手本・枠のアバターとして取り込む（AvatarImporter）。</summary>
        void DrawAvatarImport()
        {
            EditorGUILayout.LabelField("アバターのプロジェクトから取り込む", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("VRChat のアバター用に改変したプロジェクトから、アバターを取り込みます。Modular Avatar などは NDMF の手動ベイクで適用した完成形を取り込み、使っているファイルも一緒にコピーします（Assets/LocalOnly/Avatars の下。リポジトリには入りません）。" +
                                       "取り込みが終わるまで（数分）、そのプロジェクトを Unity で開かないでください", EditorStyles.wordWrappedMiniLabel);
            if (_avatarJob != null)
            {
                EditorGUILayout.HelpBox($"書き出し中…（{(int)(System.DateTime.Now - _avatarJob.started).TotalSeconds} 秒）{_avatarJob.candidate}", MessageType.Info);
                return;
            }
            var projects = _projects ??= AvatarImporter.Projects();
            using (new EditorGUILayout.HorizontalScope())
            {
                int index = Mathf.Max(0, projects.IndexOf(_avatarProject));
                if (projects.Count > 0)
                {
                    int picked = EditorGUILayout.Popup("プロジェクト", projects.Contains(_avatarProject) ? index : -1, projects.Select(p => Path.GetFileName(p.TrimEnd('\\', '/'))).ToArray());
                    if (picked >= 0 && picked < projects.Count && projects[picked] != _avatarProject) { _avatarProject = projects[picked]; _avatarCandidates = null; }
                }
                else EditorGUILayout.LabelField("プロジェクト", string.IsNullOrEmpty(_avatarProject) ? "（VCC に登録されたアバターのプロジェクトがありません）" : _avatarProject);
                if (GUILayout.Button("フォルダを選択…", GUILayout.Width(110)))
                {
                    string folder = EditorUtility.OpenFolderPanel("アバターのプロジェクト", _avatarProject ?? "", "");
                    if (!string.IsNullOrEmpty(folder)) { _avatarProject = folder; _avatarCandidates = null; }
                }
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_avatarProject)))
                if (GUILayout.Button("アバターを探す")) _avatarCandidates = AvatarImporter.FindAvatars(_avatarProject);
            if (_avatarCandidates == null) return;
            if (_avatarCandidates.Count == 0) EditorGUILayout.LabelField("アバター（VRC Avatar Descriptor が付いたもの）が見つかりませんでした", EditorStyles.wordWrappedMiniLabel);
            foreach (var c in _avatarCandidates)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent(string.IsNullOrEmpty(c.name) ? Path.GetFileNameWithoutExtension(c.file) : c.name, c.file), GUILayout.MinWidth(120));
                    EditorGUILayout.LabelField(c.file, EditorStyles.miniLabel, GUILayout.MinWidth(120));
                    if (GUILayout.Button("お手本に", GUILayout.Width(70))) StartAvatarImport(c, AvatarImporter.Role.Preview);
                    if (GUILayout.Button("枠のアバターに", GUILayout.Width(100))) StartAvatarImport(c, AvatarImporter.Role.SlotAvatar);
                }
        }

        void StartAvatarImport(AvatarImporter.Candidate candidate, AvatarImporter.Role role)
        {
            try
            {
                _avatarJob = AvatarImporter.Start(_avatarProject, candidate, role);
                EditorApplication.update += PollAvatarImport;
            }
            catch (System.Exception e)
            {
                Show("取り込めませんでした: " + e.Message, MessageType.Error);
            }
            GUIUtility.ExitGUI();
        }

        void PollAvatarImport()
        {
            Repaint();
            if (_avatarJob == null) { EditorApplication.update -= PollAvatarImport; return; }
            var result = AvatarImporter.Poll(_avatarJob);
            if (result == null) return;
            EditorApplication.update -= PollAvatarImport;
            var role = _avatarJob.role;
            _avatarJob = null;
            if (result.error != null)
            {
                Show("取り込めませんでした: " + result.error, MessageType.Error);
                return;
            }
            Show($"{result.prefab.name} を{(role == AvatarImporter.Role.Preview ? "お手本" : "枠のアバター")}に取り込みました（コピーしたファイル {result.copied}、ワールドに元からあったもの {result.skipped}" +
                 (result.packages.Count > 0 ? "、入れたパッケージ " + string.Join("、", result.packages) : "") + "）。" +
                 (result.messages.Count > 0 ? "\n" + string.Join("\n", result.messages) : "") + "\n「ワールドを組み立て直す」でシーンに反映されます", MessageType.Info);
        }

        /// <summary>曲の一覧の書き出し・読み込み（JSON は設定だけ、.unitypackage は素材ごと）。</summary>
        void DrawExport(List<DanceSong> songs)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(songs.Count == 0))
                {
                    if (GUILayout.Button(new GUIContent("JSON に書き出す", "題名・モーション・音声・音のずれ・立ち位置のずれなどを書き出します。素材はパスと GUID で指すだけで、中身は含みません")))
                    {
                        string path = EditorUtility.SaveFilePanel("曲の一覧を書き出す", "", "mmd-world-songs.json", "json");
                        if (!string.IsNullOrEmpty(path))
                        {
                            SaveNow();
                            MmdWorldExport.ExportJson(path);
                            Show($"{songs.Count} 曲を書き出しました: {path}", MessageType.Info);
                        }
                        GUIUtility.ExitGUI();
                    }
                    if (GUILayout.Button(new GUIContent("素材ごと書き出す", "曲の設定とモーション・音声を .unitypackage にまとめます。別のプロジェクトで Import すると曲がそのまま入ります（スクリプトは含みません）")))
                    {
                        string path = EditorUtility.SaveFilePanel("曲を素材ごと書き出す", "", "mmd-world-songs.unitypackage", "unitypackage");
                        if (!string.IsNullOrEmpty(path))
                        {
                            SaveNow();
                            var assets = MmdWorldExport.ExportPackage(path);
                            Show($"{songs.Count} 曲（{assets.Count} ファイル）を書き出しました: {path}", MessageType.Info);
                        }
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button(new GUIContent("JSON から読み込む", "書き出した JSON の設定を戻します。同じモーションの曲は書き戻し、なければ JSON が指す素材で曲を作ります")))
                {
                    string path = EditorUtility.OpenFilePanel("曲の一覧を読み込む", "", "json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        var r = MmdWorldExport.ImportJson(path);
                        Show($"読み込みました: 追加した曲 {r.added}、書き戻した曲 {r.updated}" +
                             (r.missing.Count > 0 ? $"\n見つからなかった素材 {r.missing.Count} 件:\n" + string.Join("\n", r.missing.Take(10)) : ""),
                             r.missing.Count > 0 ? MessageType.Warning : MessageType.Info);
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }

        void DrawDropArea()
        {
            var rect = GUILayoutUtility.GetRect(0, 56, GUILayout.ExpandWidth(true));
            GUI.Box(rect, ".vmd と音声（wav / mp3 / ogg）をここにドロップしてください（配布物をまとめてドロップできます）\n踊りの .vmd ごとに曲を追加します。表情だけの .vmd は踊りに重ね、カメラの .vmd は読み飛ばします。音声が1つなら全部の曲に付けます", EditorStyles.helpBox);
            var e = Event.current;
            if (!rect.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform)) return;

            var paths = DragAndDrop.paths.Select(ToFullPath).ToList();
            bool any = paths.Any(MmdWorldLibrary.IsVmdFile);
            DragAndDrop.visualMode = any ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            if (e.type == EventType.DragPerform && any)
            {
                DragAndDrop.AcceptDrag();
                AddDropped(paths);
                e.Use();
            }
        }

        void AddDropped(List<string> paths)
        {
            var added = new List<string>();
            try
            {
                var plan = PlanDropped(paths, MmdWorldLibrary.Classify);
                foreach (var song in plan.Songs)
                    added.Add(MmdWorldLibrary.AddSong(song.vmd, song.audio, song.title, song.face, song.parts).DisplayTitle + (song.parts.Count > 0 ? $"（{song.parts.Count + 1}人）" : ""));
                string message = $"{added.Count} 曲を追加しました（{string.Join("、", added)}）。";
                if (plan.Skipped.Count > 0) message += $"\n曲にしなかったもの: {string.Join("、", plan.Skipped)}。";
                Show(message + "\n「ワールドを組み立て直す」でシーンに反映されます", added.Count > 0 ? MessageType.Info : MessageType.Warning);
            }
            catch (System.Exception ex)
            {
                Show("追加できませんでした: " + ex.Message, MessageType.Error);
            }
        }

        public sealed class PlannedSong
        {
            public string title;
            /// <summary>1人目（センター）のパート</summary>
            public string vmd;
            /// <summary>2人目以降のパート</summary>
            public List<string> parts = new List<string>();
            public string audio;
            public string face;
        }

        public sealed class DropPlan
        {
            public readonly List<PlannedSong> Songs = new List<PlannedSong>();
            /// <summary>曲にしなかったファイルと理由（カメラ・キー無し・組む相手の無い表情）</summary>
            public readonly List<string> Skipped = new List<string>();
        }

        /// <summary>
        /// ドロップされたファイルから、足す曲を決める。MMD の配布物をまとめて落としてもよいように:
        /// - 踊りの .vmd は、名前の末尾（_center・_left・_right・_1・_A・左・右 など）だけが違うものを、複数人のモーションの1曲にまとめる（センターが1人目）。
        ///   それ以外は .vmd ごとに1曲
        /// - 表情だけの .vmd は踊りに重ねる（1つなら全部に、複数なら名前が近いものに）。カメラ・キー無しは飛ばす
        /// - 音声は、1つなら全部の曲に、複数なら拡張子を除いた名前（パートの末尾を除いたもの）が同じものに付ける
        /// </summary>
        public static DropPlan PlanDropped(IEnumerable<string> paths, System.Func<string, MmdWorldLibrary.VmdKind> classify)
        {
            var plan = new DropPlan();
            var list = paths.ToList();
            var audios = list.Where(MmdWorldLibrary.IsAudioFile).ToList();
            var dances = new List<string>();
            var faces = new List<string>();
            foreach (var vmd in list.Where(MmdWorldLibrary.IsVmdFile))
            {
                var kind = classify(vmd);
                if (kind == MmdWorldLibrary.VmdKind.Dance) dances.Add(vmd);
                else if (kind == MmdWorldLibrary.VmdKind.Face) faces.Add(vmd);
                else plan.Skipped.Add($"{Path.GetFileName(vmd)}（{MmdWorldLibrary.KindName(kind)}）");
            }
            string Name(string p) => Path.GetFileNameWithoutExtension(p);
            // 名前の末尾のパートを除いた名前ごとにまとめる。並び順はセンター → 左 → 右 → そのほか（名前順）
            foreach (var group in dances.GroupBy(d => PartBase(Name(d))))
            {
                var members = group.OrderBy(d => PartOrder(Name(d))).ThenBy(Name).ToList();
                // まとめたときの題名は、末尾を除いた名前。1人ならファイル名のまま
                string title = members.Count > 1 ? group.Key : Name(members[0]);
                string audio = audios.Count == 1 ? audios[0]
                    : audios.FirstOrDefault(a => Name(a) == Name(members[0]) || Name(a) == group.Key);
                string face = faces.Count == 1 ? faces[0] : faces.OrderByDescending(f => CommonPrefix(Name(f), Name(members[0]))).FirstOrDefault();
                plan.Songs.Add(new PlannedSong { title = title, vmd = members[0], parts = members.Skip(1).ToList(), audio = audio, face = face });
            }
            if (dances.Count == 0)
                foreach (var face in faces) plan.Skipped.Add($"{Path.GetFileName(face)}（表情だけのモーションです。踊りの .vmd と一緒にドロップしてください）");
            return plan;
        }

        // 英数字の末尾（_center・-L・ 2 など）は区切り文字があるときだけ、日本語の末尾（センター・左・2人目 など）は区切り文字が無くてもパートとみなす
        static readonly System.Text.RegularExpressions.Regex PartSuffix = new System.Text.RegularExpressions.Regex(
            @"(?:[_\-\s]+(center|centre|left|right|[lrc]|\d{1,2}|[a-f])|[_\-\s]*(センター|中央|左|右|[0-9０-９]人目))$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static string PartToken(string name)
        {
            var m = PartSuffix.Match(name);
            if (!m.Success) return null;
            return (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToLowerInvariant();
        }

        /// <summary>名前から、末尾のパート（_center・_left・_1・左 など）を除いたもの。末尾がパートでなければそのまま。</summary>
        public static string PartBase(string name)
        {
            var m = PartSuffix.Match(name);
            string rest = m.Success ? name.Substring(0, m.Index) : name;
            return rest.Length > 0 ? rest : name;
        }

        /// <summary>パートの並び: センター・中央・1 → 左・2 → 右・3 → そのほか。</summary>
        static int PartOrder(string name)
        {
            string p = PartToken(name);
            if (p == null) return 0;
            if (p == "center" || p == "centre" || p == "c" || p == "センター" || p == "中央" || p == "1" || p == "01" || p == "a" || p == "1人目" || p == "１人目") return 0;
            if (p == "left" || p == "l" || p == "左" || p == "2" || p == "02" || p == "b" || p == "2人目" || p == "２人目") return 1;
            if (p == "right" || p == "r" || p == "右" || p == "3" || p == "03" || p == "3人目" || p == "３人目") return 2;
            return 3;
        }

        static int CommonPrefix(string a, string b)
        {
            int n = 0;
            while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
            return n;
        }

        static string ToFullPath(string path) => Path.IsPathRooted(path) ? path : Path.GetFullPath(path);

        // ---- お手本 ----

        void DrawDancers(MmdWorldSettings settings, List<DanceSong> songs)
        {
            EditorGUILayout.LabelField("お手本のアバター", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("舞台の奥で曲に合わせて踊るモデル（Humanoid の FBX や prefab）です。空のときは付属の人形が踊ります。\n" +
                "購入したアバターをワールドに入れて公開すると、多くの規約で再配布にあたります。公開するワールドでは、規約で許されたものだけを使ってください。", MessageType.None);

            for (int i = 0; i < settings.previewDancers.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var model = (GameObject)EditorGUILayout.ObjectField(settings.previewDancers[i], typeof(GameObject), false);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(settings, "お手本"); settings.previewDancers[i] = model; Save(settings); }
                    if (GUILayout.Button("外す", GUILayout.Width(44))) { Undo.RecordObject(settings, "お手本"); settings.previewDancers.RemoveAt(i); Save(settings); GUIUtility.ExitGUI(); }
                }
                if (settings.previewDancers[i] != null) DrawAvatarCheck(CheckAvatar(settings.previewDancers[i]));
            }
            if (GUILayout.Button("＋ お手本を追加")) { Undo.RecordObject(settings, "お手本"); settings.previewDancers.Add(null); Save(settings); }
        }

        // ---- 枠で踊らせるアバター ----

        void DrawSlotAvatars(MmdWorldSettings settings, List<DanceSong> songs)
        {
            EditorGUILayout.LabelField("枠で踊らせるアバター（ワールドに入れる）", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("ワールドに入れておき、人と同じ枠で踊らせるアバターです。どの枠で踊らせるかは、ワールドの中でパネル（タブレット）の左の一覧からアバターを選び、枠を押して決めます（人が入っている枠には出ません）。\n" +
                "VRChat のアバターの prefab もそのまま使えます（Avatar Descriptor などワールドで使えない部品は組み立てのときに外し、揺れものは残します）。シェーダーが lilToon ならワールドのプロジェクトにも lilToon を入れてください。\n" +
                "ワールドを公開すると、入れたアバターのデータも来た人に配られます。購入したアバターの多くは規約でこれを禁じているので、公開するワールドでは規約で許されたものだけを使ってください。", MessageType.None);

            for (int i = 0; i < settings.slotAvatars.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var model = (GameObject)EditorGUILayout.ObjectField(settings.slotAvatars[i], typeof(GameObject), false);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(settings, "枠のアバター"); settings.slotAvatars[i] = model; Save(settings); }
                    if (GUILayout.Button("外す", GUILayout.Width(44))) { Undo.RecordObject(settings, "枠のアバター"); settings.slotAvatars.RemoveAt(i); Save(settings); GUIUtility.ExitGUI(); }
                }
                if (settings.slotAvatars[i] != null) DrawAvatarCheck(CheckAvatar(settings.slotAvatars[i]));
            }
            if (GUILayout.Button("＋ 枠で踊らせるアバターを追加")) { Undo.RecordObject(settings, "枠のアバター"); settings.slotAvatars.Add(null); Save(settings); }
        }

        static void DrawAvatarCheck(MmdWorldLibrary.AvatarCheck check)
        {
            if (!check.IsHumanoid)
            {
                EditorGUILayout.HelpBox("Humanoid ではありません。モデルの Rig を Humanoid にしてください（このままでは置かれません）", MessageType.Error);
                return;
            }
            string face = !check.HasFaceMesh ? "表情のメッシュ（Body）がないため、表情は動きません"
                : $"表情 {check.MorphsFound}/{check.MorphsWanted}" + (check.Missing.Count > 0 ? $"（足りないもの: {string.Join("、", check.Missing.Take(8))}{(check.Missing.Count > 8 ? " ほか" : "")}）" : "");
            if (check.IsLocalOnly) face += "\nAssets/LocalOnly/ のモデルです。リポジトリに入らないため、ほかの人の手元ではシーンから抜けます";
            EditorGUILayout.HelpBox(face, check.HasFaceMesh && check.MorphsFound == check.MorphsWanted ? MessageType.Info : MessageType.Warning);
        }

        // ---- 着替えの台 ----

        void DrawPedestals(MmdWorldSettings settings)
        {
            EditorGUILayout.LabelField("着替えの台（アバター ID）", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("VRChat にアップロード済みで、公開（Public）のアバターの ID（avtr_...）です。触るとそのアバターに着替えられる台が置かれます。", MessageType.None);
            for (int i = 0; i < settings.pedestalAvatarIds.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    string id = EditorGUILayout.TextField(settings.pedestalAvatarIds[i]);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(settings, "着替えの台"); settings.pedestalAvatarIds[i] = id.Trim(); Save(settings); }
                    if (GUILayout.Button("外す", GUILayout.Width(44))) { Undo.RecordObject(settings, "着替えの台"); settings.pedestalAvatarIds.RemoveAt(i); Save(settings); GUIUtility.ExitGUI(); }
                }
                string current = settings.pedestalAvatarIds[i];
                if (!string.IsNullOrEmpty(current) && !MmdWorldLibrary.IsValidAvatarId(current))
                    EditorGUILayout.HelpBox("ID の形式が正しくありません（avtr_ と36文字の英数字・ハイフン）", MessageType.Warning);
            }
            if (GUILayout.Button("＋ 着替えの台を追加")) { Undo.RecordObject(settings, "着替えの台"); settings.pedestalAvatarIds.Add(""); Save(settings); }
        }

        // ---- ワールド ----

        void DrawWorld(MmdWorldSettings settings)
        {
            EditorGUILayout.LabelField("ワールド", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            int slots = EditorGUILayout.IntSlider("踊る人の枠", settings.slotCount, 1, 16);
            float countdown = EditorGUILayout.Slider("カウントダウン（秒）", settings.countdownSeconds, 0f, 10f);
            bool headFollows = EditorGUILayout.Toggle(new GUIContent("VR で頭も踊りに合わせる", "オンにすると、頭も振り付けどおりに動きます（今は視点も一緒に揺れます）。オフにすると、頭（視点）はヘッドセットのまま、体だけ踊ります"), settings.vrHeadFollowsDance);
            bool faceOverFx = EditorGUILayout.Toggle(new GUIContent("表情を FX より優先する", "踊っている間、アバターの FX レイヤーを止めて、MMD の表情を出します（FX が表情を上書きするアバターでも表情が動きます）。FX にある服の切り替えなども、踊っている間は止まります。（ワールドからは戻せません。ほかの人の手元では、降りたあとも FX が止まったままになり、ジェスチャーの表情や服の切り替えが見えなくなります。着替え直すまで戻りません）"), settings.faceOverFx);
            bool drive = EditorGUILayout.Toggle(new GUIContent("踊りながら動ける", "踊っている間も、スティック・WASD で自分の枠ごと動けます。動いた分は全員に同期され、VR の視点も一緒に動きます。止めると枠に戻ります"), settings.driveWhileDancing);
            float driveSpeed = settings.driveSpeed, driveRadius = settings.driveRadius;
            using (new EditorGUI.DisabledScope(!drive))
            {
                driveSpeed = EditorGUILayout.Slider("　動く速さ（m/秒）", settings.driveSpeed, 0.2f, 4f);
                driveRadius = EditorGUILayout.Slider("　枠から離れられる距離（m）", settings.driveRadius, 0.5f, 10f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(settings, "ワールドの設定");
                settings.slotCount = slots;
                settings.countdownSeconds = countdown;
                settings.vrHeadFollowsDance = headFollows;
                settings.faceOverFx = faceOverFx;
                settings.driveWhileDancing = drive;
                settings.driveSpeed = driveSpeed;
                settings.driveRadius = driveRadius;
                Save(settings);
            }
            DrawDetect(settings);
            int controllers = _view.controllers;
            EditorGUILayout.LabelField($"ステーション {slots * 2} 個（枠ごとに2つ）、ステーション用の Controller {controllers} 個（区切り × パート × その場 × 遅れを取り戻す版 {WorldBuilder.CatchUpVariants}）", EditorStyles.miniLabel);

            EditorGUILayout.Space(6);
            if (GUILayout.Button("ワールドを組み立て直す", GUILayout.Height(32)))
            {
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                SaveNow();
                WorldBuilder.Build();
                Show("組み立て直しました: " + WorldBuilder.ScenePath, MessageType.Info);
                GUIUtility.ExitGUI();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Play で確認")) { SaveNow(); PlayModeCheck.Begin(false); }
                if (GUILayout.Button("VRChat で試す（Build & Test）")) { SaveNow(); DevCommands.BuildAndTest(false); }
            }
        }

        void Save(MmdWorldSettings settings)
        {
            EditorUtility.SetDirty(settings);
            SaveSoon();
        }

        void Show(string message, MessageType type)
        {
            _message = message;
            _messageType = type;
            Repaint();
        }

        static string Format(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
    }
}
