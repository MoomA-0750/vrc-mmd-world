using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// 土台の版と、土台を新しくしたときの後始末（CHANGELOG.md の「更新のしかた」）。
    /// - 版: 土台を書き出すときの名前と、組み立てたワールドのログに出す。マネージャーは、組み立てたときの版と今の版が違えば組み立て直しを促す
    /// - 古いファイル: 書き出した土台には、その版の土台のファイルの一覧（ManifestPath）を入れる。.unitypackage の Import はファイルを足すか上書きするだけで、
    ///   新しい版で消したファイルは残る（古いスクリプトが残ると、名前がぶつかってコンパイルできないことがある）。一覧に無い土台のフォルダのファイルを、マネージャーから消せる
    /// - 設定: MmdWorldSettings.dataVersion が古ければ、読み込むときに MmdWorldSettings.Migrate が今の形に移す
    /// </summary>
    public static class MmdWorldVersion
    {
        /// <summary>
        /// 土台の版（major.minor.patch）。作る人のワールドに影響する変更（設定・シーンの作り・土台のフォルダの中身・曲の扱い）をしたら上げ、CHANGELOG.md に「更新のしかた」を書く。
        /// 組み立て直すだけで済む変更は patch か minor、作る人の手作業が要る変更は major を上げる
        /// </summary>
        public const string Version = "0.2.0";

        /// <summary>書き出した土台に入れる、その版の土台のファイルの一覧。開発用のリポジトリには置かない（置くと、あとから足したファイルが古いファイルに見える）</summary>
        public const string ManifestPath = "Assets/MmdWorld/Editor/FrameworkManifest.txt";

        /// <summary>土台のフォルダにある全ファイル（.meta を除く、Assets からのパス）。</summary>
        public static List<string> FrameworkFiles()
        {
            return MmdWorldExport.FrameworkFolders
                .Where(AssetDatabase.IsValidFolder)
                .SelectMany(folder => AssetDatabase.FindAssets("", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath))
                .Where(p => !AssetDatabase.IsValidFolder(p) && p != ManifestPath)
                .Distinct()
                .OrderBy(p => p)
                .ToList();
        }

        /// <summary>一覧（1行目は版、2行目から土台のファイル）を書く。</summary>
        public static void WriteManifest(string path, IEnumerable<string> files)
        {
            File.WriteAllLines(path, new[] { "version " + Version }.Concat(files));
            // GUID は版をまたいで同じにする（違うと、Import したときに前の版の一覧と別のファイルになり、名前を変えて2つ並ぶ）
            File.WriteAllText(path + ".meta", "fileFormatVersion: 2\nguid: " + ManifestGuid + "\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
        }

        const string ManifestGuid = "6d6d64776f726c646d616e6966657374";

        /// <summary>一覧の版（一覧が無ければ null）。</summary>
        public static string ManifestVersion()
        {
            if (!File.Exists(ManifestPath)) return null;
            var first = File.ReadLines(ManifestPath).FirstOrDefault() ?? "";
            return first.StartsWith("version ") ? first.Substring(8).Trim() : "";
        }

        /// <summary>
        /// 土台のフォルダにあるのに、一覧に無いファイル（前の版の土台で、今の版では消したもの）。一覧が無ければ（開発用のリポジトリ）空。
        /// 土台のフォルダには作る人のファイルを置かない決まりなので、ここに出たものは消してよい。
        /// </summary>
        public static List<string> StaleFiles()
        {
            if (!File.Exists(ManifestPath)) return new List<string>();
            var listed = new HashSet<string>(File.ReadLines(ManifestPath).Skip(1).Select(l => l.Trim()).Where(l => l.Length > 0));
            return FrameworkFiles().Where(p => !listed.Contains(p)).ToList();
        }

        /// <summary>古いファイルを消す。消した数を返す。</summary>
        public static int DeleteStaleFiles()
        {
            var stale = StaleFiles();
            foreach (var p in stale)
            {
                Debug.Log("[MmdWorld] 前の版の土台のファイルを消す: " + p);
                AssetDatabase.DeleteAsset(p);
            }
            return stale.Count;
        }

        /// <summary>組み立てたときの土台の版が今の版と違うか（組み立てていなければ false）。</summary>
        public static bool NeedsRebuild(MmdWorldSettings settings)
        {
            return !string.IsNullOrEmpty(settings.builtFrameworkVersion) && settings.builtFrameworkVersion != Version;
        }
    }
}
