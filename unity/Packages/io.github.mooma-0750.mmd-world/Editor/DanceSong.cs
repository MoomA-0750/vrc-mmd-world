using System.Collections.Generic;
using UnityEngine;

namespace MmdWorld.EditorTools
{
    /// <summary>1 曲ぶんの設定。これを置いてから「MMD World/Build World」を実行すると、ステーションやボタンに反映される。</summary>
    [CreateAssetMenu(menuName = "MMD World/Song", fileName = "NewDanceSong")]
    public sealed class DanceSong : ScriptableObject
    {
        public string title;
        /// <summary>.vmd を取り込んだ AnimationClip（複数人のモーションなら1人目のパート）</summary>
        public AnimationClip motion;
        /// <summary>複数人のモーションの、2人目以降のパート（.vmd を取り込んだ AnimationClip）。枠1 が motion、枠2 がここの1つ目…と順に踊ります。立ち位置はモーションに入っている位置です（ステージの中央が原点）</summary>
        public List<AnimationClip> parts = new List<AnimationClip>();
        /// <summary>複数人のモーションの、パートごとの立ち位置のずれ（メートル。x: 踊る人から見て右、z: 前＝客席の方。y は使わない）。0 番目が motion（1人目）、1 番目が parts の1つ目…。配布物の立ち位置がきれいに合っていないときに調整します</summary>
        public List<Vector3> partOffsets = new List<Vector3>();
        /// <summary>表情だけの .vmd を取り込んだ AnimationClip（配布物で表情が別になっているとき）。組み立てのとき、モーションの表情をこれで上書きします</summary>
        public AnimationClip face;
        public AudioClip audio;
        /// <summary>音をモーションより何秒遅らせるか（音が早いときは +）</summary>
        public float audioOffset;
        /// <summary>並び順（小さいほど先）</summary>
        public int order;
        /// <summary>シーク・範囲再生の区切りの間隔（秒）。区切りの時刻から踊りを始め直すため、細かいほど Controller が増えます</summary>
        public float seekStep = 10f;
        /// <summary>区切りの時刻（秒）を直接指定します（フレーズの頭など）。空のときは seekStep ごとに区切ります。0 秒は必ず入ります</summary>
        public List<float> seekPoints = new List<float>();

        public string DisplayTitle => string.IsNullOrEmpty(title) ? name : title;
    }
}
