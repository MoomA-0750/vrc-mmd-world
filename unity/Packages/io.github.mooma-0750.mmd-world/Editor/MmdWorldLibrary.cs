using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MmdWorld.L10n;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// 曲・お手本のアバター・着替えの台を出し入れする操作。マネージャーのウィンドウと、テストや AI からの操作が同じものを使う。
    /// </summary>
    public static class MmdWorldLibrary
    {
        public const string SongsDir = "Assets/MmdWorld/Songs";
        static readonly string[] AudioExtensions = { ".wav", ".mp3", ".ogg", ".aiff", ".aif" };
        static readonly Regex AvatarId = new Regex("^avtr_[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");

        /// <summary>並び順（order、同じなら名前）どおりの曲の一覧。モーションの無いものは除く。</summary>
        public static List<DanceSong> Songs() =>
            AssetDatabase.FindAssets("t:" + nameof(DanceSong))
                .Select(g => AssetDatabase.LoadAssetAtPath<DanceSong>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null && s.motion != null)
                .OrderBy(s => s.order).ThenBy(s => s.name)
                .ToList();

        public static bool IsAudioFile(string path) => AudioExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        public static bool IsVmdFile(string path) => string.Equals(Path.GetExtension(path), ".vmd", StringComparison.OrdinalIgnoreCase);
        public static bool IsValidAvatarId(string id) => id != null && AvatarId.IsMatch(id.Trim());

        /// <summary>VR で踊りを体に乗せる部品（アバター SDK の VRCAnimatorTrackingControl）がこのプロジェクトにあるか。</summary>
        public static bool HasTrackingControl() => AppDomain.CurrentDomain.GetAssemblies()
            .Any(a => a.GetType("VRC.SDK3.Avatars.Components.VRCAnimatorTrackingControl") != null);

        public const string AvatarSdkDir = "Assets/LocalOnly/VRChatAvatarSDK";

        /// <summary>
        /// アバター SDK の VRCSDK3A.dll をファイルの選択で選んでもらい、Assets/LocalOnly/VRChatAvatarSDK/ に写す（LocalOnly はリポジトリに入らない）。
        /// SDK の DLL は配れないので、各自のアバター用のプロジェクトから写す。
        /// </summary>
        public static bool InstallAvatarSdkDll()
        {
            string picked = EditorUtility.OpenFilePanel(L.T("library.choose_dll"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "dll");
            if (string.IsNullOrEmpty(picked)) return false;
            if (!string.Equals(Path.GetFileName(picked), "VRCSDK3A.dll", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog(L.T("build.dll_title"), L.T("library.wrong_dll", Path.GetFileName(picked)), L.T("common.ok"));
                return false;
            }
            Directory.CreateDirectory(AvatarSdkDir);
            File.Copy(picked, $"{AvatarSdkDir}/VRCSDK3A.dll", true);
            AssetDatabase.Refresh();
            return true;
        }

        /// <summary>.vmd の中身の種類。MMD の配布物には、踊りのほかに表情だけ・カメラだけの .vmd が入っていることが多い。</summary>
        public enum VmdKind { Dance, Face, Camera, Empty }

        /// <summary>体を動かすボーン。これにキーがあれば踊りのモーション。</summary>
        static readonly string[] BodyBones = { "全ての親", "センター", "グルーブ", "下半身", "上半身", "左足ＩＫ", "右足ＩＫ" };

        /// <summary>.vmd の中身を見て、踊り・表情だけ・カメラだけ・キー無しに分ける。</summary>
        public static VmdKind Classify(string vmdPath)
        {
            // 大きな .vmd は読むのに時間がかかるので、ファイルの更新時刻ごとに覚えておく（マネージャーは描き直すたびに呼ぶ）
            string key = Path.GetFullPath(vmdPath) + "|" + File.GetLastWriteTimeUtc(vmdPath).Ticks;
            if (KindCache.TryGetValue(key, out var cached)) return cached;
            var kind = ClassifyUncached(vmdPath);
            KindCache[key] = kind;
            return kind;
        }

        static readonly Dictionary<string, VmdKind> KindCache = new Dictionary<string, VmdKind>();

        static VmdKind ClassifyUncached(string vmdPath)
        {
            var motion = MmdWorld.Vmd.VmdReader.Read(vmdPath);
            int boneKeys = motion.Bones.Values.Sum(k => k.Count);
            bool body = BodyBones.Any(b => motion.Bones.TryGetValue(b, out var keys) && keys.Count >= 2);
            if (body || boneKeys >= 30) return VmdKind.Dance;
            if (motion.Morphs.Values.Sum(k => k.Count) > 0) return VmdKind.Face;
            if (motion.CameraKeyCount > 0) return VmdKind.Camera;
            return VmdKind.Empty;
        }

        public static string KindName(VmdKind kind) => kind switch
        {
            VmdKind.Face => L.T("library.kind_face"),
            VmdKind.Camera => L.T("library.kind_camera"),
            VmdKind.Empty => L.T("library.kind_empty"),
            _ => L.T("library.kind_dance"),
        };

        /// <summary>曲のモーションが踊りのモーションか（表情だけ・カメラの .vmd を曲にしていないか）。</summary>
        public static bool IsDance(DanceSong song)
        {
            string path = song.motion != null ? AssetDatabase.GetAssetPath(song.motion) : null;
            return path != null && IsVmdFile(path) && File.Exists(path) ? Classify(path) == VmdKind.Dance : song.motion != null;
        }

        /// <summary>
        /// 曲を1つ足す。.vmd と音声（無くてもよい）を Songs/&lt;題名&gt;/ に写し、取り込んで DanceSong を作る。
        /// パスはプロジェクトの外（エクスプローラーからのドロップなど）でも、Assets の中でもよい。中のものも写す（元はそのまま残る）。
        /// </summary>
        public static DanceSong AddSong(string vmdPath, string audioPath = null, string title = null, string facePath = null, IList<string> partPaths = null)
        {
            if (!IsVmdFile(vmdPath) || !File.Exists(vmdPath)) throw new ArgumentException(L.T("library.vmd_not_found", vmdPath));
            var kind = Classify(vmdPath);
            if (kind != VmdKind.Dance)
                throw new ArgumentException(L.T(kind == VmdKind.Face ? "library.cannot_be_song_face" : "library.cannot_be_song", Path.GetFileName(vmdPath), KindName(kind)));
            if (!string.IsNullOrEmpty(facePath) && (!IsVmdFile(facePath) || !File.Exists(facePath)))
                throw new ArgumentException(L.T("library.face_not_found", facePath));
            foreach (var part in partPaths ?? new string[0])
                if (!IsVmdFile(part) || !File.Exists(part)) throw new ArgumentException(L.T("library.part_not_found", part));
            if (!string.IsNullOrEmpty(audioPath) && (!IsAudioFile(audioPath) || !File.Exists(audioPath)))
                throw new ArgumentException(L.T("library.audio_not_found", audioPath));

            title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(vmdPath) : title.Trim();
            string dir = AssetDatabase.GenerateUniqueAssetPath($"{SongsDir}/{SafeName(title)}");
            Directory.CreateDirectory(dir);

            string vmdAsset = $"{dir}/{Path.GetFileName(vmdPath)}";
            File.Copy(vmdPath, vmdAsset);
            string audioAsset = null;
            if (!string.IsNullOrEmpty(audioPath))
            {
                audioAsset = $"{dir}/{Path.GetFileName(audioPath)}";
                File.Copy(audioPath, audioAsset);
            }
            string faceAsset = null;
            if (!string.IsNullOrEmpty(facePath))
            {
                faceAsset = $"{dir}/{Path.GetFileName(facePath)}";
                if (faceAsset == vmdAsset) faceAsset = $"{dir}/表情_{Path.GetFileName(facePath)}";
                File.Copy(facePath, faceAsset);
            }
            var partAssets = new List<string>();
            foreach (var part in partPaths ?? new string[0])
            {
                string asset = $"{dir}/{Path.GetFileName(part)}";
                if (asset == vmdAsset || asset == faceAsset || partAssets.Contains(asset)) continue;
                File.Copy(part, asset);
                partAssets.Add(asset);
            }
            AssetDatabase.Refresh();

            var song = ScriptableObject.CreateInstance<DanceSong>();
            song.title = title;
            song.motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(vmdAsset);
            song.audio = audioAsset != null ? AssetDatabase.LoadAssetAtPath<AudioClip>(audioAsset) : null;
            song.face = faceAsset != null ? AssetDatabase.LoadAssetAtPath<AnimationClip>(faceAsset) : null;
            song.parts = partAssets.Select(AssetDatabase.LoadAssetAtPath<AnimationClip>).Where(c => c != null).ToList();
            song.order = Songs().Select(s => s.order).DefaultIfEmpty(-1).Max() + 1;
            if (song.motion == null) throw new InvalidOperationException(L.T("library.vmd_import_failed", vmdAsset));
            AssetDatabase.CreateAsset(song, $"{dir}/{SafeName(title)}.asset");
            AssetDatabase.SaveAssets();
            return song;
        }

        /// <summary>
        /// 曲を消す。Songs/ の下の、その曲だけのフォルダ（AddSong が作ったもの）ならフォルダごと消す。それ以外は DanceSong だけ消す（モーションや音声は残す）。
        /// </summary>
        public static void RemoveSong(DanceSong song)
        {
            string path = AssetDatabase.GetAssetPath(song);
            string dir = Path.GetDirectoryName(path).Replace('\\', '/');
            bool ownFolder = dir.StartsWith(SongsDir + "/") && AssetDatabase.FindAssets("t:" + nameof(DanceSong), new[] { dir }).Length == 1;
            if (ownFolder) AssetDatabase.DeleteAsset(dir);
            else
            {
                // モーションは残るので、「フォルダの .vmd から曲を作る」を入れていても曲に戻さないように覚えておく
                var settings = MmdWorldSettings.LoadOrCreate();
                foreach (var clip in new[] { song.motion }.Concat(song.parts ?? new List<AnimationClip>()))
                    if (clip != null && !settings.ignoredMotions.Contains(clip)) settings.ignoredMotions.Add(clip);
                EditorUtility.SetDirty(settings);
                AssetDatabase.DeleteAsset(path);
            }
        }

        /// <summary>
        /// settings.autoAddFolder の下で、まだ曲になっていない .vmd から作れる曲を探す（作りはしない）。
        /// フォルダごとに、マネージャーへドロップしたときと同じ決め方（MmdWorldManagerWindow.PlanDropped）でまとめる:
        /// 名前の末尾だけが違う踊りは複数人の1曲に、表情だけの .vmd は踊りに重ね、カメラは飛ばし、音声は1つなら付ける。
        /// 曲のモーション・パート・表情に使っている .vmd と、マネージャーで消した曲のモーション（settings.ignoredMotions）は使わない。
        /// パスはすべて Assets/ からのもの。skipped には曲にしなかったものと理由が入る。
        /// </summary>
        public static List<MmdWorldManagerWindow.PlannedSong> DetectSongs(MmdWorldSettings settings, out List<string> skipped)
        {
            skipped = new List<string>();
            var result = new List<MmdWorldManagerWindow.PlannedSong>();
            string folder = string.IsNullOrEmpty(settings.autoAddFolder) ? SongsDir : settings.autoAddFolder.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(folder))
            {
                skipped.Add(L.T("library.folder_not_found", folder));
                return result;
            }
            var used = new HashSet<string>(AssetDatabase.FindAssets("t:" + nameof(DanceSong))
                .Select(g => AssetDatabase.LoadAssetAtPath<DanceSong>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null)
                .SelectMany(s => new[] { s.motion, s.face }.Concat(s.parts ?? new List<AnimationClip>()))
                .Concat(settings.ignoredMotions ?? new List<AnimationClip>())
                .Where(c => c != null)
                .Select(AssetDatabase.GetAssetPath));
            var files = AssetDatabase.FindAssets("", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => (IsVmdFile(p) && !used.Contains(p)) || IsAudioFile(p))
                .Distinct();
            foreach (var dir in files.GroupBy(p => Path.GetDirectoryName(p).Replace('\\', '/')).OrderBy(g => g.Key))
            {
                if (!dir.Any(IsVmdFile)) continue;
                var plan = MmdWorldManagerWindow.PlanDropped(dir, Classify);
                result.AddRange(plan.Songs);
                skipped.AddRange(plan.Skipped.Select(x => $"{dir.Key}: {x}"));
            }
            return result;
        }

        /// <summary>DetectSongs で見つけた曲を、モーションと同じフォルダに DanceSong として作る（ファイルは写さない）。</summary>
        public static DanceSong CreateSongInPlace(MmdWorldManagerWindow.PlannedSong planned)
        {
            var song = ScriptableObject.CreateInstance<DanceSong>();
            song.title = planned.title;
            song.motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(planned.vmd);
            song.parts = planned.parts.Select(AssetDatabase.LoadAssetAtPath<AnimationClip>).Where(c => c != null).ToList();
            song.face = string.IsNullOrEmpty(planned.face) ? null : AssetDatabase.LoadAssetAtPath<AnimationClip>(planned.face);
            song.audio = string.IsNullOrEmpty(planned.audio) ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(planned.audio);
            song.order = Songs().Select(s => s.order).DefaultIfEmpty(-1).Max() + 1;
            string dir = Path.GetDirectoryName(planned.vmd).Replace('\\', '/');
            AssetDatabase.CreateAsset(song, AssetDatabase.GenerateUniqueAssetPath($"{dir}/{SafeName(song.title)}.asset"));
            AssetDatabase.SaveAssets();
            return song;
        }

        /// <summary>曲の並びを入れ替える（order を 0 から振り直す）。</summary>
        public static void Move(DanceSong song, int delta)
        {
            var songs = Songs();
            int i = songs.IndexOf(song);
            int j = Mathf.Clamp(i + delta, 0, songs.Count - 1);
            if (i < 0 || i == j) return;
            songs.RemoveAt(i);
            songs.Insert(j, song);
            for (int k = 0; k < songs.Count; k++)
            {
                if (songs[k].order == k) continue;
                songs[k].order = k;
                EditorUtility.SetDirty(songs[k]);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>ステーション用の、その場で踊るクリップ（.vmd の取り込みで作られる）。無ければ元のクリップ。</summary>
        /// <summary>曲のパート（1人目の motion と、2人目以降の parts）。1人で踊る曲なら motion だけ。</summary>
        public static List<AnimationClip> Parts(DanceSong song)
        {
            var list = new List<AnimationClip>();
            if (song.motion != null) list.Add(song.motion);
            if (song.parts != null) list.AddRange(song.parts.Where(p => p != null && p != song.motion));
            return list;
        }

        /// <summary>パートの名前（.vmd のファイル名）。</summary>
        public static string PartName(AnimationClip part) =>
            part == null ? "" : Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(part));

        /// <summary>ステーション用の、その場で踊るクリップ（.vmd の取り込みで作られる）。無ければ元のクリップ。</summary>
        public static AnimationClip InPlaceClip(DanceSong song) => InPlaceClip(song.motion);

        public static AnimationClip InPlaceClip(AnimationClip motion)
        {
            string path = AssetDatabase.GetAssetPath(motion);
            var inPlace = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c != motion && c.name.EndsWith("（その場）"));
            return inPlace != null ? inPlace : motion;
        }

        /// <summary>体の軌跡（.vmd の取り込みで作られる）。無ければ null。</summary>
        public static MmdWorld.Vmd.VmdTrajectory Trajectory(DanceSong song) => Trajectory(song.motion);

        public static MmdWorld.Vmd.VmdTrajectory Trajectory(AnimationClip motion) =>
            AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(motion)).OfType<MmdWorld.Vmd.VmdTrajectory>().FirstOrDefault();

        /// <summary>曲の区切りの時刻（秒、0 から昇順）。seekPoints があればそれ、無ければ seekStep ごと。曲の長さより前のものだけ。</summary>
        public static List<float> Segments(DanceSong song)
        {
            float length = song.motion != null ? song.motion.length : 0f;
            var points = new List<float> { 0f };
            if (song.seekPoints != null && song.seekPoints.Count > 0)
                points.AddRange(song.seekPoints);
            else
            {
                float step = Mathf.Max(2f, song.seekStep);
                for (float t = step; t < length - 1f; t += step) points.Add(t);
            }
            return points.Where(t => t >= 0f && t < length - 0.5f).Distinct().OrderBy(t => t).ToList();
        }

        /// <summary>モーションと音声の長さ（秒）。音声が無ければ音声は 0。</summary>
        public static (float motion, float audio) Lengths(DanceSong song) =>
            (song.motion != null ? song.motion.length : 0f, song.audio != null ? song.audio.length : 0f);

        /// <summary>Android（Quest・スマホ）のワールドの大きさの上限（ビルド後の圧縮した大きさ、MB）。</summary>
        public const float AndroidWorldLimitMB = 100f;

        /// <summary>曲の音声の合計がこれを超えたら注意を出す（MB）。音声のほかに、ステージ・アバター・モーションも上限に入るため。</summary>
        public const float AndroidAudioWarnMB = 70f;

        /// <summary>
        /// 曲の音声を Android 向けに取り込んだときの大きさの合計の目安（MB）。同じ音声を使う曲は1つに数える。
        /// Vorbis の品質から1秒あたりのビット数を見積もる（品質 0.6 のステレオで 160kbps）。正確な大きさは BuildOnly で測る。
        /// </summary>
        public static float AndroidAudioMegabytes(IEnumerable<DanceSong> songs)
        {
            double bytes = 0;
            foreach (var clip in songs.Where(s => s != null && s.audio != null).Select(s => s.audio).Distinct())
            {
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
                float quality = 0.6f;
                bool vorbis = true;
                if (importer != null)
                {
                    var settings = importer.ContainsSampleSettingsOverride("Android") ? importer.GetOverrideSampleSettings("Android") : importer.defaultSampleSettings;
                    quality = settings.quality;
                    vorbis = settings.compressionFormat == AudioCompressionFormat.Vorbis;
                }
                // Vorbis 以外（PCM・ADPCM）は、16bit の PCM を ADPCM で 1/3.5 にした大きさで見積もる
                double kbps = vorbis ? (32 + 213 * quality) * (clip.channels >= 2 ? 1 : 0.5)
                    : clip.frequency * 16.0 * clip.channels / 1000 / 3.5;
                bytes += clip.length * kbps * 1000 / 8;
            }
            return (float)(bytes / 1024 / 1024);
        }

        /// <summary>
        /// モデルが Humanoid か、表情のメッシュ（Body）があるか、曲の表情のうちいくつがそのモデルにあるか。
        /// お手本や着替えの台に使うアバターで、表情まで動くかの目安にする。
        /// </summary>
        public static AvatarCheck CheckAvatar(GameObject model, IEnumerable<DanceSong> songs, string faceMeshPath = "Body")
        {
            var check = new AvatarCheck();
            if (model == null) return check;
            var animator = model.GetComponent<Animator>();
            check.IsHumanoid = animator != null && animator.avatar != null && animator.avatar.isHuman;
            var face = model.transform.Find(faceMeshPath);
            var smr = face != null ? face.GetComponent<SkinnedMeshRenderer>() : null;
            check.HasFaceMesh = smr != null && smr.sharedMesh != null;
            var shapes = new HashSet<string>();
            if (check.HasFaceMesh)
                for (int i = 0; i < smr.sharedMesh.blendShapeCount; i++) shapes.Add(smr.sharedMesh.GetBlendShapeName(i));

            var wanted = new HashSet<string>();
            foreach (var song in songs)
            {
                foreach (var clip in new[] { song.motion, song.face })
                {
                    if (clip == null) continue;
                    foreach (var b in AnimationUtility.GetCurveBindings(clip))
                        if (b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape."))
                            wanted.Add(b.propertyName.Substring("blendShape.".Length));
                }
            }
            check.MorphsWanted = wanted.Count;
            check.MorphsFound = wanted.Count(shapes.Contains);
            check.Missing = wanted.Where(w => !shapes.Contains(w)).OrderBy(w => w).ToList();
            check.IsLocalOnly = AssetDatabase.GetAssetPath(model).StartsWith("Assets/LocalOnly/");
            return check;
        }

        public sealed class AvatarCheck
        {
            public bool IsHumanoid;
            public bool HasFaceMesh;
            public int MorphsWanted;
            public int MorphsFound;
            public List<string> Missing = new List<string>();
            /// <summary>Assets/LocalOnly/ のもの（リポジトリに入らないので、ほかの人の手元では抜ける）。</summary>
            public bool IsLocalOnly;
        }

        /// <summary>フォルダ名やアセット名に使えない文字を _ にする。</summary>
        public static string SafeName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToArray();
            var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            string safe = new string(chars).Trim().TrimEnd('.');
            return string.IsNullOrEmpty(safe) ? "Song" : safe;
        }
    }
}
