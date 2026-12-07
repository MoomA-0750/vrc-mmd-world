using System.Collections.Generic;
using System.IO;
using System.Linq;
using MmdWorld.L10n;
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

        [MenuItem("MMD World/Manager", priority = 0)]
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
                EditorGUILayout.HelpBox(L.N("manager.legacy", legacy.Count, legacy.Count, MmdWorldVersion.PackageRoot, string.Join("\n", legacy.Take(8)) + (legacy.Count > 8 ? "\n…" : "")), MessageType.Error);
                if (GUILayout.Button(L.T("manager.delete_legacy")))
                {
                    int deleted = MmdWorldVersion.DeleteLegacyFiles();
                    Show(L.N("manager.deleted_files", deleted, deleted), MessageType.Info);
                    MarkDirty();
                }
            }
            var stale = _view.stale;
            if (stale.Count > 0)
            {
                EditorGUILayout.HelpBox(L.N("manager.stale", stale.Count, stale.Count, MmdWorldVersion.Version, string.Join("\n", stale.Take(8)) + (stale.Count > 8 ? "\n…" : "")), MessageType.Warning);
                if (GUILayout.Button(L.T("manager.delete_stale")))
                {
                    int deleted = MmdWorldVersion.DeleteStaleFiles();
                    Show(L.N("manager.deleted_files", deleted, deleted), MessageType.Info);
                }
            }
            if (MmdWorldVersion.NeedsRebuild(settings))
            {
                EditorGUILayout.HelpBox(L.T("manager.needs_rebuild", settings.builtFrameworkVersion, MmdWorldVersion.Version, WorldBuilder.GeneratedRootName), MessageType.Warning);
                if (GUILayout.Button(L.T("manager.rebuild")) && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    SaveNow();
                    WorldBuilder.Build();
                    Show(L.T("manager.rebuilt_version", MmdWorldVersion.Version), MessageType.Info);
                }
            }
        }

        /// <summary>VR で踊りを体に乗せる部品が無ければ、目立つように出して、入れるボタンを置く。</summary>
        void DrawTrackingControl()
        {
            _hasTrackingControl ??= MmdWorldLibrary.HasTrackingControl();
            if (_hasTrackingControl.Value) return;
            EditorGUILayout.HelpBox(L.T("manager.no_vr_component"), MessageType.Error);
            if (GUILayout.Button(L.T("manager.add_dll")) && MmdWorldLibrary.InstallAvatarSdkDll())
                Show(L.T("manager.dll_added"), MessageType.Info);
            EditorGUILayout.Space(8);
        }

        // ---- 曲 ----

        void DrawSongs(List<DanceSong> songs)
        {
            EditorGUILayout.LabelField(L.T("manager.songs_header", songs.Count), EditorStyles.boldLabel);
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
                        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(song, L.T("undo.song_title")); song.title = title; EditorUtility.SetDirty(song); songChanged = true; }
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("▲", GUILayout.Width(24))) { MmdWorldLibrary.Move(song, -1); GUIUtility.ExitGUI(); }
                        using (new EditorGUI.DisabledScope(i == songs.Count - 1))
                            if (GUILayout.Button("▼", GUILayout.Width(24))) { MmdWorldLibrary.Move(song, 1); GUIUtility.ExitGUI(); }
                        if (GUILayout.Button(L.T("common.delete"), GUILayout.Width(52)) &&
                            EditorUtility.DisplayDialog(L.T("manager.delete_song_title"), L.T("manager.delete_song_message", song.DisplayTitle), L.T("common.delete"), L.T("common.cancel")))
                        {
                            MmdWorldLibrary.RemoveSong(song);
                            Show(L.T("manager.song_deleted"), MessageType.Info);
                            GUIUtility.ExitGUI();
                        }
                    }

                    EditorGUI.BeginChangeCheck();
                    var motion = (AnimationClip)EditorGUILayout.ObjectField(L.T("manager.motion"), song.motion, typeof(AnimationClip), false);
                    var face = (AnimationClip)EditorGUILayout.ObjectField(L.Content("manager.face_separate"), song.face, typeof(AnimationClip), false);
                    // 複数人のモーションの 2人目以降。最後の空欄に入れると増え、空にすると減る
                    var parts = new List<AnimationClip>(song.parts ?? new List<AnimationClip>());
                    bool partsChanged = false;
                    for (int p = 0; p <= parts.Count; p++)
                    {
                        var current = p < parts.Count ? parts[p] : null;
                        var picked = (AnimationClip)EditorGUILayout.ObjectField(new GUIContent(L.T("manager.part", p + 2), L.T("manager.part.tooltip")), current, typeof(AnimationClip), false);
                        if (picked == current) continue;
                        partsChanged = true;
                        if (p < parts.Count) parts[p] = picked; else parts.Add(picked);
                    }
                    // 複数人のモーションの立ち位置のずれ（パートが2つ以上のときだけ）。0 番目が1人目（モーション）
                    var offsets = new List<Vector3>(song.partOffsets ?? new List<Vector3>());
                    bool offsetsChanged = false;
                    if (parts.Count(c => c != null) > 0)
                    {
                        EditorGUILayout.LabelField(L.Content("manager.part_offsets"), EditorStyles.miniBoldLabel);
                        int partCount = 1 + parts.Count(c => c != null);
                        for (int p = 0; p < partCount; p++)
                        {
                            var current = p < offsets.Count ? offsets[p] : Vector3.zero;
                            var v = EditorGUILayout.Vector2Field(L.T("manager.part_offset_row", p + 1), new Vector2(current.x, current.z));
                            if (Mathf.Approximately(v.x, current.x) && Mathf.Approximately(v.y, current.z)) continue;
                            offsetsChanged = true;
                            while (offsets.Count <= p) offsets.Add(Vector3.zero);
                            offsets[p] = new Vector3(v.x, 0f, v.y);
                        }
                    }
                    var audio = (AudioClip)EditorGUILayout.ObjectField(L.T("manager.audio"), song.audio, typeof(AudioClip), false);
                    float offset;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        offset = EditorGUILayout.FloatField(L.Content("manager.audio_offset"), song.audioOffset);
                        using (new EditorGUI.DisabledScope(song.audio == null))
                            if (GUILayout.Button(L.Content("manager.align"), GUILayout.Width(72)))
                                AudioOffsetWindow.Open(song);
                    }
                    float step = EditorGUILayout.FloatField(L.Content("manager.seek_step"), song.seekStep);
                    if (EditorGUI.EndChangeCheck())
                    {
                        // 題名・音のずれ・立ち位置は、数え直すもの（区切り・長さ・踊りか・アバターの表情）に関わらない
                        if (motion != song.motion || face != song.face || partsChanged || audio != song.audio || Mathf.Max(2f, step) != song.seekStep) MarkDirty();
                        Undo.RecordObject(song, L.T("undo.song_settings"));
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
                        EditorGUILayout.HelpBox(L.T("manager.not_a_dance"), MessageType.Warning);
                    int sections = _view.segments.TryGetValue(song, out int segs) ? segs : MmdWorldLibrary.Segments(song).Count;
                    EditorGUILayout.LabelField(L.N("manager.sections", sections, sections) + (song.seekPoints != null && song.seekPoints.Count > 0 ? L.T("manager.sections_manual") : ""), EditorStyles.miniLabel);
                    var (m, a) = MmdWorldLibrary.Lengths(song);
                    string lengths = song.audio != null ? L.T("manager.length_both", Format(m), Format(a)) : L.T("manager.length_motion", Format(m));
                    if (song.audio != null && Mathf.Abs(m - a - song.audioOffset) > 2f)
                        EditorGUILayout.HelpBox(L.T("manager.length_mismatch", lengths), MessageType.Warning);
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
            string text = L.T("manager.android_size", mb.ToString("F0"), MmdWorldLibrary.AndroidWorldLimitMB.ToString("F0"));
            if (mb >= MmdWorldLibrary.AndroidWorldLimitMB)
                EditorGUILayout.HelpBox(text + "\n" + L.T("manager.android_over"), MessageType.Error);
            else if (mb >= MmdWorldLibrary.AndroidAudioWarnMB)
                EditorGUILayout.HelpBox(text + "\n" + L.T("manager.android_near"), MessageType.Warning);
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
            EditorGUILayout.LabelField(L.T("manager.detect_header"), EditorStyles.miniBoldLabel);
            EditorGUI.BeginChangeCheck();
            string folder = EditorGUILayout.TextField(L.Content("manager.detect_folder"), settings.autoAddFolder);
            bool autoAdd = EditorGUILayout.Toggle(L.Content("manager.auto_add"), settings.autoAddSongs);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(settings, L.T("undo.world_settings"));
                settings.autoAddFolder = folder;
                settings.autoAddSongs = autoAdd;
                Save(settings);
                _detected = null;
            }
            if (GUILayout.Button(L.Content("manager.detect")))
            {
                _detected = MmdWorldLibrary.DetectSongs(settings, out _detectedSkipped);
                _detectedPicked = _detected.Select(_ => true).ToList();
            }
            if (_detected == null) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (_detected.Count == 0) EditorGUILayout.LabelField(L.T("manager.detect_none"), EditorStyles.wordWrappedMiniLabel);
                for (int i = 0; i < _detected.Count; i++)
                {
                    var d = _detected[i];
                    _detectedPicked[i] = EditorGUILayout.ToggleLeft(d.title + (d.parts.Count > 0 ? L.T("manager.dancers", d.parts.Count + 1) : ""), _detectedPicked[i], EditorStyles.boldLabel);
                    using (new EditorGUI.IndentLevelScope())
                    {
                        EditorGUILayout.LabelField(L.T("manager.motion"), d.vmd, EditorStyles.miniLabel);
                        for (int p = 0; p < d.parts.Count; p++) EditorGUILayout.LabelField(L.T("manager.dancer_n", p + 2), d.parts[p], EditorStyles.miniLabel);
                        EditorGUILayout.LabelField(L.T("manager.face"), string.IsNullOrEmpty(d.face) ? L.T("common.none") : d.face, EditorStyles.miniLabel);
                        EditorGUILayout.LabelField(L.T("manager.audio"), string.IsNullOrEmpty(d.audio) ? L.T("manager.audio_not_found") : d.audio, EditorStyles.miniLabel);
                    }
                }
                if (_detectedSkipped != null && _detectedSkipped.Count > 0)
                    EditorGUILayout.LabelField(L.T("manager.detect_skipped", L.Join(_detectedSkipped)), EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!_detectedPicked.Any(x => x)))
                        if (GUILayout.Button(L.N("manager.register", _detectedPicked.Count(x => x), _detectedPicked.Count(x => x))))
                        {
                            var added = _detected.Where((_, k) => _detectedPicked[k]).Select(d => MmdWorldLibrary.CreateSongInPlace(d).DisplayTitle).ToList();
                            Show(L.N("manager.registered", added.Count, added.Count, L.Join(added)), MessageType.Info);
                            _detected = null;
                            GUIUtility.ExitGUI();
                        }
                    if (GUILayout.Button(L.T("common.close"))) _detected = null;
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
            EditorGUILayout.LabelField(L.T("manager.import_header"), EditorStyles.boldLabel);
            EditorGUILayout.LabelField(L.T("manager.import_description"), EditorStyles.wordWrappedMiniLabel);
            if (_avatarJob != null)
            {
                EditorGUILayout.HelpBox(L.T("manager.exporting", (int)(System.DateTime.Now - _avatarJob.started).TotalSeconds, _avatarJob.candidate), MessageType.Info);
                return;
            }
            var projects = _projects ??= AvatarImporter.Projects();
            using (new EditorGUILayout.HorizontalScope())
            {
                int index = Mathf.Max(0, projects.IndexOf(_avatarProject));
                if (projects.Count > 0)
                {
                    int picked = EditorGUILayout.Popup(L.T("manager.project"), projects.Contains(_avatarProject) ? index : -1, projects.Select(p => Path.GetFileName(p.TrimEnd('\\', '/'))).ToArray());
                    if (picked >= 0 && picked < projects.Count && projects[picked] != _avatarProject) { _avatarProject = projects[picked]; _avatarCandidates = null; }
                }
                else EditorGUILayout.LabelField(L.T("manager.project"), string.IsNullOrEmpty(_avatarProject) ? L.T("manager.no_projects") : _avatarProject);
                if (GUILayout.Button(L.T("manager.choose_folder"), GUILayout.Width(110)))
                {
                    string folder = EditorUtility.OpenFolderPanel(L.T("manager.avatar_project_title"), _avatarProject ?? "", "");
                    if (!string.IsNullOrEmpty(folder)) { _avatarProject = folder; _avatarCandidates = null; }
                }
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_avatarProject)))
                if (GUILayout.Button(L.T("manager.find_avatars"))) _avatarCandidates = AvatarImporter.FindAvatars(_avatarProject);
            if (_avatarCandidates == null) return;
            if (_avatarCandidates.Count == 0) EditorGUILayout.LabelField(L.T("manager.no_avatars_found"), EditorStyles.wordWrappedMiniLabel);
            foreach (var c in _avatarCandidates)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent(string.IsNullOrEmpty(c.name) ? Path.GetFileNameWithoutExtension(c.file) : c.name, c.file), GUILayout.MinWidth(120));
                    EditorGUILayout.LabelField(c.file, EditorStyles.miniLabel, GUILayout.MinWidth(120));
                    if (GUILayout.Button(L.T("manager.as_demo"), GUILayout.Width(70))) StartAvatarImport(c, AvatarImporter.Role.Preview);
                    if (GUILayout.Button(L.T("manager.as_slot"), GUILayout.Width(110))) StartAvatarImport(c, AvatarImporter.Role.SlotAvatar);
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
                Show(L.T("manager.import_failed", e.Message), MessageType.Error);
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
                Show(L.T("manager.import_failed", result.error), MessageType.Error);
                return;
            }
            Show(L.T(role == AvatarImporter.Role.Preview ? "manager.imported_demo" : "manager.imported_slot", result.prefab.name, result.copied, result.skipped) +
                 (result.packages.Count > 0 ? "\n" + L.T("manager.imported_packages", L.Join(result.packages)) : "") +
                 (result.messages.Count > 0 ? "\n" + string.Join("\n", result.messages) : "") + "\n" + L.T("manager.apply_hint"), MessageType.Info);
        }

        /// <summary>曲の一覧の書き出し・読み込み（JSON は設定だけ、.unitypackage は素材ごと）。</summary>
        void DrawExport(List<DanceSong> songs)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(songs.Count == 0))
                {
                    if (GUILayout.Button(L.Content("manager.export_json")))
                    {
                        string path = EditorUtility.SaveFilePanel(L.T("manager.export_json_title"), "", "mmd-world-songs.json", "json");
                        if (!string.IsNullOrEmpty(path))
                        {
                            SaveNow();
                            MmdWorldExport.ExportJson(path);
                            Show(L.N("manager.exported_json", songs.Count, songs.Count, path), MessageType.Info);
                        }
                        GUIUtility.ExitGUI();
                    }
                    if (GUILayout.Button(L.Content("manager.export_package")))
                    {
                        string path = EditorUtility.SaveFilePanel(L.T("manager.export_package_title"), "", "mmd-world-songs.unitypackage", "unitypackage");
                        if (!string.IsNullOrEmpty(path))
                        {
                            SaveNow();
                            var assets = MmdWorldExport.ExportPackage(path);
                            Show(L.N("manager.exported_package", songs.Count, songs.Count, assets.Count, path), MessageType.Info);
                        }
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button(L.Content("manager.import_json")))
                {
                    string path = EditorUtility.OpenFilePanel(L.T("manager.import_json_title"), "", "json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        var r = MmdWorldExport.ImportJson(path);
                        Show(L.T("manager.imported_json", r.added, r.updated) +
                             (r.missing.Count > 0 ? "\n" + L.T("manager.imported_missing", r.missing.Count) + "\n" + string.Join("\n", r.missing.Take(10)) : ""),
                             r.missing.Count > 0 ? MessageType.Warning : MessageType.Info);
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }

        void DrawDropArea()
        {
            var rect = GUILayoutUtility.GetRect(0, 56, GUILayout.ExpandWidth(true));
            GUI.Box(rect, L.T("manager.drop_area"), new GUIStyle(EditorStyles.helpBox) { wordWrap = true });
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
                    added.Add(MmdWorldLibrary.AddSong(song.vmd, song.audio, song.title, song.face, song.parts).DisplayTitle + (song.parts.Count > 0 ? L.T("manager.dancers", song.parts.Count + 1) : ""));
                string message = L.N("manager.added", added.Count, added.Count, L.Join(added));
                if (plan.Skipped.Count > 0) message += "\n" + L.T("manager.add_skipped", L.Join(plan.Skipped));
                Show(message + "\n" + L.T("manager.apply_hint"), added.Count > 0 ? MessageType.Info : MessageType.Warning);
            }
            catch (System.Exception ex)
            {
                Show(L.T("manager.add_failed", ex.Message), MessageType.Error);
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
                else plan.Skipped.Add(L.T("manager.skipped_kind", Path.GetFileName(vmd), MmdWorldLibrary.KindName(kind)));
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
                foreach (var face in faces) plan.Skipped.Add(L.T("manager.skipped_face", Path.GetFileName(face)));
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
            EditorGUILayout.LabelField(L.T("manager.demo_header"), EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(L.T("manager.demo_help"), MessageType.None);

            for (int i = 0; i < settings.previewDancers.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var model = (GameObject)EditorGUILayout.ObjectField(settings.previewDancers[i], typeof(GameObject), false);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(settings, L.T("undo.demo")); settings.previewDancers[i] = model; Save(settings); }
                    if (GUILayout.Button(L.T("common.remove"), GUILayout.Width(60))) { Undo.RecordObject(settings, L.T("undo.demo")); settings.previewDancers.RemoveAt(i); Save(settings); GUIUtility.ExitGUI(); }
                }
                if (settings.previewDancers[i] != null) DrawAvatarCheck(CheckAvatar(settings.previewDancers[i]));
            }
            if (GUILayout.Button(L.T("manager.add_demo"))) { Undo.RecordObject(settings, L.T("undo.demo")); settings.previewDancers.Add(null); Save(settings); }
        }

        // ---- 枠で踊らせるアバター ----

        void DrawSlotAvatars(MmdWorldSettings settings, List<DanceSong> songs)
        {
            EditorGUILayout.LabelField(L.T("manager.slot_header"), EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(L.T("manager.slot_help"), MessageType.None);

            for (int i = 0; i < settings.slotAvatars.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var model = (GameObject)EditorGUILayout.ObjectField(settings.slotAvatars[i], typeof(GameObject), false);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(settings, L.T("undo.slot_avatars")); settings.slotAvatars[i] = model; Save(settings); }
                    if (GUILayout.Button(L.T("common.remove"), GUILayout.Width(60))) { Undo.RecordObject(settings, L.T("undo.slot_avatars")); settings.slotAvatars.RemoveAt(i); Save(settings); GUIUtility.ExitGUI(); }
                }
                if (settings.slotAvatars[i] != null) DrawAvatarCheck(CheckAvatar(settings.slotAvatars[i]));
            }
            if (GUILayout.Button(L.T("manager.add_slot"))) { Undo.RecordObject(settings, L.T("undo.slot_avatars")); settings.slotAvatars.Add(null); Save(settings); }
        }

        static void DrawAvatarCheck(MmdWorldLibrary.AvatarCheck check)
        {
            if (!check.IsHumanoid)
            {
                EditorGUILayout.HelpBox(L.T("manager.not_humanoid"), MessageType.Error);
                return;
            }
            string face = !check.HasFaceMesh ? L.T("manager.no_face_mesh")
                : L.T("manager.face_count", check.MorphsFound, check.MorphsWanted) + (check.Missing.Count > 0 ? L.T("manager.face_missing", L.Join(check.Missing.Take(8)) + (check.Missing.Count > 8 ? L.T("manager.face_more") : "")) : "");
            if (check.IsLocalOnly) face += "\n" + L.T("manager.local_only");
            EditorGUILayout.HelpBox(face, check.HasFaceMesh && check.MorphsFound == check.MorphsWanted ? MessageType.Info : MessageType.Warning);
        }

        // ---- 着替えの台 ----

        void DrawPedestals(MmdWorldSettings settings)
        {
            EditorGUILayout.LabelField(L.T("manager.pedestal_header"), EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(L.T("manager.pedestal_help"), MessageType.None);
            for (int i = 0; i < settings.pedestalAvatarIds.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    string id = EditorGUILayout.TextField(settings.pedestalAvatarIds[i]);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(settings, L.T("undo.pedestals")); settings.pedestalAvatarIds[i] = id.Trim(); Save(settings); }
                    if (GUILayout.Button(L.T("common.remove"), GUILayout.Width(60))) { Undo.RecordObject(settings, L.T("undo.pedestals")); settings.pedestalAvatarIds.RemoveAt(i); Save(settings); GUIUtility.ExitGUI(); }
                }
                string current = settings.pedestalAvatarIds[i];
                if (!string.IsNullOrEmpty(current) && !MmdWorldLibrary.IsValidAvatarId(current))
                    EditorGUILayout.HelpBox(L.T("manager.bad_avatar_id"), MessageType.Warning);
            }
            if (GUILayout.Button(L.T("manager.add_pedestal"))) { Undo.RecordObject(settings, L.T("undo.pedestals")); settings.pedestalAvatarIds.Add(""); Save(settings); }
        }

        // ---- ワールド ----

        void DrawWorld(MmdWorldSettings settings)
        {
            EditorGUILayout.LabelField(L.T("manager.world_header"), EditorStyles.boldLabel);
            // 英語の項目名は長いので、項目名の幅を広げる
            EditorGUIUtility.labelWidth = Mathf.Max(150f, position.width * 0.42f);
            EditorGUI.BeginChangeCheck();
            int slots = EditorGUILayout.IntSlider(L.T("manager.slot_count"), settings.slotCount, 1, 16);
            float countdown = EditorGUILayout.Slider(L.T("manager.countdown"), settings.countdownSeconds, 0f, 10f);
            bool headFollows = EditorGUILayout.Toggle(L.Content("manager.head_follows"), settings.vrHeadFollowsDance);
            bool faceOverFx = EditorGUILayout.Toggle(L.Content("manager.face_over_fx"), settings.faceOverFx);
            bool drive = EditorGUILayout.Toggle(L.Content("manager.drive"), settings.driveWhileDancing);
            float driveSpeed = settings.driveSpeed, driveRadius = settings.driveRadius;
            using (new EditorGUI.DisabledScope(!drive))
            {
                driveSpeed = EditorGUILayout.Slider(L.T("manager.drive_speed"), settings.driveSpeed, 0.2f, 4f);
                driveRadius = EditorGUILayout.Slider(L.T("manager.drive_radius"), settings.driveRadius, 0.5f, 10f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(settings, L.T("undo.world_settings"));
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
            EditorGUILayout.LabelField(L.T("manager.station_count", slots * 2, controllers, WorldBuilder.CatchUpVariants), EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(6);
            if (GUILayout.Button(L.T("manager.rebuild"), GUILayout.Height(32)))
            {
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                SaveNow();
                WorldBuilder.Build();
                Show(L.T("manager.rebuilt_scene", WorldBuilder.ScenePath), MessageType.Info);
                GUIUtility.ExitGUI();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(L.T("manager.play_check"))) { SaveNow(); PlayModeCheck.Begin(false); }
                if (GUILayout.Button(L.T("manager.build_and_test"))) { SaveNow(); DevCommands.BuildAndTest(false); }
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
