using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRCStation = VRC.SDK3.Components.VRCStation;
using VRCAvatarPedestal = VRC.SDK3.Components.VRCAvatarPedestal;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace MmdWorld
{
    /// <summary>
    /// 曲の選択・再生・停止・シーク・範囲再生をみんなでそろえる。
    /// 同期するのは「どの曲か」「再生中か」「曲の 0 秒がサーバー時刻のいつか」「範囲とループ」「シークの回数」だけで、
    /// 音・お手本・ワールドのアバター・自分の踊り・ステーションの動きは、各自の手元で時刻から合わせる。
    ///
    /// ステーションのアニメーションは座った瞬間に先頭から始まり、途中へ飛ばせない。そこで曲を区切り（既定 10 秒ごと）に分け、
    /// 区切りの時刻から始まる Controller を区切りごとに用意しておく。区切りをまたぐたびに、全員の手元で枠のステーションの Controller を
    /// その区切りのものにそろえ、まだ座っていない踊り手（シークした直後や、途中から枠に入った人）はそこで座る。
    /// シークは、目的の区切りの少し手前へ時刻を飛ばして踊り手をいったん降ろし、区切りをまたいだところで座り直させる。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class DanceSystem : UdonSharpBehaviour
    {
        [Header("曲（ワールドを組み立てるメニューが入れる）")]
        public string[] songTitles;
        public AudioClip[] songAudio;
        [Tooltip("モーションの長さ（秒）")]
        public float[] songLengths;
        [Tooltip("音をモーションより何秒遅らせるか")]
        public float[] audioOffsets;

        [Header("場所")]
        public DanceSlot[] slots;
        public AudioSource audioSource;
        [Tooltip("お手本の人形。ステート名は Idle と Song0, Song1, ...")]
        public Animator[] previewDancers;
        public Text titleText;
        public Text statusText;
        [Tooltip("手元のタブレットの曲名と状態（パネルと同じものを出す）")]
        public Text tabletTitleText;
        public Text tabletStatusText;
        public DanceTablet tablet;
        [Tooltip("操作の権限（無ければ誰でも操作できる）")]
        public DancePermissions permissions;
        [Tooltip("再生位置・範囲・区切りを示すバー（パネルとタブレット）")]
        public DanceSeekBar[] seekBars;
        [Tooltip("降りる前に座り直す、トラッキングを元に戻すだけの Controller（VRC Animator Tracking Control で全身を Tracking にする）。無ければそのまま降りる。1つだけの変数だと VRChat で読み込めなかったので配列（先頭を使う）")]
        public RuntimeAnimatorController[] restoreControllers;
        [Tooltip("トラッキングを戻す Controller に座ってから降りるまでの秒数")]
        public float restoreSeconds = 0.5f;

        [Header("操作の画面の一覧（ワールドを組み立てるメニューが入れる）")]
        [Tooltip("同じ画面がいくつあるか（手元のタブレットと舞台の横のパネル）。下の一覧は、1ページぶんの行をこの数だけ続けて並べたもの")]
        public int uiCopies = 1;
        [Tooltip("中央の上の、枠の列のボタンの文字（1ページぶん × uiCopies）。「空き」を押すとそこで踊る")]
        public Text[] slotTexts;
        [Tooltip("右の、曲の一覧の行の文字（1ページぶん × uiCopies）")]
        public Text[] songRowTexts;
        [Tooltip("左の、モデル（ワールドのアバター）の一覧の行の文字（1ページぶん × uiCopies）。押してから枠を押すと、その枠に置く")]
        public Text[] modelRowTexts;
        public Text[] songListHeaders;
        public Text[] modelListHeaders;
        [Tooltip("DanceButton が押したボタンの番号を入れる")]
        public int pressedArgument;
        public Color listTextColor = Color.white;
        public Color listCurrentColor = new Color(1f, 0.8f, 0.3f);
        public Color listAvatarColor = new Color(0.8f, 0.65f, 1f);
        public Color listDisabledColor = new Color(0.55f, 0.55f, 0.6f);

        [Header("その場で踊る")]
        [Tooltip("「その場で踊る」の切り替えボタンの文字（今の状態を出す）")]
        public Text[] inPlaceLabels;

        [Tooltip("組み立てた土台の版（ワールドを組み立てるメニューが入れる）。入ったときにログに出す")]
        public string frameworkVersion = "";

        [Header("踊りながら動く")]
        [Tooltip("踊っている間、スティック・WASD で自分の枠（ステーションの親）ごと動けるようにする。前は、VR では頭の向き、デスクトップでは枠の向き")]
        public bool driveWhileDancing = false;
        [Tooltip("動く速さ（メートル/秒）")]
        public float driveSpeed = 1.5f;
        [Tooltip("枠の位置からどこまで離れられるか（メートル）")]
        public float driveRadius = 4f;
        [Tooltip("VR: シーク・ループのつなぎ目・「その場」の切り替えで座り直したとき、VRChat が視点をステーションに合わせ直して飛ばした分だけ枠をずらし、視点を座り直す前の場所に戻す" +
                 "（歩いた分や OVR Advanced Settings の Space Drag で動いた分が消えないように）")]
        public bool keepPlayspaceOffset = true;
        [Tooltip("座り直したあとに視点がこれ以上（メートル、水平）飛んでいたときだけ戻す")]
        public float playspaceOffsetMin = 0.1f;

        [Header("区切り（ワールドを組み立てるメニューが入れる）")]
        [Tooltip("全曲ぶんをつなげた、区切りの時刻（秒）と、その時刻から始まるステーション用の Controller")]
        public float[] segmentTimes;
        [Tooltip("トラック（曲 × パート）× 区切りの Controller。トラック t の区切り k は segmentControllers[trackSegmentStart[t] + k]")]
        public RuntimeAnimatorController[] segmentControllers;
        [Tooltip("segmentControllers と同じ並びの、移動を抜いたクリップの Controller（「その場」の枠が使う）")]
        public RuntimeAnimatorController[] inPlaceControllers;
        public int[] trackSegmentStart;
        [Tooltip("遅れを取り戻す版: segmentControllers の区切りごとに、区切りの時刻から catchUpStep 秒ずつ先から始まる Controller（catchUpVariants - 1 個ずつ並ぶ）")]
        public RuntimeAnimatorController[] lagControllers;
        public RuntimeAnimatorController[] lagInPlaceControllers;
        public float catchUpStep = 0.25f;
        [Tooltip("遅れを取り戻す版の数（0 秒の版を含む）")]
        public int catchUpVariants = 1;

        [Header("複数人のモーション（ワールドを組み立てるメニューが入れる）")]
        [Tooltip("曲ごとの、最初のトラックの番号とパートの数。1人の曲はパート1つ")]
        public int[] songPartStart;
        public int[] songPartCount;
        [Tooltip("トラックごとの名前（.vmd のファイル名）と長さ（秒）")]
        public string[] trackNames;
        public float[] trackLengths;
        [Tooltip("複数人のモーションの立ち位置の原点（ステージの中央）。パートが2つ以上の曲では、全員この点からの位置で踊る")]
        public Transform stageOrigin;
        [Tooltip("トラックごとの立ち位置のずれ（メートル。x: 踊る人から見て右、z: 前＝客席の方）。複数人のモーションで、配布物の立ち位置が合っていないときに直す")]
        public Vector3[] trackOffsets;
        [Tooltip("曲ごとの、区切りの始まりの位置と数")]
        public int[] segmentStart;
        public int[] segmentCount;
        [Tooltip("シークしたとき、目的の区切りのこの秒数だけ手前から流す（Controller の差し替えが全員に届いてから座り直すため）")]
        public float seekPreroll = 0.5f;
        [Tooltip("プレビューの音量（自分の手元だけ）")]
        public float previewVolume = 0.4f;

        [Header("枠で踊らせるアバター（ワールドに入れたもの）")]
        [Tooltip("1体ずつ置いたアバター。枠に割り当てられたときだけ、その枠に出て踊る。ステート名は Idle と Song0, Song1, ...")]
        public Animator[] slotAvatars;
        public string[] slotAvatarNames;

        [Header("調整")]
        public float countdownSeconds = 3f;
        [Tooltip("区切りをまたいでからこの秒数までなら、座って踊りに入る（遅れた分は、遅れを取り戻す版の Controller で合わせる）")]
        public float lateSeatWindow = 1.1f;
        [Tooltip("音がこの秒数以上ずれたら合わせ直す")]
        public float audioResyncThreshold = 0.15f;
        [Tooltip("0 より大きいと、入ってからこの秒数後に自分で枠1に入って再生する。Build & Test の自動確認用で、普段は 0")]
        public float autoTestDelay = 0f;
        [Tooltip("自動確認で、踊る前に着替える台（空なら着替えない）。終わったら autoTestRestorePedestal のアバターに戻す。" +
            "台のアバターは実行中に差し替えると読み込みが間に合わず前のアバターのまま着替えてしまうので、ビルドのときに ID を入れておく")]
        public VRCAvatarPedestal autoTestPedestal;
        public VRCAvatarPedestal autoTestRestorePedestal;
        [Tooltip("自動確認で、見る側のクライアントが立つ場所（枠1の正面）")]
        public Transform autoTestViewPoint;
        [Tooltip("自動確認の流れ。0: 再生とシーク　1: プレビュー・範囲再生・ループ・途中からの参加　2: 手元のタブレット　3: 踊りながら動く　4: 操作の権限")]
        public int autoTestScenario = 0;

        [Tooltip("座っている間、視点（頭のトラッキング）とアバターの頭の、ステーションから見た位置を 0.5 秒ごとにログに出す（仮想の VR で、視点が揺れるかを測る。DevCommands の BuildAndTestVR が入れる）")]
        public bool logView;
        float _nextViewLog;

        bool _autoTestSwitched;

        [UdonSynced] int _songIndex;
        [UdonSynced] bool _playing;
        /// <summary>曲の 0 秒にあたるサーバー時刻。シークはこれをずらす</summary>
        [UdonSynced] double _startTime;
        /// <summary>範囲の開始・終了の区切りの番号。終了が -1 なら曲の終わりまで</summary>
        [UdonSynced] int _rangeStart;
        [UdonSynced] int _rangeEnd = -1;
        [UdonSynced] bool _loop;
        /// <summary>シークするたびに増やす。受け取った側は、これが変わったら踊り手を降ろして座り直させる</summary>
        [UdonSynced] int _seekSeq;

        /// <summary>お手本の、組み立てたときの置き場所</summary>
        Vector3[] _previewBase;
        VRCStation _localStation;
        /// <summary>トラッキングを戻すために座り直したステーション（restoreSeconds 後に降りる）</summary>
        VRCStation _restoreStation;
        /// <summary>シークを受けたあと、次に区切りをまたいだところで、もう一方のステーションへ乗り換える</summary>
        bool _switchPending;
        /// <summary>座り直す直前の、ワールドでの視点（頭のトラッキング）の位置。座り直したあと視点がここから飛んでいたら、その分だけ枠をずらして戻す（keepPlayspaceOffset）</summary>
        Vector3 _preSeatHead;
        bool _seatCorrecting;
        int _seatChecks;
        /// <summary>前に測った、視点が飛んだ分（2回続けて同じだけ飛んでいたら戻す。座った直後の一瞬だけ違う値が出ることがあるため）</summary>
        Vector3 _lastSeatJump;
        bool _previewStarted;
        int _currentSegment = -2;
        int _handledSeekSeq;
        bool _localPreview;
        float _localPreviewStart;
        float _audioVolume = 1f;
        float _moveX;
        float _moveY;
        /// <summary>自分が「その場で踊る」を選んでいるか（枠に入ったとき・切り替えたときに枠へ入れる）</summary>
        bool _preferInPlace;
        int _songPage;
        int _modelPage;
        int _slotPage;
        /// <summary>左の一覧で選んだ、次に押した枠に置くワールドのアバター（-1 なら無し）</summary>
        int _armedAvatar = -1;
        bool _japanese;
        bool _languageRead;
        /// <summary>自動確認で入れる、スティックを倒したことにする入力</summary>
        Vector2 _autoMove;

        // ---- 画面の文言（VRChat の言語が日本語なら日本語、それ以外は英語。人ごとに手元で出すだけで、同期しない） ----

        // 名前の T_ より後ろが辞書（Localization の ja.json・en.json）のキー world.<名前>。組み立て（WorldBuilder）が textsJa・textsEn をこの番号の順に入れる
        public const int T_play = 0;
        public const int T_stop = 1;
        public const int T_seek_back = 2;
        public const int T_seek_forward = 3;
        public const int T_preview = 4;
        public const int T_loop = 5;
        public const int T_in_place_on = 6;
        public const int T_in_place_off = 7;
        public const int T_close = 8;
        public const int T_range_start_back = 9;
        public const int T_range_start_forward = 10;
        public const int T_range_end_back = 11;
        public const int T_range_end_forward = 12;
        public const int T_hint = 13;
        public const int T_menu = 14;
        public const int T_dance_here = 15;
        public const int T_select = 16;
        public const int T_switch_list = 17;
        public const int T_open = 18;
        public const int T_open_join = 19;
        public const int T_world_avatar = 20;
        public const int T_spot = 21;
        public const int T_song = 22;
        public const int T_stopped = 23;
        public const int T_no_songs = 24;
        public const int T_no_vr_component = 25;
        public const int T_countdown = 26;
        public const int T_range = 27;
        public const int T_range_loop = 28;
        public const int T_preview_status = 29;
        public const int T_songs_header = 30;
        public const int T_song_dancers = 31;
        public const int T_no_avatars = 32;
        public const int T_choose_spot = 33;
        public const int T_models_header = 34;
        public const int T_models_header_people = 35;
        public const int T_people_header = 36;
        public const int T_default_level = 37;
        public const int T_master = 38;
        public const int T_level_manager = 39;
        public const int T_level_operator = 40;
        public const int T_level_viewer = 41;
        public const int T_denied_manage = 42;
        public const int T_denied_operate = 43;

        [HideInInspector] public string[] textsJa;
        [HideInInspector] public string[] textsEn;
        [Tooltip("言語で差し替える、決まった文言の Text と、その番号")]
        public Text[] fixedTexts;
        public int[] fixedTextIds;
        [Tooltip("言語で差し替える、Interact の表示を持つボタンと、その番号")]
        public DanceButton[] fixedButtons;
        public int[] fixedButtonIds;
        [Tooltip("確かめるときだけ使う、言語の指定（ja・en）。空なら VRChat の言語")]
        public string testLanguage = "";

        /// <summary>今の言語の文言（番号は T_...）。</summary>
        public string T(int id)
        {
            if (!_languageRead) ReadLanguage(VRCPlayerApi.GetCurrentLanguage());
            string[] texts = _japanese ? textsJa : textsEn;
            return texts != null && id >= 0 && id < texts.Length ? texts[id] : "";
        }

        void ReadLanguage(string language)
        {
            if (!string.IsNullOrEmpty(testLanguage)) language = testLanguage;
            _japanese = language != null && language.StartsWith("ja");
            _languageRead = true;
        }

        public override void OnLanguageChanged(string language)
        {
            ReadLanguage(language);
            ApplyLanguage();
        }

        /// <summary>画面の文言を今の言語にする。</summary>
        public void ApplyLanguage()
        {
            if (fixedTexts != null)
                for (int i = 0; i < fixedTexts.Length; i++)
                    if (fixedTexts[i] != null) fixedTexts[i].text = T(fixedTextIds[i]);
            if (fixedButtons != null)
                for (int i = 0; i < fixedButtons.Length; i++)
                    if (fixedButtons[i] != null) fixedButtons[i].SetInteractText(T(fixedButtonIds[i]));
            if (slots != null)
                foreach (var slot in slots)
                    if (slot != null) slot.Refresh();
            RefreshInPlaceLabels();
            ShowIdle();
        }

        void Start()
        {
            Debug.Log("[MmdWorld] 土台 " + frameworkVersion);
            if (audioSource != null) _audioVolume = audioSource.volume;
            // お手本の置き場所。複数人のモーションでは、ここに立ち位置のずれを足す
            _previewBase = new Vector3[previewDancers.Length];
            for (int i = 0; i < previewDancers.Length; i++)
                if (previewDancers[i] != null) _previewBase[i] = previewDancers[i].transform.position;
            ApplyLanguage();
            if (autoTestDelay > 0f)
            {
                // 自動確認では、入った直後から位置を記録する（ほかの人の手元でアバターが浮いて見えるかを、着替えの前から見る）
                _AutoTestLogPosition();
                SendCustomEventDelayedSeconds(nameof(_AutoTest), autoTestDelay);
            }
        }

        int _autoTestWaits;

        public void _AutoTest()
        {
            // 2つのクライアントで試すときは、見る側が入ってくるまで（2分まで）待ってから始める（遅れを取り戻す・権限の確かめは、見る側がいないと意味が無い）
            if (autoTestViewPoint != null && Networking.IsMaster && VRCPlayerApi.GetPlayerCount() < 2 && _autoTestWaits < 24)
            {
                if (_autoTestWaits == 0) Debug.Log("[MmdWorld] 自動確認: 見る側が入ってくるのを待つ");
                _autoTestWaits++;
                SendCustomEventDelayedSeconds(nameof(_AutoTest), 5f);
                return;
            }
            // 複数のクライアントで試すときは、最初に入った人だけが踊る。ほかの人は枠1の正面から見る
            if (!Networking.IsMaster)
            {
                if (autoTestViewPoint != null)
                    Networking.LocalPlayer.TeleportTo(autoTestViewPoint.position, autoTestViewPoint.rotation);
                // 途中からの参加: ループの途中で枠2に入る
                if (autoTestScenario == 1) SendCustomEventDelayedSeconds(nameof(_AutoTestViewerJoin), 63f);
                // 操作の権限: 10 秒ごとに再生を試す（マスターが初期を「見るだけ」にしたあとは断られ、管理にしてもらったあとは通る）
                if (autoTestScenario == 4)
                    for (int i = 1; i <= 9; i++) SendCustomEventDelayedSeconds(nameof(_AutoTestTryPlay), 10f * i);
                return;
            }
            if (autoTestPedestal != null)
            {
                Debug.Log("[MmdWorld] 自動確認: " + autoTestPedestal.blueprintId + " に着替える");
                autoTestPedestal.SetAvatarUse(Networking.LocalPlayer);
                _autoTestSwitched = true;
                // アバターの読み込みを待ってから踊る
                SendCustomEventDelayedSeconds(nameof(_AutoTestDance), 25f);
                return;
            }
            _AutoTestDance();
        }

        /// <summary>自動確認の間、2秒ごとに自分の位置と、枠1の踊り手の位置をログに出す（踊りながら動けるかの検証）。</summary>
        public void _AutoTestMoveForward() { _AutoTestMove(new Vector2(0f, 1f)); }
        public void _AutoTestMoveRight() { _AutoTestMove(new Vector2(1f, 0f)); }
        public void _AutoTestMoveBack() { _AutoTestMove(new Vector2(0f, -1f)); }
        public void _AutoTestMoveLeft() { _AutoTestMove(new Vector2(-1f, 0f)); }

        void _AutoTestMove(Vector2 move)
        {
            Debug.Log("[MmdWorld] 自動確認: スティック " + move.ToString("F0"));
            _autoMove = move;
            SendCustomEventDelayedSeconds(nameof(_AutoTestMoveRelease), 3f);
        }

        public void _AutoTestMoveRelease()
        {
            _autoMove = Vector2.zero;
        }

        public void _AutoTestLogPosition()
        {
            var local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return;
            string line = "[MmdWorld] 位置: 自分 " + local.GetPosition().ToString("F2") + (_localStation != null ? " 席" : " 立ち");
            var dancer = slots.Length > 0 && slots[0] != null ? slots[0].GetDancer() : null;
            if (Utilities.IsValid(dancer))
                line += " / 枠1 " + dancer.GetPosition().ToString("F2") + " 骨盤 " + dancer.GetBonePosition(HumanBodyBones.Hips).ToString("F2")
                    + " 腰の向き " + dancer.GetBoneRotation(HumanBodyBones.Hips).eulerAngles.y.ToString("F0");
            if (slots.Length > 0 && slots[0] != null) line += " / 席 " + slots[0].GetStationRoot().position.ToString("F2") + " 向き " + slots[0].GetStationRoot().eulerAngles.y.ToString("F0") + " 動かした分 " + slots[0].GetDrive().ToString("F2");
            line += " / 入力 " + _moveX.ToString("F1") + "," + _moveY.ToString("F1") + " 自動 " + _autoMove.ToString("F0")
                + " キー " + (Input.GetKey(KeyCode.W) ? "W" : "") + (Input.GetKey(KeyCode.A) ? "A" : "") + (Input.GetKey(KeyCode.S) ? "S" : "") + (Input.GetKey(KeyCode.D) ? "D" : "")
                + " 軸 " + Input.GetAxisRaw("Horizontal").ToString("F1") + "," + Input.GetAxisRaw("Vertical").ToString("F1");
            line += " / 曲 " + (_playing ? CurrentTime().ToString("F1") : "-");
            // ワールドのアバターの腰の位置（2つのクライアントで同じ時刻に同じ位置なら、踊りがそろっている）
            for (int s = 0; s < slots.Length; s++)
            {
                if (slots[s] == null || slots[s].GetAvatarIndex() < 0 || slots[s].GetAvatarIndex() >= SlotAvatarCount()) continue;
                var avatar = slotAvatars[slots[s].GetAvatarIndex()];
                if (avatar == null || !avatar.gameObject.activeInHierarchy) continue;
                var hips = avatar.GetBoneTransform(HumanBodyBones.Hips);
                line += " / ワールドのアバター 枠" + (s + 1) + " " + avatar.name + (slots[s].IsInPlace() ? "（その場）" : "") + " 腰 " + (hips != null ? hips.position.ToString("F2") : "-");
            }
            // 全員の、足元と腰の高さ（ほかの人の手元でアバターが浮いて見えるかの確かめ）
            var players = VRCPlayerApi.GetPlayers(new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()]);
            foreach (var p in players)
            {
                if (!Utilities.IsValid(p)) continue;
                line += " / 人 " + p.playerId + (p.isLocal ? "(自分)" : "") + " 足元 " + p.GetPosition().y.ToString("F2") + " 腰 " + p.GetBonePosition(HumanBodyBones.Hips).y.ToString("F2")
                    + " 目 " + p.GetAvatarEyeHeightAsMeters().ToString("F2");
            }
            Debug.Log(line);
            SendCustomEventDelayedSeconds(nameof(_AutoTestLogPosition), 2f);
        }

        /// <summary>操作の権限の確かめ（見る側）: 再生を押してみて、通ったら 4 秒後に止める。</summary>
        public void _AutoTestTryPlay()
        {
            bool allowed = permissions == null || permissions.LocalCanOperate();
            Debug.Log("[MmdWorld] 自動確認: 再生を試す（権限 " + (permissions != null ? permissions.LevelName(permissions.LevelOf(Networking.LocalPlayer)) : "なし") + "）");
            Play();
            if (allowed) SendCustomEventDelayedSeconds(nameof(_AutoTestStop), 4f);
        }

        /// <summary>操作の権限の確かめ（マスター）: 初期を「見るだけ」にする。</summary>
        public void _AutoTestDefaultViewer()
        {
            if (permissions == null) return;
            if (permissions.defaultLevel >= DancePermissions.Operator) permissions.ToggleDefault();
        }

        /// <summary>操作の権限の確かめ（マスター）: ほかの人を、見るだけ → 管理 にする（CycleLevel は 操作 → 見るだけ → 管理 の順）。</summary>
        public void _AutoTestPromoteOthers()
        {
            if (permissions == null) return;
            UpdatePlayers();
            for (int i = 0; i < _playerCount; i++)
            {
                var player = _players[i];
                if (!Utilities.IsValid(player) || player.isLocal) continue;
                for (int n = 0; n < 3 && permissions.LevelOf(player) != DancePermissions.Manager; n++) permissions.CycleLevel(player);
            }
        }

        public void _AutoTestDance()
        {
            if (autoTestScenario == 4)
            {
                Debug.Log("[MmdWorld] 自動確認: 操作の権限（初期を見るだけにし、40 秒後にほかの人を管理にする）");
                _AutoTestDefaultViewer();
                SendCustomEventDelayedSeconds(nameof(_AutoTestPromoteOthers), 40f);
                return;
            }
            if (autoTestScenario != 2 && slots.Length > 0 && slots[0] != null) slots[0].ClaimForLocal();
            // ワールドのアバターがあれば、最後の枠に置いて一緒に踊らせる（時刻のそろい方・見た目の確かめ）
            if ((autoTestScenario == 0 || autoTestScenario == 1) && SlotAvatarCount() > 0 && slots.Length > 2 && slots[slots.Length - 1] != null)
            {
                Debug.Log("[MmdWorld] 自動確認: 枠" + slots.Length + " に " + SlotAvatarName(0) + " を置く");
                slots[slots.Length - 1].SetAvatar(0);
            }
            if (autoTestScenario == 2)
            {
                // タブレットから操作する: 出す → 踊る → 再生 → 20 秒後に区切り ≫ → 35 秒後に停止 → 閉じる
                Debug.Log("[MmdWorld] 自動確認: タブレットを出して操作する");
                if (tablet != null) tablet.Toggle();
                SendCustomEventDelayedSeconds(nameof(_AutoTestTabletPlay), 3f);
                return;
            }
            if (autoTestScenario == 1)
            {
                // プレビューを 10 秒 → 範囲 0:20〜0:40・ループで再生 → 2 回ループしたら止める
                Debug.Log("[MmdWorld] 自動確認: プレビューを始める");
                TogglePreview();
                SendCustomEventDelayedSeconds(nameof(_AutoTestRangePlay), 10f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestStop), 10f + countdownSeconds + 60f + 5f);
                return;
            }
            Play();
            if (autoTestScenario == 5)
            {
                // VR で座り直したときに視点が戻されるか: 1回目のシークは枠をずらさず、2回目からずらす（頭は vrsim の台本で動かす）
                Debug.Log("[MmdWorld] 自動確認: 座り直しで視点が戻されるか（1回目のシークは枠をずらさない）");
                keepPlayspaceOffset = false;
                SendCustomEventDelayedSeconds(nameof(_AutoTestSeekForward), 23f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestKeepOffset), 30f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestSeekForward), 43f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestSeekForward), 58f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestStop), 70f);
                return;
            }
            if (autoTestScenario == 3)
            {
                // 踊りながら動く: 始まって 8 秒から、前・右・後ろ・左へ 3 秒ずつスティックを倒したことにする。35 秒で止めて降りる
                Debug.Log("[MmdWorld] 自動確認: 踊りながら枠ごと動く");
                SendCustomEventDelayedSeconds(nameof(_AutoTestMoveForward), countdownSeconds + 8f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestMoveRight), countdownSeconds + 14f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestMoveBack), countdownSeconds + 20f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestMoveLeft), countdownSeconds + 26f);
                SendCustomEventDelayedSeconds(nameof(_AutoTestStop), countdownSeconds + 35f);
                return;
            }
            // シークも試す: 始まって 20 秒で1つ先へ、35 秒で1つ前へ。48 秒で「その場」をオンにし（自分の枠とワールドのアバターの枠）、60 秒でオフに戻す
            SendCustomEventDelayedSeconds(nameof(_AutoTestSeekForward), 23f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestSeekBack), 38f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestToggleInPlace), 48f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestToggleInPlace), 60f);
        }

        public void _AutoTestToggleInPlace()
        {
            Debug.Log("[MmdWorld] 自動確認: その場を切り替える");
            ToggleInPlace();
        }

        public void _AutoTestKeepOffset()
        {
            Debug.Log("[MmdWorld] 自動確認: ここから、座り直すときに枠をずらす");
            keepPlayspaceOffset = true;
        }

        public void _AutoTestTabletPlay()
        {
            if (tablet == null) return;
            tablet.PressByName("SlotButton", 0); // 枠1（空き）で踊る
            tablet.PressByName("Play", -1);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletInPlace), 8f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletInPlace), 18f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletSeek), 23f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletStop), 38f);
        }

        /// <summary>「その場」を切り替える（8 秒でオン、18 秒でオフ。オンの間は席が動かないのを見る）</summary>
        public void _AutoTestTabletInPlace()
        {
            if (tablet != null) tablet.PressByName("ToggleInPlace", -1);
        }

        public void _AutoTestTabletSeek()
        {
            if (tablet != null) tablet.PressByName("SeekForward", -1);
        }

        public void _AutoTestTabletStop()
        {
            if (tablet == null) return;
            tablet.PressByName("Stop", -1);
            // 範囲を狭めて、シークバーの帯と再生位置（止まっているときは開始点）が動くのを見る
            tablet.PressByName("RangeStartForward", -1);
            tablet.PressByName("RangeStartForward", -1);
            tablet.PressByName("RangeEndBack", -1);
            tablet.PressByName("RangeEndBack", -1);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletLists), 4f);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletClose), 12f);
        }

        /// <summary>左の一覧でワールドのアバターの1体目を選んで枠2に置き、右の一覧で曲の1番目を選ぶ。</summary>
        public void _AutoTestTabletLists()
        {
            if (tablet == null) return;
            tablet.PressByName("ModelRowButton", 0);
            tablet.PressByName("SlotButton", 1);
            tablet.PressByName("SongRowButton", 0);
            SendCustomEventDelayedSeconds(nameof(_AutoTestTabletLog), 3f);
        }

        /// <summary>一覧と枠の列に出ている文字をログに出し、枠1 で踊るのをやめる。</summary>
        public void _AutoTestTabletLog()
        {
            string line = "[MmdWorld] パネルの一覧: 枠";
            foreach (var t in slotTexts) line += " [" + (t != null ? t.text.Replace("\n", " ") : "") + "]";
            line += " / 曲";
            foreach (var t in songRowTexts) line += " [" + (t != null ? t.text : "") + "]";
            line += " / モデル";
            foreach (var t in modelRowTexts) line += " [" + (t != null ? t.text.Replace("\n", " ") : "") + "]";
            Debug.Log(line);
            if (tablet != null) tablet.PressByName("SlotButton", 0); // 枠1 をやめる
        }

        public void _AutoTestTabletClose()
        {
            if (tablet != null) tablet.PressByName("Hide", -1);
        }

        public void _AutoTestRangePlay()
        {
            Debug.Log("[MmdWorld] 自動確認: プレビューを止め、範囲 区切り2〜4・ループで再生");
            TogglePreview();
            SetRange(2, 4);
            if (!_loop) ToggleLoop();
            Play();
        }

        public void _AutoTestStop()
        {
            Debug.Log("[MmdWorld] 自動確認: 止める");
            Stop();
        }

        public void _AutoTestViewerJoin()
        {
            Debug.Log("[MmdWorld] 自動確認: 見る側が枠2に入る（t=" + CurrentTime() + "）");
            if (slots.Length > 1 && slots[1] != null) slots[1].ClaimForLocal();
        }

        public void _AutoTestSeekForward()
        {
            Debug.Log("[MmdWorld] 自動確認: 1つ先の区切りへ");
            SeekForward();
        }

        public void _AutoTestSeekBack()
        {
            Debug.Log("[MmdWorld] 自動確認: 1つ前の区切りへ");
            SeekBack();
        }

        void RestoreAutoTestAvatar()
        {
            if (!_autoTestSwitched || autoTestRestorePedestal == null) return;
            _autoTestSwitched = false;
            Debug.Log("[MmdWorld] 自動確認: " + autoTestRestorePedestal.blueprintId + " に戻す");
            autoTestRestorePedestal.SetAvatarUse(Networking.LocalPlayer);
        }

        // ---- ボタンから呼ぶ ----

        public void NextSong()
        {
            if (!CanOperate()) return;
            if (_playing || SongCount() == 0) return;
            TakeOwnership();
            _songIndex = (_songIndex + 1) % SongCount();
            ResetRange();
            Commit();
        }

        public void PrevSong()
        {
            if (!CanOperate()) return;
            if (_playing || SongCount() == 0) return;
            TakeOwnership();
            _songIndex = (_songIndex + SongCount() - 1) % SongCount();
            ResetRange();
            Commit();
        }

        /// <summary>範囲の開始の区切りから、カウントダウンのあとに流す。</summary>
        public void Play()
        {
            if (SongCount() == 0 || !CanOperate()) return;
            _localPreview = false;
            TakeOwnership();
            _playing = true;
            _startTime = Networking.GetServerTimeInSeconds() + countdownSeconds - SegmentTime(_songIndex, _rangeStart);
            _seekSeq++;
            Debug.Log("[MmdWorld] 再生: 曲 " + _songIndex + "、区切り " + _rangeStart + " から、" + countdownSeconds + " 秒後に始まる");
            Commit();
        }

        public void Stop()
        {
            if (!CanOperate()) return;
            TakeOwnership();
            _playing = false;
            Commit();
        }

        /// <summary>1つ先の区切りへ（再生中だけ）。</summary>
        public void SeekForward()
        {
            if (!CanOperate()) return;
            SeekBy(1);
        }

        /// <summary>1つ前の区切りへ。いまの区切りに入ってすぐ（2秒以内）でなければ、いまの区切りの頭へ戻る（プレーヤーの「前へ」と同じ）。</summary>
        public void SeekBack()
        {
            if (!_playing || !CanOperate()) return;
            float t = CurrentTime();
            int k = SegmentAt(_songIndex, t);
            SeekTo(t - SegmentTime(_songIndex, k) > 2f ? k : k - 1);
        }

        void SeekBy(int delta)
        {
            if (!_playing) return;
            SeekTo(SegmentAt(_songIndex, CurrentTime()) + delta);
        }

        void SeekTo(int segment)
        {
            int last = LastSegment(_songIndex);
            segment = Mathf.Clamp(segment, 0, last);
            TakeOwnership();
            // 目的の区切りの少し手前から流す。区切りをまたいだところで、Controller を差し替えたステーションに座り直す
            _startTime = Networking.GetServerTimeInSeconds() - (SegmentTime(_songIndex, segment) - seekPreroll);
            _seekSeq++;
            Debug.Log("[MmdWorld] シーク: 区切り " + segment + "（" + FormatTime(SegmentTime(_songIndex, segment)) + "）へ");
            Commit();
        }

        // 範囲: 開始・終了を区切り単位で前後させる。終了を最後の区切りより後ろにすると「曲の終わりまで」

        public void RangeStartForward()
        {
            if (!CanOperate()) return;
            SetRange(_rangeStart + 1, _rangeEnd);
        }

        public void RangeStartBack()
        {
            if (!CanOperate()) return;
            SetRange(_rangeStart - 1, _rangeEnd);
        }

        public void RangeEndForward()
        {
            if (!CanOperate()) return;
            SetRange(_rangeStart, _rangeEnd < 0 ? -1 : _rangeEnd + 1);
        }

        public void RangeEndBack()
        {
            if (!CanOperate()) return;
            SetRange(_rangeStart, _rangeEnd < 0 ? LastSegment(_songIndex) : _rangeEnd - 1);
        }

        public void ToggleLoop()
        {
            if (!CanOperate()) return;
            TakeOwnership();
            RebaseStartTime();
            _loop = !_loop;
            Debug.Log("[MmdWorld] ループ: " + _loop);
            Commit();
        }

        void SetRange(int start, int end)
        {
            if (SongCount() == 0) return;
            int last = LastSegment(_songIndex);
            start = Mathf.Clamp(start, 0, last);
            if (end > last) end = -1;
            // 終了は開始より後ろ（同じ区切りなら、その区切りの終わりまで）
            if (end >= 0 && end <= start) end = start + 1 > last ? -1 : start + 1;
            TakeOwnership();
            RebaseStartTime();
            _rangeStart = start;
            _rangeEnd = end;
            Debug.Log("[MmdWorld] 範囲: 区切り " + start + "〜" + (end < 0 ? "終わり" : end.ToString()));
            Commit();
        }

        void ResetRange()
        {
            _rangeStart = 0;
            _rangeEnd = -1;
        }

        /// <summary>自分の手元だけで、お手本に範囲の頭から踊らせ、音を小さく流す。もう一度押すと止める。再生中は使えない。</summary>
        public void TogglePreview()
        {
            if (_playing) return;
            _localPreview = !_localPreview;
            _localPreviewStart = Time.time;
            Debug.Log("[MmdWorld] プレビュー: " + _localPreview);
            _previewStarted = false;
            if (!_localPreview) StopLocal();
            ShowIdle();
        }

        /// <summary>
        /// タブレットの「踊る / やめる」。自分が枠に入っていれば抜けて（踊っていればステーションから降りる）、
        /// 入っていなければ空いている枠（人もワールドのアバターもいない枠）に入る。再生中なら次の区切りから踊りに入る。
        /// </summary>
        public void ToggleLocalJoin()
        {
            foreach (var slot in slots)
            {
                if (slot == null || !slot.IsLocalDancer()) continue;
                slot.ReleaseIfLocal();
                LeaveLocalStation();
                return;
            }
            foreach (var slot in slots)
            {
                if (slot == null || slot.GetDancer() != null || slot.GetAvatarIndex() >= 0) continue;
                slot.ClaimForLocal();
                return;
            }
        }

        // ---- 手元のパネルの一覧（枠の列・左のモデル・右の曲） ----

        /// <summary>一覧の1ページの行数（rows は、同じ画面の数 uiCopies だけ1ページぶんを続けて並べたもの）。</summary>
        int PerPage(Text[] rows)
        {
            return rows == null ? 0 : Mathf.Max(1, rows.Length / Mathf.Max(1, uiCopies));
        }

        int Pages(int count, Text[] rows)
        {
            int per = PerPage(rows);
            return Mathf.Max(1, (count + per - 1) / per);
        }

        /// <summary>
        /// 枠の列の pressedArgument 番目を押した。左の一覧でアバターを選んでいれば、そこに置く。
        /// そうでなければ、空きなら自分がそこで踊り、自分の枠ならやめ、ワールドのアバターの枠ならアバターを外す。
        /// </summary>
        public void SlotButton()
        {
            int index = _slotPage * PerPage(slotTexts) + pressedArgument;
            if (pressedArgument < 0 || index >= slots.Length || slots[index] == null) return;
            var slot = slots[index];
            if (_armedAvatar >= 0)
            {
                if (!CanOperate()) { _armedAvatar = -1; RefreshLists(); return; }
                if (!slot.HasDancer())
                {
                    Debug.Log("[MmdWorld] パネル: 枠" + (index + 1) + " に " + SlotAvatarName(_armedAvatar) + " を置く");
                    slot.SetAvatar(_armedAvatar);
                }
                _armedAvatar = -1;
            }
            else if (slot.IsLocalDancer())
            {
                Debug.Log("[MmdWorld] パネル: 枠" + (index + 1) + " で踊るのをやめる");
                slot.ReleaseIfLocal();
                LeaveLocalStation();
            }
            else if (slot.GetAvatarIndex() >= 0)
            {
                if (!CanOperate()) return;
                Debug.Log("[MmdWorld] パネル: 枠" + (index + 1) + " のアバターを外す");
                slot.SetAvatar(-1);
            }
            else if (!slot.HasDancer())
            {
                Debug.Log("[MmdWorld] パネル: 枠" + (index + 1) + " で踊る");
                slot.ClaimForLocal();
            }
            RefreshLists();
        }

        public void SlotPageNext() { _slotPage = (_slotPage + 1) % Pages(slots.Length, slotTexts); RefreshLists(); }
        public void SlotPagePrev() { int n = Pages(slots.Length, slotTexts); _slotPage = (_slotPage + n - 1) % n; RefreshLists(); }

        /// <summary>右の曲の一覧の pressedArgument 行目を選ぶ（再生中は変えない）。</summary>
        public void SongRowButton()
        {
            int index = _songPage * PerPage(songRowTexts) + pressedArgument;
            Debug.Log("[MmdWorld] パネル: 曲 " + index);
            if (_playing || pressedArgument < 0 || index >= SongCount() || index == _songIndex || !CanOperate()) return;
            TakeOwnership();
            _songIndex = index;
            ResetRange();
            Commit();
        }

        public void SongPageNext() { _songPage = (_songPage + 1) % Pages(SongCount(), songRowTexts); RefreshLists(); }
        public void SongPagePrev() { int n = Pages(SongCount(), songRowTexts); _songPage = (_songPage + n - 1) % n; RefreshLists(); }

        /// <summary>左のモデルの一覧の pressedArgument 行目を選ぶ（次に押した枠に置く）。同じものをもう一度押すと選ぶのをやめる。</summary>
        public void ModelRowButton()
        {
            if (_peopleMode)
            {
                PeopleRowButton();
                return;
            }
            int index = _modelPage * PerPage(modelRowTexts) + pressedArgument;
            if (pressedArgument < 0 || index >= SlotAvatarCount()) return;
            _armedAvatar = _armedAvatar == index ? -1 : index;
            Debug.Log("[MmdWorld] パネル: 置くアバター " + (_armedAvatar >= 0 ? SlotAvatarName(_armedAvatar) : "なし"));
            RefreshLists();
        }

        public void ModelPageNext() { _modelPage = (_modelPage + 1) % Pages(LeftCount(), modelRowTexts); RefreshLists(); }
        public void ModelPagePrev() { int n = Pages(LeftCount(), modelRowTexts); _modelPage = (_modelPage + n - 1) % n; RefreshLists(); }

        // ---- 左の一覧の「人と権限」 ----

        /// <summary>左の一覧に、モデルの代わりに人と権限を出しているか（自分の手元だけ）</summary>
        bool _peopleMode;
        VRCPlayerApi[] _players = new VRCPlayerApi[100];
        int _playerCount;

        /// <summary>左の一覧の見出しを押した: モデルと「人と権限」を切り替える。</summary>
        public void ToggleLeftList()
        {
            _peopleMode = !_peopleMode && permissions != null;
            _modelPage = 0;
            _armedAvatar = -1;
            RefreshLists();
        }

        /// <summary>左の一覧の行の数（人と権限なら、先頭の「初期」の行と人の数）。</summary>
        int LeftCount()
        {
            if (!_peopleMode) return SlotAvatarCount();
            UpdatePlayers();
            return _playerCount + 1;
        }

        void UpdatePlayers()
        {
            _playerCount = Mathf.Min(VRCPlayerApi.GetPlayerCount(), _players.Length);
            VRCPlayerApi.GetPlayers(_players);
        }

        /// <summary>「人と権限」の行を押した。先頭は初期の権限の切り替え、ほかはその人の権限を次へ送る（管理の人だけ）。</summary>
        void PeopleRowButton()
        {
            int index = _modelPage * PerPage(modelRowTexts) + pressedArgument;
            if (pressedArgument < 0 || permissions == null) return;
            if (!permissions.LocalCanManage())
            {
                Denied(T(T_denied_manage));
                return;
            }
            UpdatePlayers();
            if (index == 0) permissions.ToggleDefault();
            else if (index - 1 < _playerCount && Utilities.IsValid(_players[index - 1])) permissions.CycleLevel(_players[index - 1]);
            RefreshLists();
        }

        /// <summary>自分が操作（再生・停止など）できるか。できなければ、パネルとタブレットにそう出す。</summary>
        bool CanOperate()
        {
            if (permissions == null || permissions.LocalCanOperate()) return true;
            Denied(T(T_denied_operate));
            return false;
        }

        void Denied(string message)
        {
            Debug.Log("[MmdWorld] 権限: " + message);
            string title = titleText != null ? titleText.text : "";
            if (titleText != null) titleText.text = title + "\n" + message;
            if (tabletTitleText != null) tabletTitleText.text = title + "\n" + message;
            SendCustomEventDelayedSeconds(nameof(_ClearDenied), 2.5f);
        }

        public void _ClearDenied()
        {
            ShowIdle();
        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            RefreshLists();
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            RefreshLists();
        }

        /// <summary>一覧と枠の列の文字を、今の曲・枠・アバターに合わせる。今のもの・選んでいるものは黄色、置けないものは灰色。</summary>
        public void RefreshLists()
        {
            if (slotTexts != null)
                for (int i = 0; i < slotTexts.Length; i++)
                {
                    var text = slotTexts[i];
                    if (text == null) continue;
                    int index = _slotPage * PerPage(slotTexts) + i % PerPage(slotTexts);
                    if (index >= slots.Length || slots[index] == null)
                    {
                        text.text = "";
                        continue;
                    }
                    var slot = slots[index];
                    string part = SongCount() > 0 ? PartNameFor(_songIndex, index) : "";
                    text.text = string.Format(T(T_spot), index + 1) + "\n" + slot.Describe() + (part != "" ? "\n" + part : "");
                    text.color = slot.IsLocalDancer() ? listCurrentColor
                        : slot.GetAvatarIndex() >= 0 ? listAvatarColor
                        : slot.HasDancer() ? listDisabledColor : listTextColor;
                }
            if (songRowTexts != null)
            {
                for (int i = 0; i < songRowTexts.Length; i++)
                {
                    var text = songRowTexts[i];
                    if (text == null) continue;
                    int index = _songPage * PerPage(songRowTexts) + i % PerPage(songRowTexts);
                    if (index >= SongCount())
                    {
                        text.text = "";
                        continue;
                    }
                    int parts = songPartCount != null && index < songPartCount.Length ? songPartCount[index] : 1;
                    text.text = (index == _songIndex ? "▶ " : "") + songTitles[index] + (parts > 1 ? string.Format(T(T_song_dancers), parts) : "");
                    text.color = index == _songIndex ? listCurrentColor : (_playing ? listDisabledColor : listTextColor);
                }
                SetTexts(songListHeaders, string.Format(T(T_songs_header), _songPage + 1, Pages(SongCount(), songRowTexts)));
            }
            if (modelRowTexts != null && _peopleMode)
            {
                RefreshPeopleRows();
            }
            else if (modelRowTexts != null)
            {
                for (int i = 0; i < modelRowTexts.Length; i++)
                {
                    var text = modelRowTexts[i];
                    if (text == null) continue;
                    int index = _modelPage * PerPage(modelRowTexts) + i % PerPage(modelRowTexts);
                    if (index >= SlotAvatarCount())
                    {
                        text.text = i % PerPage(modelRowTexts) == 0 && SlotAvatarCount() == 0 ? T(T_no_avatars) : "";
                        text.color = listDisabledColor;
                        continue;
                    }
                    text.text = SlotAvatarName(index);
                    text.color = index == _armedAvatar ? listCurrentColor : (IsSlotAvatarUsed(index, null) ? listDisabledColor : listTextColor);
                }
                SetTexts(modelListHeaders, _armedAvatar >= 0 ? T(T_choose_spot) : string.Format(T(permissions != null ? T_models_header_people : T_models_header), _modelPage + 1, Pages(SlotAvatarCount(), modelRowTexts)));
            }
        }

        /// <summary>左の一覧に、先頭の「初期」の行と、人ごとの名前と権限を出す。自分は黄色、マスターは紫。</summary>
        void RefreshPeopleRows()
        {
            UpdatePlayers();
            int per = PerPage(modelRowTexts);
            int pages = Pages(_playerCount + 1, modelRowTexts);
            if (_modelPage >= pages) _modelPage = 0;
            bool canManage = permissions.LocalCanManage();
            for (int i = 0; i < modelRowTexts.Length; i++)
            {
                var text = modelRowTexts[i];
                if (text == null) continue;
                int index = _modelPage * per + i % per;
                if (index == 0)
                {
                    text.text = string.Format(T(T_default_level), permissions.LevelName(permissions.defaultLevel));
                    text.color = canManage ? listTextColor : listDisabledColor;
                    continue;
                }
                var player = index - 1 < _playerCount ? _players[index - 1] : null;
                if (!Utilities.IsValid(player))
                {
                    text.text = "";
                    continue;
                }
                text.text = player.displayName + "\n" + (player.isMaster ? T(T_master) : permissions.LevelName(permissions.LevelOf(player)));
                text.color = player.isLocal ? listCurrentColor : player.isMaster ? listAvatarColor : (canManage ? listTextColor : listDisabledColor);
            }
            SetTexts(modelListHeaders, string.Format(T(T_people_header), _modelPage + 1, pages));
        }

        void SetTexts(Text[] texts, string value)
        {
            if (texts == null) return;
            foreach (var t in texts)
                if (t != null) t.text = value;
        }

        /// <summary>
        /// 「その場で踊る」を切り替える（タブレットから）。オンなら、振り付けの移動を抜いた踊りで、枠の位置から動かずに踊る（複数人のモーションでも隊形に入らない）。
        /// 踊っている途中なら、次の区切りで座り直して切り替える。
        /// </summary>
        public void ToggleInPlace()
        {
            _preferInPlace = !_preferInPlace;
            Debug.Log("[MmdWorld] その場で踊る: " + _preferInPlace);
            ApplyInPlace();
            if (_localStation != null) _switchPending = true;
            // ワールドのアバターの枠にも入れる（みんなの見え方が変わるので、操作の権限がある人だけ）
            if (permissions == null || permissions.LocalCanOperate())
                foreach (var slot in slots)
                    if (slot != null && slot.GetAvatarIndex() >= 0) slot.SetAvatarInPlace(_preferInPlace);
        }

        /// <summary>自分が「その場」を選んでいるか（ワールドのアバターを枠に置くとき、この選択で踊らせる）。</summary>
        public bool PrefersInPlace()
        {
            return _preferInPlace;
        }

        /// <summary>自分の枠に「その場で踊る」を入れ、ボタンの文字を今の状態にする。</summary>
        public void ApplyInPlace()
        {
            foreach (var slot in slots)
                if (slot != null && slot.IsLocalDancer()) slot.SetLocalInPlace(_preferInPlace);
            RefreshInPlaceLabels();
        }

        void RefreshInPlaceLabels()
        {
            if (inPlaceLabels == null) return;
            foreach (var label in inPlaceLabels)
                if (label != null) label.text = T(_preferInPlace ? T_in_place_on : T_in_place_off);
        }

        /// <summary>自分が取っている枠を全部空ける（別の枠を取るときに DanceSlot から呼ぶ）。</summary>
        public void ReleaseLocalSlots()
        {
            foreach (var slot in slots)
                if (slot != null) slot.ReleaseIfLocal();
        }

        // ---- 同期 ----

        public override void OnDeserialization()
        {
            OnStateChanged();
        }

        void TakeOwnership()
        {
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        }

        void Commit()
        {
            RequestSerialization();
            OnStateChanged();
        }

        void OnStateChanged()
        {
            _previewStarted = false;
            if (_playing) _localPreview = false;
            if (!_playing && !_localPreview) StopLocal();
            if (_playing && _handledSeekSeq != _seekSeq)
            {
                // 再生の頭出し・シーク: 次に区切りをまたいだところで、Controller を入れたもう一方のステーションへ降りずに乗り換える
                _handledSeekSeq = _seekSeq;
                _currentSegment = -2;
                if (_localStation != null) _switchPending = true;
            }
            ShowIdle();
        }

        // ---- 毎フレーム：時刻から音・お手本・自分の席を合わせる ----

        void Update()
        {
            if (logView && _localStation != null && Time.time >= _nextViewLog) LogView();
            if (!_playing)
            {
                SetPadsHidden(false);
                if (_localPreview) UpdateLocalPreview();
                return;
            }
            int song = _songIndex;
            if (song < 0 || song >= SongCount()) return;

            // 踊っている途中で枠から抜けたら（台やタブレットで）、ステーションから降りる
            if (_localStation != null && !IsLocalInAnySlot()) LeaveLocalStation();
            DriveLocal();

            float t = CurrentTime();
            // モーションが動き始めたら台座を隠す（本人の希望）。止めたら戻す
            SetPadsHidden(t >= 0f);
            float start = SegmentTime(song, _rangeStart);
            float end = RangeEndTime(song);

            // 区切りをまたいだら、全員の手元で枠のステーションの Controller をその区切りのものにする（まだ座っていない踊り手はここで座る）
            UpdateSegment(song, t);

            if (t < start - seekPreroll - 0.01f)
            {
                SetStatus(string.Format(T(T_countdown), Mathf.CeilToInt(start - t)));
                return;
            }

            if (t >= end)
            {
                // ループのときは CurrentTime が折り返すので、ここに来るのはループでないときだけ
                if (Networking.IsOwner(gameObject))
                {
                    _playing = false;
                    Commit();
                }
                else if (t > end + 1f) StopLocal();
                return;
            }

            if (_audioVolume > 0f && audioSource != null) audioSource.volume = _audioVolume;
            SyncAudio(song, t);
            SyncPreview(song, t, songLengths[song]);
            MoveStations(song, t);
            SetSeekBarTime(t);
            SetStatus(FormatTime(t) + " / " + FormatTime(songLengths[song]) + RangeLabel(song));
        }

        bool IsLocalInAnySlot()
        {
            foreach (var slot in slots)
                if (slot != null && slot.IsLocalDancer()) return true;
            return false;
        }

        /// <summary>
        /// いまの曲の時刻（秒）。ループのときは、範囲の終わりを越えた分を範囲の頭へ折り返す。
        /// つなぎ目は全員の手元で同じ時刻から決まるので、持ち主のシークを待たずに、全員が同じ瞬間に頭へ戻る。
        /// </summary>
        float CurrentTime()
        {
            float t = (float)(Networking.GetServerTimeInSeconds() - _startTime);
            if (!_loop || _songIndex < 0 || _songIndex >= SongCount()) return t;
            float start = SegmentTime(_songIndex, _rangeStart);
            float end = RangeEndTime(_songIndex);
            if (t < end || end - start <= 0.01f) return t;
            return start + Mathf.Repeat(t - end, end - start);
        }

        /// <summary>持ち主: いまの曲の時刻を保ったまま、開始時刻を付け直す（ループや範囲を変えると、折り返しの計算が変わるため）。</summary>
        void RebaseStartTime()
        {
            if (!_playing) return;
            _startTime = Networking.GetServerTimeInSeconds() - CurrentTime();
        }

        void UpdateSegment(int song, float t)
        {
            int k = t < 0f ? -1 : SegmentAt(song, t);
            bool crossed = k != _currentSegment;
            // ループのつなぎ目で範囲の頭へ戻った: 座っている踊り手は、頭の区切りの Controller へ乗り換える
            if (crossed && k >= 0 && k < _currentSegment && _localStation != null)
            {
                Debug.Log("[MmdWorld] ループのつなぎ目: 区切り " + _currentSegment + " → " + k);
                _switchPending = true;
            }
            _currentSegment = k;
            if (k < 0) return;
            // 枠ごとに、その枠が踊るパートの Controller を両方のステーションに入れる（座っている人の踊りは、座り直すまで変わらない）。
            // 区切りの頭から遅れた分に合う「遅れを取り戻す版」を、空いているステーションに毎フレーム入れておく。
            // ステーションの踊りは、各自の手元で座った合図を受け取った瞬間に始まるので、合図が遅れて届いても、届いた時刻に合う版で踊り始める
            int variant = LagVariant(t - SegmentTime(song, k));
            for (int s = 0; s < slots.Length; s++)
            {
                var slot = slots[s];
                if (slot == null) continue;
                var controller = StationController(TrackFor(song, s), k, variant, slot.IsInPlace());
                if (controller == null) continue;
                for (int i = 0; i < slot.StationCount(); i++)
                {
                    var station = slot.GetStation(i);
                    if (station == null || station.animatorController == controller) continue;
                    // 自分が座っているステーションは差し替えない（座っている間に差し替えると、VRChat が座り直させて視点が戻るおそれがある）
                    if (station == _localStation || station == _restoreStation) continue;
                    if (!crossed && IsStationOccupied(s, i)) continue;
                    station.animatorController = controller;
                }
            }
            // 区切りの頭からあまり遅れていなければ、座っていない踊り手はここで座り、シークを受けた踊り手はもう一方へ乗り換える
            // （遅れた分は遅れを取り戻す版で合わせる。それより遅れたら次の区切りを待つ）
            if (t - SegmentTime(song, k) <= lateSeatWindow && (_localStation == null || _switchPending) && IsLocalInAnySlot())
            {
                _switchPending = false;
                SeatLocalDancer(k);
            }
        }

        /// <summary>区切りの頭からの遅れ（秒）に合う、遅れを取り戻す版の番号（0 なら区切りの時刻から始まる版）。</summary>
        int LagVariant(float late)
        {
            if (catchUpVariants <= 1 || catchUpStep <= 0f || late <= 0f) return 0;
            return Mathf.Clamp(Mathf.RoundToInt(late / catchUpStep), 0, catchUpVariants - 1);
        }

        /// <summary>トラック track の区切り k の、遅れを取り戻す版 variant の Controller（「その場」なら移動を抜いたもの）。</summary>
        RuntimeAnimatorController StationController(int track, int k, int variant, bool inPlace)
        {
            int index = trackSegmentStart[track] + k;
            if (variant > 0)
            {
                var lag = inPlace ? lagInPlaceControllers : lagControllers;
                int at = index * (catchUpVariants - 1) + variant - 1;
                if (lag != null && at < lag.Length && lag[at] != null) return lag[at];
            }
            if (inPlace && inPlaceControllers != null && index < inPlaceControllers.Length) return inPlaceControllers[index];
            return index < segmentControllers.Length ? segmentControllers[index] : null;
        }

        /// <summary>このクライアントから見て、枠 slotIndex のステーション i に誰かが座っているか。</summary>
        bool IsStationOccupied(int slotIndex, int i)
        {
            if (_stationScripts == null) CacheStationScripts();
            int at = slotIndex * 2 + i;
            return at < _stationScripts.Length && _stationScripts[at] != null && _stationScripts[at].occupied;
        }

        DanceStation[] _stationScripts;

        void CacheStationScripts()
        {
            _stationScripts = new DanceStation[slots.Length * 2];
            for (int s = 0; s < slots.Length; s++)
            {
                if (slots[s] == null) continue;
                for (int i = 0; i < slots[s].StationCount() && i < 2; i++)
                {
                    var station = slots[s].GetStation(i);
                    if (station != null) _stationScripts[s * 2 + i] = station.GetComponent<DanceStation>();
                }
            }
        }

        float SegmentTime(int song, int k)
        {
            if (segmentCount == null || song >= segmentCount.Length || segmentCount[song] == 0) return 0f;
            k = Mathf.Clamp(k, 0, segmentCount[song] - 1);
            return segmentTimes[segmentStart[song] + k];
        }

        int LastSegment(int song)
        {
            return segmentCount == null || song >= segmentCount.Length ? 0 : Mathf.Max(0, segmentCount[song] - 1);
        }

        /// <summary>時刻 t を含む区切りの番号（t 以下でいちばん後ろの区切り）。</summary>
        int SegmentAt(int song, float t)
        {
            int k = 0;
            for (int i = 0; i <= LastSegment(song); i++)
                if (SegmentTime(song, i) <= t + 0.001f) k = i;
            return k;
        }

        float RangeEndTime(int song)
        {
            return _rangeEnd < 0 ? songLengths[song] : SegmentTime(song, _rangeEnd);
        }

        string RangeLabel(int song)
        {
            if (_rangeStart == 0 && _rangeEnd < 0 && !_loop) return "";
            return "\n" + string.Format(T(_loop ? T_range_loop : T_range), FormatTime(SegmentTime(song, _rangeStart)), FormatTime(RangeEndTime(song)));
        }

        /// <summary>プレビュー: 自分の手元だけで、お手本を範囲の頭から踊らせ、音を小さく流す。範囲の終わりで頭に戻る。</summary>
        void UpdateLocalPreview()
        {
            int song = _songIndex;
            if (song < 0 || song >= SongCount()) return;
            float start = SegmentTime(song, _rangeStart);
            float end = RangeEndTime(song);
            float t = start + (Time.time - _localPreviewStart);
            if (t >= end)
            {
                _localPreviewStart = Time.time;
                _previewStarted = false;
                t = start;
            }
            if (audioSource != null) audioSource.volume = _audioVolume * previewVolume;
            SyncAudio(song, t);
            SyncPreview(song, t, songLengths[song]);
            SetSeekBarTime(t);
            SetStatus(string.Format(T(T_preview_status), FormatTime(t), FormatTime(songLengths[song])) + RangeLabel(song));
        }

        void SyncAudio(int song, float t)
        {
            var clip = songAudio[song];
            if (audioSource == null || clip == null) return;
            float at = t - audioOffsets[song];
            if (at < 0f || at >= clip.length)
            {
                if (audioSource.isPlaying) audioSource.Stop();
                return;
            }
            if (!audioSource.isPlaying || audioSource.clip != clip)
            {
                audioSource.clip = clip;
                audioSource.time = at;
                audioSource.Play();
                Debug.Log("[MmdWorld] 音を " + at + " 秒の位置から鳴らす");
            }
            else if (Mathf.Abs(audioSource.time - at) > audioResyncThreshold)
            {
                audioSource.time = at;
            }
        }

        /// <summary>
        /// お手本とワールドのアバターを、曲の時刻 t に合わせる。合わせ直すのは、状態が変わったとき（シーク・ループのつなぎ目・枠の割り当てなど）と、
        /// 前に合わせてからの手元の時計と曲の時刻がずれたとき（処理落ちで Animator が遅れた・ループで時刻が戻った）だけ。
        /// 始まる前（t &lt; 0、カウントダウンやシークの手前）は最初の姿勢で止めておき、0 秒になったところで流し始める。
        /// </summary>
        void SyncPreview(int song, float t, float length)
        {
            bool hold = t < 0f;
            if (_previewStarted && hold == _previewHolding && Mathf.Abs((Time.time - _previewPlayedAt) - (t - _previewPlayedT)) < animResyncThreshold) return;
            _previewStarted = true;
            _previewHolding = hold;
            _previewPlayedAt = Time.time;
            _previewPlayedT = t;
            float at = Mathf.Max(0f, t);
            // お手本は、先頭から順にパートを踊る（複数人のモーションなら、お手本の並びで隊形が分かる）
            bool formation = IsFormation(song);
            for (int i = 0; i < previewDancers.Length; i++)
            {
                var dancer = previewDancers[i];
                if (dancer == null) continue;
                int track = TrackFor(song, i);
                if (_previewBase != null && i < _previewBase.Length)
                    dancer.transform.position = _previewBase[i] + (formation ? dancer.transform.rotation * TrackOffset(track) : Vector3.zero);
                float trackLength = trackLengths != null && track < trackLengths.Length ? trackLengths[track] : length;
                dancer.speed = hold ? 0f : 1f;
                dancer.Play("Track" + track, 0, trackLength > 0f ? Mathf.Clamp01(at / trackLength) : 0f);
            }
            PlaySlotAvatars(true, t);
        }

        /// <summary>お手本とワールドのアバターを、最後に合わせたときの手元の時刻と曲の時刻、止めて待っているか</summary>
        float _previewPlayedAt;
        float _previewPlayedT;
        bool _previewHolding;
        [Tooltip("お手本・ワールドのアバターの踊りが、曲の時刻からこの秒数以上ずれたら合わせ直す")]
        public float animResyncThreshold = 0.1f;

        void SeatLocalDancer(int segment)
        {
            foreach (var slot in slots)
            {
                if (slot == null || !slot.IsLocalDancer()) continue;
                // 今座っているのと違う方へ（初めてなら A へ）。ステーションからステーションへは降りずに乗り換えられる
                var station = slot.GetStation(0);
                if (_localStation == station) station = slot.GetStation(1);
                if (station == null) return;
                // VR では、座り直すと VRChat が視点をステーション（アバターの頭）に合わせ直し、歩いた分や Space Drag で動いた分が消える。
                // 座り直す前の視点の位置を覚えておき、座ったあとに視点が飛んだ分だけ枠をずらして戻す
                _seatCorrecting = _localStation != null && keepPlayspaceOffset && Networking.LocalPlayer.IsUserInVR();
                _preSeatHead = Networking.LocalPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
                _seatChecks = 0;
                _lastSeatJump = Vector3.zero;
                _localStation = station;
                station.UseStation(Networking.LocalPlayer);
                Debug.Log("[MmdWorld] 自分を " + slot.transform.parent.name + " の " + station.gameObject.name + " に座らせた（区切り " + segment + "、" + station.animatorController.name + "）");
                return;
            }
        }

        /// <summary>
        /// 自分をステーションから降ろす。VR ではステーションの Controller が VRC Animator Tracking Control で全身を踊りに任せ、FX の重みを 0 にしているので、
        /// そのまま降りるとトラッキングも FX も戻らない。先に同じ枠の戻す専用のステーションへ乗り換え、少し待ってから降りる。
        /// 戻す専用のステーションの Controller は誰の手元でも同じ（A・B は各自の手元で差し替わる）。ただし FX の重みは、ほかの人の手元では戻らなかった（docs/decisions.md 2026-10-14）。
        /// </summary>
        void LeaveLocalStation()
        {
            if (_localStation == null) return;
            var station = _localStation;
            _localStation = null;
            _switchPending = false;
            var other = RestoreStationFor(station);
            if (other != null)
            {
                Debug.Log("[MmdWorld] トラッキングと FX を戻してから降りる");
                _restoreStation = other;
                other.UseStation(Networking.LocalPlayer);
                SendCustomEventDelayedSeconds(nameof(_FinishLeave), restoreSeconds);
                return;
            }
            Debug.Log("[MmdWorld] ステーションから降りる");
            station.ExitStation(Networking.LocalPlayer);
        }

        public void _FinishLeave()
        {
            if (_restoreStation == null) return;
            Debug.Log("[MmdWorld] ステーションから降りる");
            var station = _restoreStation;
            _restoreStation = null;
            station.ExitStation(Networking.LocalPlayer);
        }

        /// <summary>同じ枠の、戻す専用のステーション（無ければ null）。</summary>
        VRCStation RestoreStationFor(VRCStation station)
        {
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                for (int i = 0; i < slot.StationCount(); i++)
                    if (slot.GetStation(i) == station) return slot.GetRestoreStation();
            }
            return null;
        }

        /// <summary>DanceStation から: 自分がステーションに入った。自分が座らせたのでなければ（ステーションを直接選んだなど）、すぐ降ろす。</summary>
        /// <summary>自分が座っている枠のステーションの根元（踊りに合わせて動く）。座っていなければ null（タブレットをワールドに置くときの基準）。</summary>
        public Transform GetLocalStationRoot()
        {
            if (_localStation == null) return null;
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                for (int i = 0; i < slot.StationCount(); i++)
                    if (slot.GetStation(i) == _localStation) return slot.GetStationRoot();
            }
            return null;
        }

        public void _OnLocalStationEntered(VRCStation station)
        {
            if (station == _localStation)
            {
                // VRChat が視点を合わせ直すのが座った合図と同じフレームとは限らないので、何度か見て、飛んでいたら戻す
                if (_seatCorrecting)
                {
                    SendCustomEventDelayedFrames(nameof(_CorrectSeatView), 1);
                    SendCustomEventDelayedFrames(nameof(_CorrectSeatView), 3);
                    SendCustomEventDelayedSeconds(nameof(_CorrectSeatView), 0.2f);
                    SendCustomEventDelayedSeconds(nameof(_CorrectSeatView), 0.4f);
                    SendCustomEventDelayedSeconds(nameof(_CorrectSeatView), 0.7f);
                }
                return;
            }
            if (station == _restoreStation) return;
            Debug.Log("[MmdWorld] 座らせていないのにステーションに入ったので、降ろす: " + station.gameObject.name);
            _localStation = station;
            LeaveLocalStation();
        }

        /// <summary>
        /// 座り直したあと、視点が座り直す前の位置から（水平に）playspaceOffsetMin 以上、2回続けて同じだけ飛んでいたら、その分だけ自分の枠をずらして戻す。
        /// 座っている間は視点がステーションと一緒に動くので、ステーションの親（枠）をずらせば視点も戻る。ずらした分は「踊りながら動く」と同じく全員に同期され、止めると戻る。
        /// </summary>
        public void _CorrectSeatView()
        {
            if (!_seatCorrecting || _localStation == null) return;
            if (++_seatChecks >= 5) _seatCorrecting = false;
            var jump = _preSeatHead - Networking.LocalPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            jump.y = 0f;
            // 座った直後の一瞬だけ違う値が出ることがあるので、前に測ったのと同じだけ（3cm 以内）飛んでいたときだけ戻す
            bool steady = (jump - _lastSeatJump).magnitude < 0.03f;
            _lastSeatJump = jump;
            if (jump.magnitude < playspaceOffsetMin || !steady) return;
            _lastSeatJump = Vector3.zero;
            foreach (var slot in slots)
            {
                if (slot == null || !slot.IsLocalDancer()) continue;
                var root = slot.GetStationRoot();
                if (root == null) return;
                var local = root.parent != null ? root.parent.InverseTransformDirection(jump) : jump;
                local.y = 0f;
                Debug.Log("[MmdWorld] 座り直して視点が " + jump.magnitude.ToString("F2") + "m 飛んだので、枠を " + local.ToString("F2") + " ずらして戻す");
                slot.SetLocalDrive(slot.GetDrive() + local);
                // 同じフレームのうちに置き直す（次の Update を待つと、1フレーム飛んで見える）
                root.localPosition = root.localPosition + local;
                return;
            }
        }

        /// <summary>DanceStation から: ほかの人がステーションに入ったのが届いた。区切りの頭から何秒遅れて届き、どの版の Controller で踊り始めたかをログに出す（遅れを取り戻せているかの確かめ）。</summary>
        public void _OnRemoteStationEntered(VRCStation station)
        {
            if (!_playing || _songIndex < 0 || _songIndex >= SongCount()) return;
            float t = CurrentTime();
            int k = SegmentAt(_songIndex, t);
            Debug.Log("[MmdWorld] ほかの人が座ったのが届いた: 区切り " + k + " の頭から " + (t - SegmentTime(_songIndex, k)).ToString("F2") + " 秒後、"
                      + (station.animatorController != null ? station.animatorController.name : "Controller なし"));
        }

        /// <summary>DanceStation から: 自分がステーションから出た（リスポーンなど、こちらが降ろしたのでない場合も含む）。</summary>
        public void _OnLocalStationExited(VRCStation station)
        {
            if (station == _localStation) _localStation = null;
        }

        /// <summary>
        /// 人が入っている枠のステーションを置く。振り付けの移動はステーションのクリップに入っているので、ステーションは曲の間は動かさない
        /// （VR の視点はステーションに付いているので、動かすと視点も動く。以前は移動を抜いたクリップでステーションごと動かしていて、腰の揺れで視点が揺れた）。
        /// 複数人のモーションは、ステーションをステージの中央（＋パートの立ち位置のずれ）に置き、そこからクリップの位置で踊る。
        /// 踊っている人がスティック・WASD で動かした分（踊りながら動く）だけは足す。全員の手元で同じように置く。
        /// </summary>
        void MoveStations(int song, float t)
        {
            bool formation = IsFormation(song);
            for (int s = 0; s < slots.Length; s++)
            {
                var slot = slots[s];
                if (slot == null) continue;
                var dancer = slot.GetDancer();
                var station = slot.GetStationRoot();
                if (dancer == null || station == null) continue;
                int track = TrackFor(song, s);
                var along = Vector3.zero;
                // 複数人のモーションは、ステージの中央からの位置（パートに入っている立ち位置）で踊る。1人の曲と「その場」の枠は、枠の位置で踊る
                if (formation && !slot.IsInPlace() && stageOrigin != null && station.parent != null)
                    along = station.parent.InverseTransformPoint(stageOrigin.TransformPoint(TrackOffset(track)));
                // 踊っている人がスティック・WASD で動かした分を足す
                station.transform.localPosition = along + slot.GetDrive();
                // 向きはステーションのクリップに入っているので回さない（回すと VR では視点も回る）
                station.transform.localRotation = Quaternion.identity;
            }
        }

        bool _padsHidden;

        void SetPadsHidden(bool hidden)
        {
            if (hidden == _padsHidden) return;
            _padsHidden = hidden;
            foreach (var slot in slots)
                if (slot != null) slot.SetPadVisible(!hidden);
        }

        /// <summary>視点（頭のトラッキング）とアバターの頭の骨の、ステーションから見た位置と向きをログに出す（logView）。</summary>
        void LogView()
        {
            _nextViewLog = Time.time + 0.5f;
            var local = Networking.LocalPlayer;
            var root = _localStation.transform;
            var head = local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            var bone = local.GetBonePosition(HumanBodyBones.Head);
            Debug.Log("[MmdWorld] 視点: " + root.InverseTransformPoint(head.position).ToString("F3") + " 向き " + (Quaternion.Inverse(root.rotation) * head.rotation).eulerAngles.ToString("F1")
                      + " 頭の骨 " + root.InverseTransformPoint(bone).ToString("F3")
                      + " 腰の骨 " + root.InverseTransformPoint(local.GetBonePosition(HumanBodyBones.Hips)).ToString("F3")
                      + " / ワールドの視点 " + head.position.ToString("F3") + " 席 " + root.position.ToString("F3"));
        }

        /// <summary>トラックの立ち位置のずれ（ステージの原点の向きで、メートル）。</summary>
        Vector3 TrackOffset(int track)
        {
            return trackOffsets != null && track >= 0 && track < trackOffsets.Length ? trackOffsets[track] : Vector3.zero;
        }

        /// <summary>複数人のモーション（パートが2つ以上）の曲か。</summary>
        public bool IsFormation(int song)
        {
            return songPartCount != null && song >= 0 && song < songPartCount.Length && songPartCount[song] > 1;
        }

        /// <summary>枠（先頭から 0, 1, 2 …）が踊るトラック。枠の順にパートを割り当て、パートより枠が多ければ先頭から繰り返す。</summary>
        public int TrackFor(int song, int slotIndex)
        {
            if (songPartStart == null || song < 0 || song >= songPartStart.Length) return 0;
            int count = Mathf.Max(1, songPartCount[song]);
            return songPartStart[song] + slotIndex % count;
        }

        /// <summary>枠が踊るパートの名前（1人の曲なら空）。</summary>
        public string PartNameFor(int song, int slotIndex)
        {
            if (!IsFormation(song) || trackNames == null) return "";
            int track = TrackFor(song, slotIndex);
            return track < trackNames.Length ? trackNames[track] : "";
        }


        /// <summary>
        /// 自分が踊っている間、スティック・WASD の入力で自分の枠ごと動かす。座ったままなので、VRChat の歩きの代わりにステーションの親を動かす（乗り物と同じ）。
        /// 向きは頭の左右の向き。動かした分は枠が同期し、ほかの人の手元でも MoveStations が足す。
        /// </summary>
        void DriveLocal()
        {
            if (!driveWhileDancing || _localStation == null) return;
            var input = new Vector2(_moveX, _moveY) + _autoMove;
            // デスクトップは WASD も直接読む（座っている間に VRChat が移動のイベントを渡さない場合に備える）
            if (Input.GetKey(KeyCode.W)) input.y += 1f;
            if (Input.GetKey(KeyCode.S)) input.y -= 1f;
            if (Input.GetKey(KeyCode.D)) input.x += 1f;
            if (Input.GetKey(KeyCode.A)) input.x -= 1f;
            input = Vector2.ClampMagnitude(input, 1f);
            if (input.sqrMagnitude < 0.01f) return;
            DanceSlot mine = null;
            foreach (var slot in slots)
                if (slot != null && slot.IsLocalDancer()) mine = slot;
            if (mine == null || mine.GetStationRoot() == null) return;
            var parent = mine.GetStationRoot().parent;
            // VR は実際の頭の向きを前にする。デスクトップは視点が踊りで回るので、枠の向き（客席の方）を前にする
            var forward = Networking.LocalPlayer.IsUserInVR() || parent == null
                ? Networking.LocalPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward
                : parent.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) return;
            forward.Normalize();
            var right = new Vector3(forward.z, 0f, -forward.x);
            var world = (forward * input.y + right * input.x) * driveSpeed * Time.deltaTime;
            var local = parent != null ? parent.InverseTransformDirection(world) : world;
            var drive = mine.GetDrive() + local;
            drive.y = 0f;
            mine.SetLocalDrive(Vector3.ClampMagnitude(drive, driveRadius));
        }

        public override void InputMoveHorizontal(float value, UdonInputEventArgs args)
        {
            _moveX = value;
        }

        public override void InputMoveVertical(float value, UdonInputEventArgs args)
        {
            _moveY = value;
        }

        void ResetStations()
        {
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                slot.SetLocalDrive(Vector3.zero);
                var root = slot.GetStationRoot();
                if (root == null) continue;
                root.localPosition = Vector3.zero;
                root.localRotation = Quaternion.identity;
            }
        }

        void StopLocal()
        {
            ResetStations();
            _currentSegment = -2;
            _switchPending = false;
            if (audioSource != null)
            {
                audioSource.Stop();
                audioSource.volume = _audioVolume;
            }
            if (_localStation != null)
            {
                LeaveLocalStation();
                RestoreAutoTestAvatar();
            }
            foreach (var dancer in previewDancers)
                if (dancer != null)
                {
                    dancer.speed = 1f;
                    dancer.Play("Idle", 0, 0f);
                }
            PlaySlotAvatars(false, 0f);
        }

        // ---- 枠で踊らせるアバター ----

        public int SlotAvatarCount()
        {
            return slotAvatars == null ? 0 : slotAvatars.Length;
        }

        public string SlotAvatarName(int index)
        {
            return slotAvatarNames != null && index >= 0 && index < slotAvatarNames.Length ? slotAvatarNames[index] : "";
        }

        /// <summary>このアバターが except 以外の枠に割り当てられているか。</summary>
        public bool IsSlotAvatarUsed(int index, DanceSlot except)
        {
            foreach (var slot in slots)
                if (slot != null && slot != except && slot.GetAvatarIndex() == index) return true;
            return false;
        }

        /// <summary>
        /// 枠の割り当てに合わせて、アバターを枠の位置に出す・しまう。割り当てが変わったとき（どの枠からでも）呼ぶ。
        /// 再生中なら、出したアバターを今の時刻から踊らせる。
        /// </summary>
        public void RefreshSlotAvatars()
        {
            for (int i = 0; i < SlotAvatarCount(); i++)
            {
                var avatar = slotAvatars[i];
                if (avatar == null) continue;
                DanceSlot at = null;
                foreach (var slot in slots)
                    if (slot != null && slot.GetAvatarIndex() == i) at = slot;
                bool show = at != null;
                if (show)
                {
                    var anchor = at.transform.parent;
                    avatar.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
                }
                if (avatar.gameObject.activeSelf != show) avatar.gameObject.SetActive(show);
            }
            // 再生中なら次のフレームで今の時刻から踊らせる（SyncPreview）。止まっていれば Idle にする
            _previewStarted = false;
            if (!_playing) PlaySlotAvatars(false, 0f);
            RefreshLists();
        }

        /// <summary>
        /// 枠に置いたワールドのアバターを、その枠が踊るパートで、曲の時刻 t に合わせて踊らせる。dancing でなければ Idle（1曲目の最初の姿勢）で枠に立たせる。
        /// t &lt; 0（始まる前）は最初の姿勢で止めておく。複数人のモーションでは、アバターをステージの中央に置く（クリップに入っている立ち位置で踊るので）。
        /// 枠が「その場」なら、移動を抜いたクリップ（ステート TrackN_InPlace）で枠の位置に置く。
        /// </summary>
        void PlaySlotAvatars(bool dancing, float t)
        {
            if (SlotAvatarCount() == 0) return;
            bool playing = dancing && _playing && _songIndex >= 0 && _songIndex < SongCount() && t <= songLengths[_songIndex];
            bool hold = t < 0f;
            for (int s = 0; s < slots.Length; s++)
            {
                var slot = slots[s];
                if (slot == null) continue;
                int index = slot.GetAvatarIndex();
                if (index < 0 || index >= SlotAvatarCount() || slotAvatars[index] == null) continue;
                var avatar = slotAvatars[index];
                if (!avatar.gameObject.activeInHierarchy) continue;
                bool inPlace = slot.IsInPlace();
                bool formation = playing && !inPlace && IsFormation(_songIndex) && stageOrigin != null;
                var anchor = formation ? stageOrigin : slot.transform.parent;
                var offset = formation ? anchor.rotation * TrackOffset(TrackFor(_songIndex, s)) : Vector3.zero;
                avatar.transform.SetPositionAndRotation(anchor.position + offset, anchor.rotation);
                if (!playing)
                {
                    avatar.speed = 1f;
                    avatar.Play("Idle", 0, 0f);
                    continue;
                }
                int track = TrackFor(_songIndex, s);
                float length = trackLengths != null && track < trackLengths.Length ? trackLengths[track] : songLengths[_songIndex];
                avatar.speed = hold ? 0f : 1f;
                avatar.Play("Track" + track + (inPlace ? "_InPlace" : ""), 0, length > 0f ? Mathf.Clamp01(Mathf.Max(0f, t) / length) : 0f);
            }
        }

        // ---- 表示 ----

        void ShowIdle()
        {
            string title = SongCount() == 0 ? T(T_no_songs) : (_songIndex + 1) + "/" + SongCount() + "  " + songTitles[_songIndex];
            // VR 用の部品（アバター SDK の VRCSDK3A.dll）が無いまま組み立てたワールドでは、VR で足踏みになり、降りてもトラッキングが戻らない。ワールドの中でも気付けるように出す
            if (restoreControllers == null || restoreControllers.Length == 0) title += "\n" + T(T_no_vr_component);
            if (titleText != null) titleText.text = title;
            if (tabletTitleText != null) tabletTitleText.text = title;
            if (!_playing && !_localPreview) SetStatus(T(T_stopped) + (SongCount() > 0 ? RangeLabel(_songIndex) : ""));
            RefreshSeekBars();
            RefreshLists();
        }

        /// <summary>バーに曲の長さ・区切り・範囲を入れ直す。止まっているときは再生位置を範囲の開始点に置く。</summary>
        void RefreshSeekBars()
        {
            if (seekBars == null || SongCount() == 0) return;
            int song = _songIndex;
            int start = segmentStart != null && song < segmentStart.Length ? segmentStart[song] : 0;
            int count = segmentCount != null && song < segmentCount.Length ? segmentCount[song] : 0;
            foreach (var bar in seekBars)
            {
                if (bar == null) continue;
                bar.SetSong(songLengths[song], segmentTimes, start, count);
                bar.SetRange(SegmentTime(song, _rangeStart), RangeEndTime(song));
                if (!_playing && !_localPreview) bar.SetTime(SegmentTime(song, _rangeStart));
            }
        }

        void SetSeekBarTime(float t)
        {
            if (seekBars == null) return;
            foreach (var bar in seekBars)
                if (bar != null) bar.SetTime(t);
        }

        void SetStatus(string s)
        {
            if (statusText != null) statusText.text = s;
            if (tabletStatusText != null) tabletStatusText.text = s;
        }

        int SongCount()
        {
            return songTitles == null ? 0 : songTitles.Length;
        }

        string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }
    }
}
