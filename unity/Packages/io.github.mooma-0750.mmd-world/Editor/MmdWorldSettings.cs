using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MmdWorld.EditorTools
{
    /// <summary>
    /// ワールド全体の設定。マネージャーのウィンドウで編集し、「ワールドを組み立てる」がこれを読む。
    /// 曲は1曲ずつ DanceSong に持つ（ここには入れない）。
    /// </summary>
    public sealed class MmdWorldSettings : ScriptableObject
    {
        public const string AssetPath = "Assets/MmdWorld/Settings.asset";

        [Tooltip("踊る人の枠の数")]
        [Range(1, 16)] public int slotCount = 4;

        [Tooltip("再生を押してから始まるまでの秒数")]
        [Range(0f, 10f)] public float countdownSeconds = 3f;

        [Tooltip("お手本として舞台で踊らせる Humanoid のモデル。空のときは付属の人形が踊ります")]
        public List<GameObject> previewDancers = new List<GameObject>();

        [Tooltip("ワールドに入れて、人と同じ枠で踊らせるアバター（Humanoid のモデルや VRChat のアバターの prefab）。どの枠で踊らせるかは、ワールドの中でパネルの左の一覧から選びます")]
        public List<GameObject> slotAvatars = new List<GameObject>();

        [Tooltip("VR で踊っているとき、頭も踊りに合わせるか（既定はオン）。今は、オンにすると振り付けの頭の動きで視点も揺れます。オフにすると、頭（視点）はヘッドセットのまま、体だけ踊ります")]
        public bool vrHeadFollowsDance = true;

        [Tooltip("踊っている間、アバターの FX レイヤーを止めて、MMD の表情を出すか（既定はオフ）。FX が表情を上書きするアバターでも表情が動きます。FX にある服の切り替えなども、踊っている間は止まります。（ワールドからは戻せません。ほかの人の手元では、降りたあとも FX が止まったままになり、ジェスチャーの表情や服の切り替えが見えなくなります。着替え直すまで戻りません）")]
        public bool faceOverFx = false;

        [Tooltip("踊っている間も、スティック・WASD で自分の枠ごと動き、動いた先で踊り続けられるようにするか（既定はオフ）。動いた分は全員に同期され、VR の視点も一緒に動きます")]
        public bool driveWhileDancing = false;

        [Tooltip("踊りながら動く速さ（メートル/秒）")]
        [Range(0.2f, 4f)] public float driveSpeed = 1.5f;

        [Tooltip("踊りながら、枠の位置からどこまで離れられるか（メートル）")]
        [Range(0.5f, 10f)] public float driveRadius = 4f;

        [Tooltip("組み立てのとき、まだ曲になっていない .vmd を autoAddFolder の下から探して、曲を自動で作るか。オフにすると、マネージャーで追加した曲だけになります")]
        public bool autoAddSongs;

        [Tooltip("autoAddSongs で .vmd を探すフォルダ（このフォルダの下だけを探します）")]
        public string autoAddFolder = "Assets/MmdWorld/Songs";

        [Tooltip("マネージャーで削除した曲のモーション。autoAddSongs がオンでも、これは曲に戻しません")]
        public List<AnimationClip> ignoredMotions = new List<AnimationClip>();

        [Tooltip("着替え用の台に置くアバターの ID（avtr_...）。VRChat にアップロード済みで、公開（Public）のアバターだけが使えます")]
        public List<string> pedestalAvatarIds = new List<string>();

        /// <summary>設定の形の版。項目の名前や意味を変えたら上げ、Migrate に前の形から移す処理を足す（名前だけ変えるなら [FormerlySerializedAs] でもよい）</summary>
        public const int CurrentDataVersion = 1;

        [Tooltip("この設定のデータのバージョン（土台が読み込むときに今の形に移します。手で変更しないでください）")]
        public int dataVersion;
        [Tooltip("最後にワールドを組み立てたときの土台のバージョン。現在のバージョンと違うと、マネージャーが組み立て直しを促します（手で変更しないでください）")]
        public string builtFrameworkVersion = "";

        public static MmdWorldSettings LoadOrCreate()
        {
            var settings = AssetDatabase.LoadAssetAtPath<MmdWorldSettings>(AssetPath);
            if (settings != null)
            {
                if (settings.dataVersion < CurrentDataVersion) settings.Migrate();
                return settings;
            }
            settings = CreateInstance<MmdWorldSettings>();
            settings.dataVersion = CurrentDataVersion;
            AssetDatabase.CreateAsset(settings, AssetPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        /// <summary>
        /// 前の版の土台で作った設定を、今の形に移す（土台を新しくしたワールドで、設定を作り直さずに済むように）。
        /// 版ごとの移し方を、古い順に足していく。
        /// </summary>
        public void Migrate()
        {
            int from = dataVersion;
            // 0 → 1: 版を持つ前の設定。項目はそのまま使える
            if (dataVersion < 1) dataVersion = 1;
            if (dataVersion == from) return;
            Debug.Log($"[MmdWorld] 設定を前の形（{from}）から今の形（{dataVersion}）に移した");
            if (!AssetDatabase.Contains(this)) return;
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
        }
    }
}
