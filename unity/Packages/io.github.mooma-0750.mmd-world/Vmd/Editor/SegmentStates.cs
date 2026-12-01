using System.Linq;
using UnityEditor.Animations;
using UnityEngine;

namespace MmdWorld.Vmd
{
    /// <summary>
    /// ステーション用の、曲の途中（区切りの時刻）から踊り始める Controller のステートを作る。
    /// 開始位置をステートの cycleOffset に持たせると、VRChat のステーションでは座るたびにクリップの頭から始まった（2026-11-17 に仮想の VR で確かめた）。
    /// そこで、「Start」ステートから踊りの「Dance」ステートへ、すぐに移る遷移を置き、遷移の offset（移った先の開始位置）で頭出しする。
    /// 移るのは Start に入って 0.005 秒たったあとの最初のフレームで、そのフレームの分（約 0.01 秒）だけ遅れて始まる。
    /// 作り方を変えたら WorldBuilder の Reuse.Version を上げる（上げないと、組み立て直しても前に作った Controller を使い回す）。
    /// </summary>
    public static class SegmentStates
    {
        public const string StartState = "Start";
        public const string DanceState = "Dance";

        /// <summary>sm に Start → Dance を作り、Start を最初のステートにする。normalizedStart はクリップの長さを 1 とした開始位置。Dance を返す。</summary>
        public static AnimatorState Build(AnimatorStateMachine sm, Motion clip, float normalizedStart)
        {
            // Start にも同じクリップを置く（Start にいる最初の1フレームが T ポーズにならないように。開始位置は cycleOffset でも合わせておく）
            var start = sm.AddState(StartState);
            start.writeDefaultValues = false;
            start.motion = clip;
            start.cycleOffset = Mathf.Clamp01(normalizedStart);
            var dance = sm.AddState(DanceState);
            dance.motion = clip;
            dance.writeDefaultValues = false;
            dance.cycleOffset = 0f;
            var go = start.AddTransition(dance);
            go.hasExitTime = true;
            // 時刻がちょうど 0 だと「過ぎた」ことにならず移らないので、Start に入って 0.005 秒たったら移る
            float length = clip is AnimationClip c && c.length > 0f ? c.length : 1f;
            go.exitTime = 0.005f / length;
            go.hasFixedDuration = true;
            go.duration = 0f;
            go.offset = Mathf.Clamp01(normalizedStart);
            sm.defaultState = start;
            return dance;
        }

        /// <summary>Build で作った Controller の踊りのステート（無ければ最初のステート）。</summary>
        public static AnimatorState Dance(AnimatorController controller)
        {
            var sm = controller.layers[0].stateMachine;
            var dance = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == DanceState);
            return dance != null ? dance : sm.defaultState;
        }

        /// <summary>Build で作った Controller の開始位置（クリップの長さを 1 とした値）。</summary>
        public static float NormalizedStart(AnimatorController controller)
        {
            var sm = controller.layers[0].stateMachine;
            var start = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == StartState);
            var go = start != null ? start.transitions.FirstOrDefault() : null;
            return go != null ? go.offset : Dance(controller).cycleOffset;
        }
    }
}
