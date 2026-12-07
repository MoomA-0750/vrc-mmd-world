using System;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase;
using Object = UnityEngine.Object;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// ClientSim の Play モードで、枠に入る → 再生 を自動で行い、様子をログに出す。画面を人が触らずに動作を確かめるためのもの。
    /// メニューの「MMD World/確認: 枠に入って再生」か、コマンドラインの -mmdPlayCheck [dance] で Unity を開くと動く。
    /// dance を付けると自分も枠に入る（付けないとお手本の人形と音だけ）。
    /// </summary>
    [InitializeOnLoad]
    public static class PlayModeCheck
    {
        const string PendingKey = "MmdWorld.PlayModeCheck.Pending";
        const string DanceKey = "MmdWorld.PlayModeCheck.Dance";
        const string AvatarKey = "MmdWorld.PlayModeCheck.Avatar";
        static double _startedAt;
        static double _avatarsAt;
        static Animator _localAvatar;
        static readonly string[] WatchedShapes = { "あ", "い", "う", "お", "まばたき", "笑い", "ウィンク" };
        static double _shotsFrom;
        static int _shot;
        const int ShotCount = 20;
        const double ShotInterval = 1.0;
        /// <summary>客席側から舞台を撮った画像の置き場所（プロジェクトの Temp の下）。</summary>
        public const string ShotDir = "Temp/MmdPlayCheck";
        static int _step;
        static bool _avatarCheck;

        static PlayModeCheck()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-mmdPlayCheck");
            if (i >= 0 && !SessionState.GetBool("MmdWorld.PlayModeCheck.Launched", false))
            {
                SessionState.SetBool("MmdWorld.PlayModeCheck.Launched", true);
                bool dance = i + 1 < args.Length && args[i + 1] == "dance";
                // エディタの準備ができてから始める
                EditorApplication.delayCall += () => Begin(dance);
            }
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("MMD World/Check: Join a Spot and Play")]
        static void MenuDance() => Begin(true);

        [MenuItem("MMD World/Check: Play Demo Dancer Only")]
        static void MenuPreview() => Begin(false);

        /// <summary>
        /// ワールドのアバター（1体目）を枠4に置いて踊らせ、髪などのメッシュが消えないかを確かめる（Temp/MmdPlayCheck/avatar*.png とログ）。
        /// 1秒ごとに、各メッシュの実際の頂点の範囲が、決まった箱（updateWhenOffscreen を切ったときの見える範囲）からはみ出していないかを測り、
        /// 同じ瞬間を、切った場合と入れた場合で撮り比べる。
        /// </summary>
        public static void BeginAvatarCheck()
        {
            SessionState.SetBool(AvatarKey, true);
            Begin(false);
        }

        public static void Begin(bool dance)
        {
            // Play 中なら、いったん止めて編集モードに戻ってからやり直す（同じフレームで止めて始めると、始める方が効かない）
            if (EditorApplication.isPlaying)
            {
                void Restart(PlayModeStateChange change)
                {
                    if (change != PlayModeStateChange.EnteredEditMode) return;
                    EditorApplication.playModeStateChanged -= Restart;
                    Begin(dance);
                }
                EditorApplication.playModeStateChanged += Restart;
                EditorApplication.isPlaying = false;
                return;
            }
            EditorSceneManager.OpenScene(WorldBuilder.ScenePath);
            SessionState.SetBool(PendingKey, true);
            SessionState.SetBool(DanceKey, dance);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.SetBool(PendingKey, false);
            _avatarCheck = SessionState.GetBool(AvatarKey, false);
            SessionState.SetBool(AvatarKey, false);
            _startedAt = EditorApplication.timeSinceStartup;
            _step = 0;
            _shot = 0;
            _shotsFrom = 0;
            _avatarsAt = 0;
            _localAvatar = null;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= Tick;
                return;
            }
            double t = EditorApplication.timeSinceStartup - _startedAt;
            // U# の代理コンポーネントは Play 中は無効になっていることがあるので、無効なものも含めて探す
            var system = Object.FindObjectsOfType<DanceSystem>(true).FirstOrDefault();
            var slots = Object.FindObjectsOfType<DanceSlot>(true).OrderBy(s => s.transform.parent.name).ToArray();
            if (system == null) return;

            // ClientSim がプレイヤーを出すまで少し待つ
            if (_step == 0 && t > 3 && Utilities.IsValid(Networking.LocalPlayer))
            {
                _step = 1;
                if (SessionState.GetBool(DanceKey, false) && slots.Length > 0)
                {
                    Send(slots[0], "_interact");
                    Log("枠1を押した");
                }
                if (_avatarCheck && system.slotAvatars.Length > 0 && slots.Length >= 4)
                {
                    // 左の一覧の1行目（ワールドのアバターの1体目）を選んで、枠4を押す
                    var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(system);
                    udon.SetProgramVariable("pressedArgument", 0);
                    udon.SendCustomEvent("ModelRowButton");
                    udon.SetProgramVariable("pressedArgument", 3);
                    udon.SendCustomEvent("SlotButton");
                    Log("枠4 に " + system.slotAvatarNames[0] + " を置いた");
                }
            }
            else if (_step == 1 && t > 4)
            {
                _step = 2;
                Send(system, "Play");
                Log("再生を押した");
                // 踊りが始まる瞬間に、手元のアバターをステーションと同じ Animator で踊らせる（VRChat でステーションに座ったときの再現）
                _avatarsAt = EditorApplication.timeSinceStartup + system.countdownSeconds;
            }
            if (_avatarsAt > 0 && EditorApplication.timeSinceStartup >= _avatarsAt)
            {
                _avatarsAt = 0;
                SpawnLocalAvatars(slots);
                _shotsFrom = EditorApplication.timeSinceStartup;
            }
            int shotCount = _avatarCheck ? 46 : ShotCount;
            double interval = _avatarCheck ? 2.0 : ShotInterval;
            if (_shotsFrom > 0 && _shot < shotCount && EditorApplication.timeSinceStartup >= _shotsFrom + _shot * interval)
                SaveShot(_shot++);
            else if (_step >= 2 && _step < 12 && t > 4 + (_step - 1) * 2)
            {
                _step++;
                var player = Networking.LocalPlayer;
                var audio = system.audioSource;
                var preview = system.previewDancers.FirstOrDefault();
                var hips = preview != null ? preview.GetBoneTransform(HumanBodyBones.Hips) : null;
                var hand = preview != null ? preview.GetBoneTransform(HumanBodyBones.RightHand) : null;
                Log($"状態 {system.statusText.text} / 音 {(audio.isPlaying ? audio.time.ToString("F2") + "秒" : "止まっている")}" +
                    $" / 自分の位置 {player.GetPosition()}" +
                    $" / お手本の腰 {(hips != null ? hips.position.ToString("F2") : "-")} 右手 {(hand != null ? hand.position.ToString("F2") : "-")}");
            }
            else if (_step == 12 && _shot >= shotCount)
            {
                _step = 13;
                Log("確認を終えた");
                EditorApplication.update -= Tick;
            }
        }

        /// <summary>
        /// Assets/LocalOnly/ にある Humanoid のモデル（リポジトリに入れない手元のアバター）を、枠2から順に置き、
        /// 1曲目のステーション用の Animator で踊らせる。Play を止めれば消える。
        /// </summary>
        static void SpawnLocalAvatars(DanceSlot[] slots)
        {
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/MmdWorld/Generated/Station_Song0.controller");
            if (controller == null || !AssetDatabase.IsValidFolder("Assets/LocalOnly")) return;
            int slot = 1;
            foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/LocalOnly" }))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var modelAnimator = model != null ? model.GetComponent<Animator>() : null;
                if (modelAnimator == null || modelAnimator.avatar == null || !modelAnimator.avatar.isHuman) continue;
                if (slot >= slots.Length) break;
                var anchor = slots[slot++].transform.parent;
                var go = Object.Instantiate(model, anchor.position, anchor.rotation);
                go.name = "LocalOnly_" + model.name;
                var animator = go.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (_localAvatar == null) _localAvatar = animator;
                Log($"手元のアバター {model.name} を {anchor.name} で踊らせた");
            }

        }

        /// <summary>
        /// 客席側から舞台を撮る。手元のアバターがいれば、顔のアップも撮り、顔の BlendShape の値をログに出す（表情が動いているかの確認）。
        /// </summary>
        static void SaveShot(int index)
        {
            System.IO.Directory.CreateDirectory(ShotDir);
            if (_avatarCheck)
            {
                CheckAvatarBounds(index);
                return;
            }
            Render($"{ShotDir}/shot{index:00}.png", new Vector3(1.4f, 1.3f, 1.0f), new Vector3(1.4f, 0.8f, 4.5f), 55f);
            // 舞台から客席を見る（踊る人から見た景色）
            if (index == 0) Render($"{ShotDir}/from_stage.png", new Vector3(0f, 1.5f, 4.5f), new Vector3(0f, 1.3f, 0f), 60f);
            if (_localAvatar == null) return;

            var head = _localAvatar.GetBoneTransform(HumanBodyBones.Head);
            // アバターは客席（-Z）を向いているので、顔の前 0.6m から見る
            var face = head.position + new Vector3(0f, 0.08f, 0f);
            Render($"{ShotDir}/face{index:00}.png", face + _localAvatar.transform.forward * 0.6f, face, 30f);

            var body = _localAvatar.transform.Find(WorldBuilderFacePath);
            var smr = body != null ? body.GetComponent<SkinnedMeshRenderer>() : null;
            if (smr == null)
            {
                Log($"顔のメッシュ {WorldBuilderFacePath} がアバターの直下に無い");
                return;
            }
            var values = WatchedShapes.Select(n =>
            {
                int i = smr.sharedMesh.GetBlendShapeIndex(n);
                return i < 0 ? $"{n}=無し" : $"{n}={smr.GetBlendShapeWeight(i):F0}";
            });
            Log($"顔 {index:00}: " + string.Join(" ", values));
        }

        const string WorldBuilderFacePath = "Body";

        /// <summary>ワールドのアバターの各メッシュが、決まった箱からはみ出していないかをログに出し、切った場合と入れた場合を撮り比べる。</summary>
        static void CheckAvatarBounds(int index)
        {
            var system = Object.FindObjectsOfType<DanceSystem>(true).FirstOrDefault();
            var avatar = system != null && system.slotAvatars.Length > 0 ? system.slotAvatars[0] : null;
            if (avatar == null || !avatar.gameObject.activeInHierarchy)
            {
                Log("ワールドのアバターが出ていない");
                return;
            }
            var renderers = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(r => r.enabled && r.sharedMesh != null).ToList();
            var outside = new System.Collections.Generic.List<string>();
            var margins = new System.Collections.Generic.List<string>();
            var baked = new Mesh();
            foreach (var r in renderers)
            {
                // 実際の頂点の範囲（ワールド）
                r.BakeMesh(baked, true);
                var verts = baked.vertices;
                if (verts.Length == 0) continue;
                var m = r.transform.localToWorldMatrix;
                var actual = new Bounds(m.MultiplyPoint3x4(verts[0]), Vector3.zero);
                foreach (var v in verts) actual.Encapsulate(m.MultiplyPoint3x4(v));
                // 決まった箱（Root Bone（無ければ自分）から見た localBounds）をワールドへ
                var root = r.rootBone != null ? r.rootBone : r.transform;
                var lb = r.localBounds;
                var box = new Bounds(root.TransformPoint(lb.center), Vector3.zero);
                for (int c = 0; c < 8; c++)
                    box.Encapsulate(root.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
                float over = Mathf.Max(0f, Mathf.Max(Mathf.Max(box.min.x - actual.min.x, actual.max.x - box.max.x),
                    Mathf.Max(Mathf.Max(box.min.y - actual.min.y, actual.max.y - box.max.y), Mathf.Max(box.min.z - actual.min.z, actual.max.z - box.max.z))));
                if (over > 0.05f) outside.Add($"{r.name}（{over:F2}m はみ出す、Root Bone {root.name}）");
                // 余裕: 実際の範囲が箱の内側にどれだけ収まっているか（負ならはみ出している）
                float margin = Mathf.Min(Mathf.Min(Mathf.Min(actual.min.x - box.min.x, box.max.x - actual.max.x), Mathf.Min(actual.min.y - box.min.y, box.max.y - actual.max.y)),
                    Mathf.Min(actual.min.z - box.min.z, box.max.z - actual.max.z));
                margins.Add($"{r.name}[{root.name}] {margin:F2}");
            }
            Object.DestroyImmediate(baked);
            var hips = avatar.GetBoneTransform(HumanBodyBones.Hips);
            var head = avatar.GetBoneTransform(HumanBodyBones.Head);
            Log($"ワールドのアバター {index:00}: メッシュ {renderers.Count} 個、updateWhenOffscreen {renderers.Count(r => r.updateWhenOffscreen)} 個、" +
                $"腰 {hips.position:F2}、決まった箱からはみ出すもの {outside.Count} 個" + (outside.Count > 0 ? ": " + string.Join("、", outside.Take(8)) : "") +
                " / 余裕(m): " + string.Join("、", margins));
            // 頭を、少し離れて斜め前から（頭が画面の端に来るように）撮る。入れた場合と、切った場合（直す前）
            var target = head.position + new Vector3(0f, 0.05f, 0f);
            var from = target + avatar.transform.forward * 1.3f + avatar.transform.right * 0.5f + Vector3.up * 0.1f;
            Render($"{ShotDir}/avatar{index:00}_on.png", from, target + avatar.transform.right * 0.25f, 40f);
            foreach (var r in renderers) r.updateWhenOffscreen = false;
            Render($"{ShotDir}/avatar{index:00}_off.png", from, target + avatar.transform.right * 0.25f, 40f);
            foreach (var r in renderers) r.updateWhenOffscreen = true;
        }

        static void Render(string path, Vector3 from, Vector3 to, float fov)
        {
            var go = new GameObject("PlayCheckCamera");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
                cam.nearClipPlane = 0.05f;
                cam.fieldOfView = fov;
                cam.clearFlags = CameraClearFlags.Skybox;
                var rt = new RenderTexture(1280, 720, 24);
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        static void Send(Component proxy, string eventName)
        {
            var behaviour = UdonSharpEditorUtility.GetBackingUdonBehaviour((UdonSharp.UdonSharpBehaviour)proxy);
            behaviour.SendCustomEvent(eventName);
        }

        static void Log(string message) => Debug.Log("[MmdWorld.PlayCheck] " + message);
    }
}
