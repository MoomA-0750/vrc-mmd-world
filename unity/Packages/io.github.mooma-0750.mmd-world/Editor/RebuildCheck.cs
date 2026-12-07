using System.Linq;
using MmdWorld.L10n;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// 土台を新しくしたあと組み立て直していないワールドは、画面の文言が入っておらず空になるので、ビルド・アップロードを止める。
    /// </summary>
    public sealed class RebuildCheck : IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder => 0;

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            if (requestedBuildType != VRCSDKRequestedBuildType.Scene || !Object.FindObjectsOfType<DanceSystem>(true).Any(MissingTexts)) return true;
            Debug.LogError("[MmdWorld] " + L.T("build.rebuild_required"));
            if (!Application.isBatchMode) EditorUtility.DisplayDialog(L.T("build.rebuild_required_title"), L.T("build.rebuild_required"), L.T("common.ok"));
            return false;
        }

        /// <summary>画面の文言が足りないか（前の版の土台で組み立てたシーン）。</summary>
        public static bool MissingTexts(DanceSystem system)
        {
            int count = typeof(DanceSystem).GetFields().Count(f => f.IsLiteral && f.Name.StartsWith("T_"));
            return system.textsJa == null || system.textsJa.Length < count || system.textsEn == null || system.textsEn.Length < count;
        }
    }
}
