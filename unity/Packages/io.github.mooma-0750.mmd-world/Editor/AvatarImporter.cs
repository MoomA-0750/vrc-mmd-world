using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MmdWorld.L10n;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// PC のアバターのプロジェクト（VRChat のアバター用に改変したもの）から、アバターをお手本・枠のアバターとして取り込む。
    /// 1. アバターのプロジェクトのシーン・prefab から、VRC Avatar Descriptor の付いたアバターを探す（ファイルを読むだけ）
    /// 2. そのプロジェクトをバッチモードの Unity で開き、AvatarExporter/MmdWorldAvatarExport.cs.txt を .cs にして一時的に置いて動かす（このワールドではコンパイルしない。.unitypackage にも入るよう、~ の付いた隠しフォルダには置かない）。
    ///    NDMF の手動ベイクで Modular Avatar などを適用した完成形を作り、ワールドで使えない部品を外して prefab にし、使うファイルを manifest.json に書く
    /// 3. 使うファイルを GUID ごと Assets/LocalOnly/Avatars/&lt;名前&gt;/ に写す（ワールドに同じ GUID があれば写さない）。
    ///    パッケージ（lilToon など）のうち見た目に要るものは、フォルダごと Assets/LocalOnly/Avatars/_Packages/ に写す（VRChat の SDK・ツールのパッケージは入れない）
    /// 4. アバターのプロジェクトに置いたもの・書き出しで増えたものを消し、お手本か枠のアバターに登録する
    /// Assets/LocalOnly はリポジトリに入らない（購入したアバターを公開しない）。
    /// </summary>
    public static class AvatarImporter
    {
        public const string ImportRoot = "Assets/LocalOnly/Avatars";
        const string DescriptorGuid = "67cc4cb7839cd3741b63733d5adf0442";
        // VRCSDK3A.dll の中の VRCAvatarDescriptor（同じ DLL のほかの部品と見分ける）
        const string DescriptorFileId = "542108242";
        const string ExporterSource = MmdWorldVersion.PackageRoot + "/Editor/AvatarExporter/MmdWorldAvatarExport.cs.txt";
        const string ExporterDir = "Assets/MmdWorldAvatarExport";

        public enum Role { Preview, SlotAvatar }

        public sealed class Candidate
        {
            public string file;
            public string name;
            public override string ToString() => string.IsNullOrEmpty(name) ? file : $"{name} ({file})";
        }

        [Serializable]
        public sealed class Package
        {
            public string name;
            public string version;
        }

        [Serializable]
        public sealed class Manifest
        {
            public string name;
            public string prefab;
            public List<string> files = new List<string>();
            public List<Package> packages = new List<Package>();
            public List<string> created = new List<string>();
            public List<string> removedComponents = new List<string>();
            public bool baked;
            public string error;
            public string errorKey;
            public string[] errorArgs;
        }

        /// <summary>取り込みの途中経過（書き出しの Unity が動いている間）。</summary>
        public sealed class Job
        {
            public string project;
            public Candidate candidate;
            public Role role;
            public Process process;
            public string workDir;
            public DateTime started;
            public string Manifest => Path.Combine(workDir, "manifest.json");
            public string Log => Path.Combine(workDir, "export.log");
        }

        public sealed class Result
        {
            public GameObject prefab;
            public int copied, skipped;
            public readonly List<string> packages = new List<string>();
            public readonly List<string> messages = new List<string>();
            public string error;
            public string errorKey;
            public string[] errorArgs;
        }

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        // ---- 1. 探す ----

        /// <summary>VRChat Creator Companion（ALCOM と共通）に登録されたプロジェクトのうち、アバターのもの（ワールドのプロジェクトを除く）。</summary>
        public static List<string> Projects()
        {
            var list = new List<string>();
            string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VRChatCreatorCompanion", "settings.json");
            if (!File.Exists(settings)) return list;
            var m = Regex.Match(File.ReadAllText(settings), "\"userProjects\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (!m.Success) return list;
            foreach (Match p in Regex.Matches(m.Groups[1].Value, "\"((?:[^\"\\\\]|\\\\.)*)\""))
            {
                string path = Regex.Unescape(p.Groups[1].Value);
                if (IsAvatarProject(path) && Path.GetFullPath(path).TrimEnd('\\', '/') != Path.GetFullPath(ProjectRoot).TrimEnd('\\', '/')) list.Add(path);
            }
            return list;
        }

        public static bool IsAvatarProject(string path)
        {
            string manifest = Path.Combine(path, "Packages", "vpm-manifest.json");
            return File.Exists(manifest) && File.ReadAllText(manifest).Contains("\"com.vrchat.avatars\"");
        }

        /// <summary>
        /// アバターのプロジェクトのシーン・prefab のうち、VRC Avatar Descriptor が付いたアバターを探す（ファイルの中身を読むだけで、Unity では開かない）。
        /// シーンに prefab のまま置いたアバター（シーンのファイルに Descriptor が書かれていない）も、元の prefab に Descriptor があれば拾う。
        /// </summary>
        public static List<Candidate> FindAvatars(string project)
        {
            var result = new List<Candidate>();
            string assets = Path.Combine(project, "Assets");
            if (!Directory.Exists(assets)) return result;
            var files = new List<(string rel, string text, string guid)>();
            foreach (string full in Directory.EnumerateFiles(assets, "*.*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".unity") || f.EndsWith(".prefab")))
            {
                string rel = "Assets" + full.Substring(assets.Length).Replace('\\', '/');
                if (rel.StartsWith("Assets/ZZZ_GeneratedAssets/") || rel.StartsWith(ExporterDir)) continue;
                string text;
                try { text = File.ReadAllText(full); } catch (IOException) { continue; }
                files.Add((rel, text, rel.EndsWith(".prefab") ? MetaGuid(full + ".meta") : null));
            }
            string descriptor = $"fileID: {DescriptorFileId}, guid: {DescriptorGuid}";
            // Descriptor を持つ prefab（バリアント・入れ子で元に持つものも）の GUID と、その名前
            var avatarPrefabs = new Dictionary<string, string>();
            // Descriptor が付いた GameObject の fileID（シーンでの名前の上書きのうち、どれが根元のものかを見分ける）
            var rootIds = new Dictionary<string, HashSet<string>>();
            foreach (var f in files.Where(f => f.guid != null && f.text.Contains(descriptor)))
            {
                avatarPrefabs[f.guid] = Path.GetFileNameWithoutExtension(f.rel);
                rootIds[f.guid] = new HashSet<string>(Regex.Matches(f.text, @"m_GameObject: \{fileID: (-?\d+)\}\s+m_Enabled: \d+\s+m_EditorHideFlags: \d+\s+m_Script: \{" + descriptor)
                    .Cast<Match>().Select(m => m.Groups[1].Value));
            }
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var f in files.Where(f => f.guid != null && !avatarPrefabs.ContainsKey(f.guid)))
                {
                    var root = PrefabInstances(f.text, rootIds).FirstOrDefault(pi => avatarPrefabs.ContainsKey(pi.source));
                    if (root.source == null) continue;
                    avatarPrefabs[f.guid] = Path.GetFileNameWithoutExtension(f.rel);
                    grew = true;
                }
            }
            foreach (var f in files)
            {
                var names = f.text.Contains(descriptor) ? DescriptorObjectNames(f.text) : new List<string>();
                // シーンに prefab のまま置いたアバター（名前はシーンで付け直した名前か、prefab の名前）
                if (f.rel.EndsWith(".unity"))
                    foreach (var pi in PrefabInstances(f.text, rootIds).Where(pi => avatarPrefabs.ContainsKey(pi.source)))
                        if (!names.Contains(pi.name ?? avatarPrefabs[pi.source])) names.Add(pi.name ?? avatarPrefabs[pi.source]);
                if (names.Count == 0 && !f.text.Contains(descriptor)) continue;
                if (names.Count == 0) result.Add(new Candidate { file = f.rel, name = "" });
                foreach (var n in names) result.Add(new Candidate { file = f.rel, name = n });
            }
            return result.OrderBy(c => c.file).ThenBy(c => c.name).ToList();
        }

        /// <summary>
        /// シーン・prefab の YAML から、VRC Avatar Descriptor が付いた GameObject の名前を拾う。
        /// prefab のインスタンスの中にあるもの（GameObject が stripped で名前が書かれていない）は、インスタンスの m_Name の上書きから拾う。
        /// </summary>
        static List<string> DescriptorObjectNames(string yaml)
        {
            var docs = Regex.Split(yaml, @"^--- !u!", RegexOptions.Multiline);
            var names = new Dictionary<string, string>();
            // stripped の GameObject: id → (元の fileID, インスタンスの id)
            var stripped = new Dictionary<string, (string source, string instance)>();
            var instanceNames = new Dictionary<string, Dictionary<string, string>>();
            var owners = new List<string>();
            foreach (var doc in docs)
            {
                var head = Regex.Match(doc, @"^(\d+) &(-?\d+)");
                if (!head.Success) continue;
                string id = head.Groups[2].Value;
                if (head.Groups[1].Value == "1")
                {
                    var name = Regex.Match(doc, @"^\s*m_Name: (.*)$", RegexOptions.Multiline);
                    if (name.Success) names[id] = name.Groups[1].Value.Trim();
                    var src = Regex.Match(doc, @"m_CorrespondingSourceObject: \{fileID: (-?\d+)");
                    var inst = Regex.Match(doc, @"m_PrefabInstance: \{fileID: (-?\d+)\}");
                    if (src.Success && inst.Success && inst.Groups[1].Value != "0") stripped[id] = (src.Groups[1].Value, inst.Groups[1].Value);
                }
                else if (head.Groups[1].Value == "1001")
                {
                    var map = new Dictionary<string, string>();
                    foreach (Match m in Regex.Matches(doc, @"target: \{fileID: (-?\d+), guid: [0-9a-f]+, type: 3\}\s+propertyPath: m_Name\s+value: (.*)"))
                        map[m.Groups[1].Value] = m.Groups[2].Value.Trim();
                    instanceNames[id] = map;
                }
                else if (head.Groups[1].Value == "114" && doc.Contains($"m_Script: {{fileID: {DescriptorFileId}, guid: {DescriptorGuid}"))
                {
                    var go = Regex.Match(doc, @"m_GameObject: \{fileID: (-?\d+)\}");
                    if (go.Success) owners.Add(go.Groups[1].Value);
                }
            }
            var result = new List<string>();
            foreach (var o in owners)
            {
                string n = names.TryGetValue(o, out var direct) ? direct : null;
                if (string.IsNullOrEmpty(n) && stripped.TryGetValue(o, out var st) && instanceNames.TryGetValue(st.instance, out var map) && map.TryGetValue(st.source, out var renamed)) n = renamed;
                if (!string.IsNullOrEmpty(n) && !result.Contains(n)) result.Add(n);
            }
            return result;
        }

        /// <summary>
        /// シーン・prefab の YAML にある prefab のインスタンス（元の prefab の GUID と、根元の名前の上書き。上書きが無ければ name は null）。
        /// 根元の上書きは、元の prefab の Descriptor の GameObject（rootIds）を指すもの。分からなければ、上書きが1つだけのときにそれを使う。
        /// </summary>
        static List<(string source, string name)> PrefabInstances(string yaml, Dictionary<string, HashSet<string>> rootIds)
        {
            var list = new List<(string, string)>();
            foreach (var chunk in Regex.Split(yaml, @"^--- !u!1001 ", RegexOptions.Multiline).Skip(1))
            {
                int next = chunk.IndexOf("\n--- !u!", StringComparison.Ordinal);
                string doc = next >= 0 ? chunk.Substring(0, next) : chunk;
                var src = Regex.Match(doc, @"m_SourcePrefab: \{fileID: 100100000, guid: ([0-9a-f]{32})");
                if (!src.Success) continue;
                var renames = Regex.Matches(doc, @"target: \{fileID: (-?\d+), guid: [0-9a-f]+, type: 3\}\s+propertyPath: m_Name\s+value: (.*)").Cast<Match>().ToList();
                string name = null;
                if (rootIds.TryGetValue(src.Groups[1].Value, out var ids))
                    name = renames.Where(m => ids.Contains(m.Groups[1].Value)).Select(m => m.Groups[2].Value.Trim()).FirstOrDefault();
                if (name == null && renames.Count == 1) name = renames[0].Groups[2].Value.Trim();
                list.Add((src.Groups[1].Value, name));
            }
            return list;
        }

        // ---- 2. 書き出す ----

        /// <summary>アバターのプロジェクトが Unity で開かれているか（開いていると、バッチモードで開けない）。</summary>
        public static bool IsOpen(string project)
        {
            string lockFile = Path.Combine(project, "Temp", "UnityLockfile");
            if (!File.Exists(lockFile)) return false;
            try
            {
                using (File.Open(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        static string UnityFor(string project)
        {
            string version = File.ReadAllLines(Path.Combine(project, "ProjectSettings", "ProjectVersion.txt"))
                .Select(l => Regex.Match(l, @"^m_EditorVersion: (\S+)")).Where(m => m.Success).Select(m => m.Groups[1].Value).FirstOrDefault();
            if (version == Application.unityVersion) return EditorApplication.applicationPath;
            string hub = $"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Unity.exe";
            if (File.Exists(hub)) return hub;
            throw new Exception(L.T("avatar.unity_not_found", version));
        }

        /// <summary>書き出しの Unity を起動する（終わるのは Poll で待つ）。</summary>
        public static Job Start(string project, Candidate candidate, Role role)
        {
            if (!IsAvatarProject(project)) throw new Exception(L.T("avatar.not_avatar_project", project));
            if (IsOpen(project)) throw new Exception(L.T("avatar.project_open"));
            string exe = UnityFor(project);
            // 書き出し用のスクリプトを一時的に置く
            string dir = Path.Combine(project, ExporterDir, "Editor");
            Directory.CreateDirectory(dir);
            // Path.GetFullPath は Packages/ のパスを、パッケージの実際の置き場所に直す
            File.Copy(Path.GetFullPath(ExporterSource), Path.Combine(dir, "MmdWorldAvatarExport.cs"), true);

            var job = new Job
            {
                project = project,
                candidate = candidate,
                role = role,
                workDir = Path.Combine(Path.GetTempPath(), "mmdworld-avatar-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")),
                started = DateTime.Now,
            };
            Directory.CreateDirectory(job.workDir);
            string args = $"-batchmode -quit -projectPath \"{project}\" -executeMethod MmdWorldAvatarExport.Run -logFile \"{job.Log}\" " +
                          $"-mmdFile \"{candidate.file}\" -mmdName \"{(string.IsNullOrEmpty(candidate.name) ? "-" : candidate.name)}\" -mmdOut \"{job.Manifest}\"";
            job.process = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });
            Debug.Log($"[MmdWorld] アバターの書き出しを始めた: {project} の {candidate}");
            return job;
        }

        // ---- 3・4. 取り込む ----

        /// <summary>書き出しが終わっていれば取り込んで結果を返す。まだなら null。</summary>
        public static Result Poll(Job job)
        {
            if (!job.process.HasExited) return null;
            var result = new Result();
            try
            {
                if (!File.Exists(job.Manifest))
                    throw new Exception(L.T("avatar.export_failed_code", job.process.ExitCode, job.Log));
                var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(job.Manifest));
                if (!string.IsNullOrEmpty(manifest.error))
                {
                    string reason = !string.IsNullOrEmpty(manifest.errorKey) ? L.T(manifest.errorKey, manifest.errorArgs ?? new string[0]) : manifest.error.Split('\n')[0];
                    throw new Exception(L.T("avatar.export_failed", reason, job.Log));
                }
                Import(job, manifest, result);
                CleanUp(job.project, manifest);
            }
            catch (Exception e)
            {
                result.error = e.Message;
                Debug.LogException(e);
                CleanUp(job.project, null);
            }
            return result;
        }

        static void Import(Job job, Manifest manifest, Result result)
        {
            string safe = ImportName(job, manifest);
            string root = $"{ImportRoot}/{safe}";
            if (!manifest.baked) result.messages.Add(L.T("avatar.not_baked"));

            // パッケージ（Packages/ の下）のものは、見た目に要るもの（シェーダー・マテリアル）を含むパッケージだけを、フォルダごと Assets/LocalOnly の下に写す。
            // vrc-get でワールドのプロジェクトに入れると、リポジトリの vpm-manifest が変わってしまうので使わない。
            // VRChat の SDK（com.vrchat.*）や、FaceEmo などのツールのパッケージは入れない（アバターの SDK はワールドの SDK と同居できない）
            var copyPackages = new List<string>();
            foreach (var pkg in manifest.packages)
            {
                if (pkg.name.StartsWith("com.vrchat.")) continue;
                if (Directory.Exists(Path.Combine(ProjectRoot, "Packages", pkg.name)) || Directory.Exists(Path.Combine(ProjectRoot, ImportRoot, "_Packages", pkg.name))) continue;
                bool render = manifest.files.Any(f => f.StartsWith($"Packages/{pkg.name}/") && RenderExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()));
                if (!render)
                {
                    result.messages.Add(L.T("avatar.package_skipped", pkg.name, L.Join(manifest.files.Where(f => f.StartsWith($"Packages/{pkg.name}/")).Select(Path.GetFileName).Take(3))));
                    continue;
                }
                copyPackages.Add(pkg.name);
                result.packages.Add($"{pkg.name} {pkg.version}");
            }

            // 今回の書き出しで作られたもの（書き出した prefab と、NDMF のベイクの生成物）。アバターの名前で決まる場所に作られるので、
            // アバターのプロジェクトの Unity は、前に同じ名前のアバターを書き出したときと同じ GUID を付け直す。別のシーンの同じ名前のアバターを
            // 取り込むと、ワールドに元からあるもの（前のアバターの生成物）と GUID が重なるので、写すときに GUID を付け替え、参照も書き換える
            string outDir = manifest.prefab.Substring(0, manifest.prefab.LastIndexOf('/') + 1);
            // ベイクの生成物のフォルダ（ZZZ_GeneratedAssets/アバター名(Clone)）は前のベイクから残っていることがあるので、場所ではなく、書き出しを始めたあとに書かれたかで見分ける
            bool Generated(string f) => f.StartsWith(outDir) || manifest.created.Any(c => f.StartsWith(c.TrimEnd('/') + "/"))
                || File.GetLastWriteTime(Path.Combine(job.project, f)) >= job.started.AddSeconds(-2);
            var remap = new Dictionary<string, string>();
            var rewrite = new List<string>();
            foreach (string file in manifest.files)
            {
                string src = Path.Combine(job.project, file);
                if (file.StartsWith("Packages/"))
                {
                    // パッケージのものは、下でパッケージのフォルダごと写す
                    continue;
                }
                bool generated = Generated(file);
                if (!generated)
                {
                    string guid = MetaGuid(src + ".meta");
                    if (guid != null && !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)) && File.Exists(Path.Combine(ProjectRoot, AssetDatabase.GUIDToAssetPath(guid))))
                    {
                        result.skipped++;
                        continue;
                    }
                }
                // 書き出した prefab は root の直下に取り込んだ名前で（ほかのシーンの同じ名前のアバターと見分ける）、ほかは元の場所を root の下に再現する
                string dst = file == manifest.prefab ? Path.Combine(ProjectRoot, root, safe + ".prefab")
                    : Path.Combine(ProjectRoot, root, file.StartsWith(outDir) ? file.Substring(outDir.Length) : file.Substring("Assets/".Length));
                if (!generated)
                {
                    CopyWithMeta(src, dst);
                    result.copied++;
                    continue;
                }
                string srcGuid = MetaGuid(src + ".meta");
                // 取り込み直しなら前の GUID のまま（設定から外れないように）。新しく置くなら、ワールドで使われている GUID は付け替える
                string dstGuid = MetaGuid(dst + ".meta");
                if (dstGuid == null && srcGuid != null && !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(srcGuid))) dstGuid = Guid.NewGuid().ToString("N");
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
                if (File.Exists(src + ".meta"))
                {
                    string meta = File.ReadAllText(src + ".meta");
                    if (srcGuid != null && dstGuid != null && dstGuid != srcGuid)
                    {
                        meta = Regex.Replace(meta, @"^guid: [0-9a-f]{32}", "guid: " + dstGuid, RegexOptions.Multiline);
                        remap[srcGuid] = dstGuid;
                    }
                    File.WriteAllText(dst + ".meta", meta);
                }
                if (YamlExtensions.Contains(Path.GetExtension(dst).ToLowerInvariant())) rewrite.Add(dst);
                result.copied++;
            }
            // 付け替えた GUID への参照を、写した生成物の中で書き換える
            foreach (string path in rewrite)
            {
                string text = File.ReadAllText(path);
                if (!text.StartsWith("%YAML")) continue;
                string replaced = Regex.Replace(text, @"guid: ([0-9a-f]{32})", m => remap.TryGetValue(m.Groups[1].Value, out var g) ? "guid: " + g : m.Value);
                if (replaced != text) File.WriteAllText(path, replaced);
            }
            if (remap.Count > 0) result.messages.Add(L.T("avatar.guid_remapped", remap.Count));
            foreach (string pkg in copyPackages)
            {
                // シェーダーの include などが相対パスなので、フォルダの形のまま写す。スクリプトは写さない
                // （MA などツールのスクリプトがワールドのプロジェクトでコンパイルされると、アバターの SDK が無くてエラーになる）
                CopyDirectory(Path.Combine(job.project, "Packages", pkg), Path.Combine(ProjectRoot, ImportRoot, "_Packages", pkg));
            }

            File.WriteAllText(Path.Combine(ProjectRoot, root, SourceMarker), SourceKey(job, manifest));
            AssetDatabase.Refresh();
            string prefabPath = $"{root}/{safe}.prefab";
            result.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (result.prefab == null) throw new Exception(L.T("avatar.prefab_failed", prefabPath));

            var settings = MmdWorldSettings.LoadOrCreate();
            Undo.RecordObject(settings, L.T("undo.avatar_import"));
            var list = job.role == Role.Preview ? settings.previewDancers : settings.slotAvatars;
            // 取り込み直すと prefab の GUID は保つが、中の根元の fileID は書き出すたびに変わるので、設定の参照が切れる（Missing）。
            // 同じ GUID を指す切れた参照は、新しい prefab に置き換える（並び順は保つ）
            int at = RemoveStaleReferences(settings, job.role == Role.Preview ? "previewDancers" : "slotAvatars", list, prefabPath);
            if (!list.Contains(result.prefab)) list.Insert(at >= 0 ? Mathf.Min(at, list.Count) : list.Count, result.prefab);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            if (manifest.removedComponents.Count > 0)
                result.messages.Add(L.T("avatar.removed_components", L.Join(manifest.removedComponents.Select(n => n.Split('.').Last()).Distinct())));
        }

        /// <summary>取り込んだフォルダに置く、どのプロジェクトのどのファイルのどのアバターから取り込んだかの印（. で始まるので Unity は読まない）</summary>
        public const string SourceMarker = ".mmdworld-source";

        public static string SourceKey(Job job, Manifest manifest) =>
            Path.GetFullPath(job.project).TrimEnd('\\', '/') + "|" + job.candidate.file + "|" + manifest.name;

        /// <summary>
        /// 取り込む先のフォルダと prefab の名前。アバターの名前のフォルダが、ほかのところ（同じプロジェクトの別のシーンなど）から取り込んだもので埋まっていれば、
        /// シーン（か prefab）の名前を付けて分ける（衣装ごとにシーンを分けたプロジェクトでは、どのシーンのアバターも同じ名前のため）。同じところからなら上書きする。
        /// </summary>
        public static string ImportName(Job job, Manifest manifest)
        {
            string key = SourceKey(job, manifest);
            string baseName = MmdWorldLibrary.SafeName(manifest.name);
            bool Free(string n)
            {
                string dir = Path.Combine(ProjectRoot, ImportRoot, n);
                if (!Directory.Exists(dir)) return true;
                string marker = Path.Combine(dir, SourceMarker);
                return File.Exists(marker) && File.ReadAllText(marker) == key;
            }
            if (Free(baseName)) return baseName;
            string withFile = baseName + "_" + MmdWorldLibrary.SafeName(Path.GetFileNameWithoutExtension(job.candidate.file));
            if (Free(withFile)) return withFile;
            for (int i = 2; ; i++)
                if (Free(withFile + "_" + i)) return withFile + "_" + i;
        }

        /// <summary>
        /// 設定の一覧 field のうち、prefabPath と同じ GUID を指しているのに読めない（fileID が変わって切れた）ものを外す。外した最初の位置を返す（無ければ -1）。
        /// 切れた参照はオブジェクトからは GUID が分からないので、設定のファイル（YAML）の並びから読む。
        /// </summary>
        static int RemoveStaleReferences(MmdWorldSettings settings, string field, List<GameObject> list, string prefabPath)
        {
            string guid = AssetDatabase.AssetPathToGUID(prefabPath);
            string file = Path.Combine(ProjectRoot, AssetDatabase.GetAssetPath(settings));
            if (string.IsNullOrEmpty(guid) || !File.Exists(file)) return -1;
            var m = Regex.Match(File.ReadAllText(file), $@"^  {field}:\r?\n((?:  - .*\r?\n)*)", RegexOptions.Multiline);
            if (!m.Success) return -1;
            var guids = Regex.Matches(m.Groups[1].Value, @"^  - \{fileID: -?\d+(?:, guid: ([0-9a-f]{32}))?", RegexOptions.Multiline).Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            if (guids.Count != list.Count) return -1;
            int first = -1;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] != null || guids[i] != guid) continue;
                list.RemoveAt(i);
                first = i;
            }
            return first;
        }

        /// <summary>中身が YAML の、参照を書き換えられるアセット</summary>
        static readonly HashSet<string> YamlExtensions = new HashSet<string> { ".prefab", ".asset", ".mat", ".controller", ".anim", ".overridecontroller", ".mask", ".physicmaterial", ".playable" };

        /// <summary>見た目に要るファイル（これを含むパッケージだけを写す）</summary>
        static readonly HashSet<string> RenderExtensions = new HashSet<string> { ".shader", ".cginc", ".hlsl", ".shadergraph", ".shadersubgraph", ".mat", ".png", ".psd", ".tga", ".jpg", ".exr", ".fbx" };

        static string MetaGuid(string meta)
        {
            if (!File.Exists(meta)) return null;
            var m = Regex.Match(File.ReadAllText(meta), @"^guid: ([0-9a-f]{32})", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : null;
        }

        static void CopyWithMeta(string src, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, true);
            if (File.Exists(src + ".meta")) File.Copy(src + ".meta", dst + ".meta", true);
        }

        /// <summary>写さないファイル（スクリプトとその設定）。.meta は本体と同じに扱う</summary>
        static readonly HashSet<string> ScriptExtensions = new HashSet<string> { ".cs", ".asmdef", ".asmref", ".dll", ".rsp", ".so", ".dylib", ".bundle" };

        static void CopyDirectory(string src, string dst)
        {
            foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
            {
                string body = file.EndsWith(".meta") ? file.Substring(0, file.Length - 5) : file;
                if (ScriptExtensions.Contains(Path.GetExtension(body).ToLowerInvariant())) continue;
                string target = Path.Combine(dst, file.Substring(src.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
        }

        /// <summary>アバターのプロジェクトに置いた書き出し用のスクリプトと、書き出し・ベイクで増えたものを消す。</summary>
        static void CleanUp(string project, Manifest manifest)
        {
            var paths = new List<string> { ExporterDir };
            if (manifest != null) paths.AddRange(manifest.created);
            foreach (string rel in paths.Distinct())
            {
                string full = Path.Combine(project, rel);
                try
                {
                    if (Directory.Exists(full)) Directory.Delete(full, true);
                    if (File.Exists(full + ".meta")) File.Delete(full + ".meta");
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[MmdWorld] " + L.T("avatar.cleanup_failed", rel, e.Message));
                }
            }
        }
    }
}
