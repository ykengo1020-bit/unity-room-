// 以心伝心ゲーム本体。シーンに何も置かなくても、起動時に自動で画面を組み立てて動く。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace IshinDenshin
{
    public class IshinGame : MonoBehaviour
    {
        // ブラウザ版（GitHub Pages）と同じ値にしておくと、お互いの部屋に参加できる
        public const string Prefix = "ishindenshin-ykg-u2-";   // Unity 版（お題モード対応）専用
        const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        const int CodeLen = 5;
        const float ColW = 720f;      // 縦長（スマホ）の幅
        const float WideW = 1240f;    // 横長（パソコン）の幅
        const float JoinTimeout = 15f;
        const float PadSize = 580f;
        const float PadSizeWide = 500f;
        static readonly string[] PenColors = { "#2b2b2b", "#e5484d", "#3b82f6", "#22a06b", "#f59e0b", "#8b5cf6", "#8b5a2b", "#ff8fb1", "#38bdf8", "#a3e635", "#facc15", "#9ca3af" };
        static readonly string[] ModeIds = { Modes.Random, Modes.Host, Modes.Bring };

        static IshinGame instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("IshinGame");
            DontDestroyOnLoad(go);
            go.AddComponent<IshinGame>();
        }

        // ===== 状態 =====
        readonly System.Random rng = new System.Random();
        string clientId;
        string myName = "";
        string roomCode = "";
        bool isHost;
        bool connecting;
        float connectDeadline;
        bool ended;
        GameView view;
        GameHost host;
        readonly Dictionary<string, string> pidToCid = new Dictionary<string, string>();
        readonly Dictionary<string, string> cidToPid = new Dictionary<string, string>();
        int pendingNet;            // 0: なし / 1: 部屋を作る / 2: 参加する

        static long NowMs() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);

        // ===== UI =====
        Canvas canvas;
        CanvasScaler scaler;
        RectTransform safeRoot, screensRoot, overlayRoot;
        GameObject topBar;
        Text tbRoom, tbMe;
        Vector2 lastScreen;
        bool wide;                       // 横長レイアウトか
        RectTransform tbInner;
        readonly List<Flip> flips = new List<Flip>();
        readonly List<(GridLayoutGroup g, float pad)> answerGrids = new List<(GridLayoutGroup, float)>();
        LayoutElement padRowLE;
        RectTransform settingsRoot;
        UIKit.Btn btnBgm, btnSe, btnGrid, btnTheme;
        Image bgImg, topBarImg;
        int lastTickSec = -1;

        class Scr { public GameObject go; public RectTransform content; public ScrollRect scroll; public bool wideOK; }
        readonly List<Scr> screens = new List<Scr>();
        Scr current;
        Scr sHome, sLobby, sCollect, sTopic, sAnswer, sReveal, sResult, sFinal, sNote;

        class Field
        {
            public string Value = "", Title = "", Placeholder = "";
            public int MaxLen = 20;
            public Action<string> OnChanged;
            public Text valueText;
            public InputField input;
            public void Set(string v, bool notify)
            {
                Value = v ?? "";
                if (Value.Length > MaxLen) Value = Value.Substring(0, MaxLen);
                if (input != null) input.SetTextWithoutNotify(Value);
                else
                {
                    valueText.text = Value.Length > 0 ? Value : Placeholder;
                    valueText.color = Value.Length > 0 ? UIKit.Ink : UIKit.Alpha(UIKit.Muted, 0.7f);
                }
                if (notify) OnChanged?.Invoke(Value);
            }
        }
        Action<string> pendingInput;   // 文字入力ダイアログの結果を受け取る先

        // ホーム
        Field fName, fCode;
        Text homeStatus;
        // 待機室
        Text lobbyCode, lobbyCount, lobbyRules;
        RectTransform lobbyPlayers, lobbySettings, lobbyWait, bringArea;
        UIKit.Btn btnStart, btnHostPlays, btnAllGenres;
        readonly List<UIKit.Btn> modeBtns = new List<UIKit.Btn>();
        readonly Dictionary<string, UIKit.Btn> genreBtns = new Dictionary<string, UIKit.Btn>();
        Text modeDesc, genreTitle;
        Dial dialRounds, dialTime, dialBring, dialMix;
        // 持ち寄り
        Text collectInfo, collectProgress;
        RectTransform collectInput, collectSlots, collectSent, collectStatus, collectHost;
        readonly List<Field> collectFields = new List<Field>();
        string collectKey;
        bool collectEditing;
        // お題ノート
        RectTransform noteList;
        Text noteCount;
        Field fNoteNew;
        // 選択リスト（ノートから選ぶ）
        RectTransform pickerRoot, pickerList;
        Text pickerTitle;
        // お題
        Text topicRound, topicText;
        RectTransform topicHost, topicWait, topicScores;
        Field fTopic, fExample;
        // 回答
        Text ansRound, ansTimer, ansTopic, ansSpectateText;
        RectTransform ansBarFill, ansInput, ansSent, ansSpectate, ansStatus, drawArea, textArea;
        LayoutElement padLE;
        DrawPad pad;
        UIKit.Btn tabDraw, tabText, btnSubmit, btnEraser, btnUndo, btnRedo, btnClear;
        readonly List<UIKit.Btn> sizeBtns = new List<UIKit.Btn>();
        readonly List<Image> colorRings = new List<Image>();
        Field fAnswer;
        string answerMode = "draw";
        string answerKey;
        bool localSubmitted;
        float answerEndsAt;
        // 公開・結果・最終
        Text revRound, revTopic, revExample, resRound, resTopic, resExample;
        RectTransform revAnswers, revHost, revWait, resAnswers, resScores, resWait, resBonus;
        UIKit.Btn btnConfirm, btnNext;
        RectTransform finRanking, finBest, finBestAnswers, finHost, finWait;
        Text finBestTopic, finBestRate;
        // オーバーレイ
        Text toastText;
        CanvasGroup toastGroup;
        float toastUntil;
        RectTransform modalRoot, modalButtons;
        Text modalText;
        RectTransform viewerRoot;
        RawImage viewerImage;
        Text viewerName;
        readonly List<Texture2D> cardTextures = new List<Texture2D>();

        // ============================================================
        void Awake()
        {
            instance = this;
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            WebGLInput.captureAllKeyboardInput = false;   // 名前入力のHTML入力欄にキーが届くように
#endif
            clientId = "u" + RandStr(10, "abcdefghijklmnopqrstuvwxyz0123456789");
            PlayerPrefs.DeleteKey("ishin_name");   // 名前は保存しない（前回の名前が出ないように）
            myName = "";
            UIKit.Init();
            Sfx.Create(gameObject);
            EnsureCameraAndEventSystem();
            BuildUI();
            NetBridge.Init();
            ShowScreen(sHome);
            ApplySettings();
            if (!NetBridge.Available) SetHomeStatus("エディタでは通信できません。WebGL でビルドして試してください。");
            var q = NetBridge.GetParam("room");
            if (!string.IsNullOrEmpty(q)) fCode.Set(q.ToUpperInvariant(), false);
        }

        string RandStr(int n, string chars = CodeChars)
        {
            var c = new char[n];
            for (int i = 0; i < n; i++) c[i] = chars[rng.Next(chars.Length)];
            return new string(c);
        }

        void EnsureCameraAndEventSystem()
        {
            if (Camera.main == null)
            {
                var cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
                DontDestroyOnLoad(cam.gameObject);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = UIKit.Bg;
                cam.orthographic = true;
            }
            else
            {
                Camera.main.clearFlags = CameraClearFlags.SolidColor;
                Camera.main.backgroundColor = UIKit.Bg;
            }
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem");
                DontDestroyOnLoad(es);
                es.AddComponent<EventSystem>();
                // 新しい Input System だけが有効なプロジェクトでも動くようにする
                var newModule = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
                if (newModule != null) es.AddComponent(newModule);
                else es.AddComponent<StandaloneInputModule>();
            }
        }

        // Ctrl+Z で戻す、Ctrl+Y（Ctrl+Shift+Z）でやり直し
        bool legacyKeysBad;
        static bool NewKey(string prop, string state)
        {
            try
            {
                var t = Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem");
                if (t == null) return false;
                var cur = t.GetProperty("current").GetValue(null, null);
                if (cur == null) return false;
                var key = t.GetProperty(prop).GetValue(cur, null);
                return (bool)key.GetType().GetProperty(state).GetValue(key, null);
            }
            catch (Exception) { return false; }
        }
        bool Key(KeyCode k, string newProp, bool down)
        {
            if (!legacyKeysBad)
            {
                try { return down ? Input.GetKeyDown(k) : Input.GetKey(k); }
                catch (Exception) { legacyKeysBad = true; }
            }
            return NewKey(newProp, down ? "wasPressedThisFrame" : "isPressed");
        }
        void HandleShortcuts()
        {
            if (pad == null || current != sAnswer || !pad.isActiveAndEnabled || !pad.gameObject.activeInHierarchy) return;
            bool ctrl = Key(KeyCode.LeftControl, "ctrlKey", false) || Key(KeyCode.RightControl, "ctrlKey", false) || Key(KeyCode.LeftCommand, "leftMetaKey", false);
            if (!ctrl) return;
            bool shift = Key(KeyCode.LeftShift, "shiftKey", false);
            if (Key(KeyCode.Z, "zKey", true)) { if (shift) pad.Redo(); else pad.Undo(); }
            else if (Key(KeyCode.Y, "yKey", true)) pad.Redo();
        }

        // ============================================================
        //  毎フレーム
        // ============================================================
        void Update()
        {
            UpdateLayout();
            HandleShortcuts();

            // ブラウザからの通知
            if (NetBridge.Available)
            {
                if (pendingNet != 0)
                {
                    int r = NetBridge.Ready();
                    if (r == 1) { var m = pendingNet; pendingNet = 0; if (m == 1) NetBridge.Host(Prefix, roomCode); else NetBridge.Join(Prefix, roomCode); }
                    else if (r == -1) { pendingNet = 0; Fail("通信ライブラリを読み込めませんでした。ネットワークを確認してください。"); }
                }
                string s;
                int guard = 0;
                while (guard++ < 200 && (s = NetBridge.Poll()) != null) HandleNet(Json.Obj(Json.Parse(s)));
            }
            if (connecting && Time.realtimeSinceStartup > connectDeadline)
                Fail(isHost ? "部屋を作れませんでした。通信環境を確認してください。" : "部屋に接続できませんでした。コードを確認してもう一度試してください。");

            // 文字入力ダイアログ
            if (pendingInput != null)
            {
                var r = NetBridge.PollInput();
                if (r != null)
                {
                    var d = Json.Obj(Json.Parse(r));
                    var cb = pendingInput;
                    pendingInput = null;
                    if (Json.Bool(d, "ok")) cb(Json.Str(d, "value").Trim());
                }
            }

            // ホストの進行
            if (host != null)
            {
                host.Tick();
                if (host.Dirty) { host.Dirty = false; Broadcast(); }
            }

            TickTimer();

            if (toastGroup.alpha > 0 && Time.unscaledTime > toastUntil) toastGroup.alpha = Mathf.Max(0, toastGroup.alpha - Time.unscaledDeltaTime * 4f);
        }

        // ============================================================
        //  通信（共通）
        // ============================================================
        void HandleNet(D e)
        {
            if (e == null) return;
            var ev = Json.Str(e, "ev");
            var pid = Json.Str(e, "pid");
            switch (ev)
            {
                case "open":    // ホスト：部屋ができた
                    if (isHost && host == null)
                    {
                        connecting = false;
                        CreateHost();
                    }
                    break;
                case "error":
                    {
                        var type = Json.Str(e, "type");
                        if (isHost && host == null && type == "unavailable-id")
                        {
                            roomCode = RandStr(CodeLen);   // コードが他の部屋と重なった → 作り直す
                            NetBridge.Host(Prefix, roomCode);
                        }
                        else if (connecting) Fail(type == "peer-unavailable" ? "部屋が見つかりません。コードを確認してください。" : "つながりませんでした（" + type + "）");
                        else if (!ended && (type == "network" || type == "server-error" || type == "socket-error")) Toast("通信が不安定です…");
                        break;
                    }
                case "conn":
                    if (!isHost && pid == "host")
                        Send("host", new D { { "t", "join" }, { "name", myName }, { "cid", clientId } });
                    break;
                case "data":
                    {
                        var data = Json.Obj(Json.Get(e, "data"));
                        if (data == null) break;
                        if (isHost) HostOnData(pid, data); else GuestOnData(data);
                        break;
                    }
                case "close":
                    if (isHost) HostOnClose(pid, false);
                    else if (pid == "host") OnHostLost();
                    break;
            }
        }

        void Send(string pid, D msg) => NetBridge.Send(pid, Json.Stringify(msg));

        // ============================================================
        //  ホスト
        // ============================================================
        void StartHost()
        {
            ResetAll();
            isHost = true;
            ended = false;
            roomCode = RandStr(CodeLen);
            connecting = true;
            connectDeadline = Time.realtimeSinceStartup + JoinTimeout;
            SetHomeStatus("部屋を作っています…");
            pendingNet = 1;
        }

        void CreateHost()
        {
            host = new GameHost(clientId, myName, NowMs);
            host.Toast += Toast;
            host.Dirty = true;
        }

        void HostOnData(string pid, D d)
        {
            var t = Json.Str(d, "t");
            if (t == "join")
            {
                var cid = Json.Str(d, "cid");
                if (string.IsNullOrEmpty(cid) || cid.Length > 40 || cid == clientId || cid.StartsWith("bot-")) return;
                var err = host.Join(cid, Json.Str(d, "name"));
                if (err != null)
                {
                    Send(pid, new D { { "t", "error" }, { "msg", err } });
                    NetBridge.CloseConn(pid);
                    return;
                }
                if (cidToPid.TryGetValue(cid, out var old) && old != pid)   // 同じ人の古い接続
                {
                    pidToCid.Remove(old);
                    NetBridge.CloseConn(old);
                }
                pidToCid[pid] = cid;
                cidToPid[cid] = pid;
                host.Dirty = true;   // 新しく来た人に状態を送る
                return;
            }
            if (!pidToCid.TryGetValue(pid, out var id)) return;
            if (t == "answer") host.ReceiveAnswer(id, Answer.FromObject(Json.Get(d, "answer")));
            else if (t == "topics")
            {
                var arr = Json.Arr(Json.Get(d, "list"));
                if (arr != null) host.SubmitTopics(id, arr.OfType<string>().Take(GameHost.BringMax));
            }
            else if (t == "leave") { HostOnClose(pid, true); NetBridge.CloseConn(pid); }
        }

        void HostOnClose(string pid, bool leaving)
        {
            if (!pidToCid.TryGetValue(pid, out var cid)) return;
            pidToCid.Remove(pid);
            if (cidToPid.TryGetValue(cid, out var cur) && cur == pid)
            {
                cidToPid.Remove(cid);
                host.Disconnect(cid, leaving);
            }
        }

        void Broadcast()
        {
            var v = host.PublicState();
            if (cidToPid.Count > 0)
            {
                var json = Json.Stringify(new D { { "t", "state" }, { "s", v.ToDict() } });
                foreach (var pid in cidToPid.Values) NetBridge.Send(pid, json);
            }
            SetView(v);
        }

        // ============================================================
        //  参加者
        // ============================================================
        void StartGuest(string code)
        {
            ResetAll();
            isHost = false;
            ended = false;
            roomCode = code;
            connecting = true;
            connectDeadline = Time.realtimeSinceStartup + JoinTimeout;
            topBar.SetActive(false);
            ShowScreen(sHome);
            SetHomeStatus("部屋に接続しています…");
            pendingNet = 2;
        }

        void GuestOnData(D d)
        {
            var t = Json.Str(d, "t");
            if (t == "state")
            {
                var s = Json.Obj(Json.Get(d, "s"));
                if (s == null) return;
                connecting = false;
                SetView(GameView.FromDict(s));
            }
            else if (t == "error")
            {
                var msg = Json.Str(d, "msg", "参加できませんでした");
                Fail(msg);
            }
            else if (t == "ended")
            {
                ended = true;
                Modal("ホストが部屋を閉じました。", ("ホームへ", true, GoHome));
            }
        }

        void OnHostLost()
        {
            if (ended || isHost) return;
            if (connecting) { Fail("部屋に接続できませんでした。コードを確認してもう一度試してください。"); return; }
            if (view == null) return;
            ended = true;
            Modal("ホストとの接続が切れました。",
                ("もう一度つなぐ", true, () => { var c = roomCode; StartGuest(c); }),
                ("ホームへ", false, GoHome));
        }

        void SendAnswer(Answer a)
        {
            if (isHost) host.ReceiveAnswer(clientId, a);
            else Send("host", new D { { "t", "answer" }, { "answer", a.ToDict() } });
        }

        // ============================================================
        //  共通操作
        // ============================================================
        void ResetAll()
        {
            NetBridge.Shutdown();
            host = null; view = null; connecting = false; pendingNet = 0;
            pidToCid.Clear(); cidToPid.Clear();
            lastPhase = null; collectKey = null;
            answerKey = null; localSubmitted = false;
            topicKey = -1;
        }

        void Fail(string msg)
        {
            ResetAll();
            ended = true;
            topBar.SetActive(false);
            ShowScreen(sHome);
            SetHomeStatus(msg);
        }

        void GoHome()
        {
            ResetAll();
            ended = true;
            CloseModal();
            topBar.SetActive(false);
            ShowScreen(sHome);
            SetHomeStatus(NetBridge.Available ? "" : "エディタでは通信できません。WebGL でビルドして試してください。");
        }

        void Leave()
        {
            string msg = isHost ? "部屋を閉じますか？ 参加者全員のゲームが終了します。" : "部屋から退出しますか？";
            Modal(msg,
                ("やめる", false, null),
                (isHost ? "部屋を閉じる" : "退出する", true, () =>
                {
                    if (isHost) foreach (var pid in cidToPid.Values) Send(pid, new D { { "t", "ended" } });
                    else Send("host", new D { { "t", "leave" } });
                    ended = true;
                    Invoke(nameof(GoHome), 0.25f);
                }));
        }

        bool ReadName()
        {
            var n = fName.Value.Trim();
            if (n.Length == 0) n = "ゲスト" + UnityEngine.Random.Range(10, 100);   // 名前なしでもゲストで参加できる
            if (n.Length > 10) n = n.Substring(0, 10);
            myName = n;
            return true;
        }

        void SetHomeStatus(string s) { if (homeStatus) homeStatus.text = s ?? ""; }

        // ============================================================
        //  画面の切り替えと描画
        // ============================================================
        void SetView(GameView v)
        {
            view = v;
            Render();
        }

        PlayerInfo Me => view?.Player(clientId);
        bool AmParticipant => view != null && view.participants.Contains(clientId);

        string lastPhase;

        void Render()
        {
            if (view == null) return;
            bool entering = view.phase != lastPhase;
            lastPhase = view.phase;
            if (entering) PhaseSfx();
            if (entering && view.phase == "collect") collectKey = null;   // 新しい持ち寄りが始まったら欄を空にする
            topBar.SetActive(true);
            tbRoom.text = "部屋 " + roomCode;
            var me = Me;
            tbMe.text = (me != null ? me.name : myName) + (isHost ? "（ホスト）" : "");
            switch (view.phase)
            {
                case "lobby": ShowScreen(sLobby); RenderLobby(); break;
                case "collect": ShowScreen(sCollect); RenderCollect(); break;
                case "topic": ShowScreen(sTopic); RenderTopic(); break;
                case "answer": ShowScreen(sAnswer); RenderAnswer(); break;
                case "reveal": ShowScreen(sReveal); RenderReveal(); break;
                case "result": ShowScreen(sResult); RenderResult(); break;
                case "final": ShowScreen(sFinal); RenderFinal(); break;
            }
        }

        void PhaseSfx()
        {
            Sfx.SetPlaying(view.phase == "answer");
            switch (view.phase)
            {
                case "answer": Sfx.StartRound(); lastTickSec = -1; break;
                case "reveal": Sfx.Reveal(); break;
                case "result":
                    if (view.allBonus) Sfx.Bonus();
                    else if (view.judgments != null && view.judgments.TryGetValue(clientId, out var j)) { if (j) Sfx.Ok(); else Sfx.Ng(); }
                    break;
                case "final": Sfx.Final(); break;
            }
        }

        void ShowScreen(Scr s)
        {
            if (current == s) return;
            current = s;
            foreach (var x in screens) x.go.SetActive(x == s);
            s.content.anchoredPosition = Vector2.zero;
            s.scroll.velocity = Vector2.zero;
            if (s != sReveal && s != sResult && s != sFinal) ClearCardTextures();
        }

        string GenresText(List<string> g) => g == null || g.Count == 0 ? "すべてのジャンル" : string.Join("・", g);

        string RulesText()
        {
            var parts = new List<string> { "お題：" + Modes.Label(view.mode) };
            if (view.mode == Modes.Bring)
            {
                parts.Add("1人" + view.bringCount + "個持ち寄り");
                if (view.mixCount > 0) parts.Add("ジャンルのお題" + view.mixCount + "個まぜる（" + GenresText(view.genres) + "）");
                parts.Add(view.roundsSetting == 0 ? "山札ぜんぶ遊ぶ" : view.roundsSetting + "ラウンド");
            }
            else
            {
                parts.Add(GenresText(view.genres));
                parts.Add(view.totalRounds + "ラウンド");
            }
            parts.Add("制限時間" + view.timeLimit + "秒");
            parts.Add(view.hostPlays ? "ホストも回答" : "ホストは判定だけ");
            return string.Join("\n", parts);
        }

        static string ModeDescription(string m) =>
            m == Modes.Host ? "ホストが毎回お題を選んだり、自分で書いたりします。お題ノートからも選べます。" :
            m == Modes.Bring ? "みんなが決まった数のお題を出し合って、全部まぜてランダムに出題します。誰のお題かは公開まで秘密！" :
            "選んだジャンルからランダムに出題。ホストも含めて、誰もお題を知りません。";

        // 値に合わせた雰囲気の言葉と色
        static readonly Color MoodCalm = UIKit.Teal, MoodMid = UIKit.Hex("#f5a524"), MoodHot = UIKit.Coral, MoodWild = UIKit.Hex("#8b5cf6");
        static (string, Color) RoundsMood(int v) =>
            v == 0 ? ("持ち寄ったお題をぜんぶ遊ぶ", MoodWild) :
            v <= 3 ? ("サクッとおためし", MoodCalm) :
            v <= 7 ? ("ちょうどいい", MoodCalm) :
            v <= 12 ? ("たっぷり遊ぶ", MoodMid) :
            v <= 20 ? ("長期戦", MoodHot) : ("耐久レース！", MoodWild);
        static (string, Color) TimeMood(int v) =>
            v <= 15 ? ("電光石火！", MoodWild) :
            v <= 30 ? ("サクサク", MoodHot) :
            v <= 60 ? ("ふつう", MoodCalm) :
            v <= 100 ? ("じっくり描ける", MoodCalm) : ("のんびり", MoodMid);
        static (string, Color) BringMood(int v) =>
            v <= 2 ? ("かるめ", MoodCalm) : v <= 5 ? ("ほどよく", MoodMid) : ("どっさり", MoodHot);
        static (string, Color) MixMood(int v) =>
            v == 0 ? ("持ち寄りのお題だけ", MoodCalm) : v <= 3 ? ("ちょい足し", MoodCalm) : v <= 9 ? ("けっこう混ぜる", MoodMid) : ("ジャンル多め", MoodHot);

        void RenderLobby()
        {
            lobbyCode.text = roomCode;
            int conn = view.players.Count(p => p.connected);
            lobbyCount.text = "参加者（" + conn + "/" + GameHost.MaxPlayers + "人）";
            UIKit.ClearChildren(lobbyPlayers);
            for (int i = 0; i < view.players.Count; i++) PlayerRow(lobbyPlayers, view.players[i], i, false, 0);
            lobbySettings.gameObject.SetActive(isHost);
            lobbyWait.gameObject.SetActive(!isHost);
            lobbyRules.text = RulesText();
            if (!isHost) return;

            for (int i = 0; i < modeBtns.Count; i++) StyleChoice(modeBtns[i], host.Mode == ModeIds[i]);
            modeDesc.text = ModeDescription(host.Mode);
            bool bring = host.Mode == Modes.Bring;
            bringArea.gameObject.SetActive(bring);
            genreTitle.text = bring ? "まぜるお題・足りないときのお題のジャンル（いくつでも）" :
                host.Mode == Modes.Host ? "おすすめのお題に使うジャンル（いくつでも）" : "お題のジャンル（いくつでも）";
            StyleChoice(btnAllGenres, host.Genres.Count == 0);
            foreach (var kv in genreBtns) StyleChoice(kv.Value, host.Genres.Contains(kv.Key));

            dialRounds.Min = bring ? 0 : GameHost.RoundsMin;
            dialRounds.SetValue(host.RoundsSetting, false);
            dialTime.SetValue(host.TimeLimit, false);
            dialBring.SetValue(host.BringCount, false);
            dialMix.SetValue(host.MixCount, false);

            btnHostPlays.Text = host.HostPlays ? "ホストも回答する：ON" : "ホストも回答する：OFF（判定だけ）";
            StyleChoice(btnHostPlays, host.HostPlays);
            bool enough = conn >= 2;
            btnStart.Interactable = enough;
            btnStart.Text = enough ? "ゲーム開始" : "あと1人以上まっています…";
        }

        static void StyleChoice(UIKit.Btn b, bool on)
        {
            b.SetColors(on ? UIKit.Coral : UIKit.Cream, on ? Color.white : UIKit.Ink);
            b.border.color = on ? UIKit.CoralD : UIKit.Line;
        }

        // ----- 持ち寄り -----
        void RenderCollect()
        {
            var me = Me;
            int n = Mathf.Max(1, view.bringCount);
            var key = roomCode + ":" + n;
            if (collectKey != key || collectFields.Count != n)
            {
                collectKey = key;
                collectEditing = false;
                UIKit.ClearChildren(collectSlots);
                collectFields.Clear();
                for (int i = 0; i < n; i++)
                {
                    var f = MakeField(collectSlots, "お題 " + (i + 1) + " を入力（40文字まで）", "お題 " + (i + 1) + "（タップして入力）", GameHost.MaxTopicLen, 28, 80, _ => UpdateCollectButton());
                    collectFields.Add(f);
                }
            }
            collectInfo.text = "1人 " + n + " 個のお題を出してね。誰のお題かは公開まで秘密！";
            int done = view.players.Count(p => p.connected && p.submitted);
            int total = view.players.Count(p => p.connected);
            collectProgress.text = "提出した人：" + done + " / " + total + " 人　（集まったお題 " + view.broughtTotal + " 個）";
            bool submitted = me != null && me.submitted && !collectEditing;
            collectInput.gameObject.SetActive(!submitted);
            collectSent.gameObject.SetActive(submitted);
            collectHost.gameObject.SetActive(isHost);
            UIKit.ClearChildren(collectStatus);
            foreach (var p in view.players)
            {
                if (!p.connected) continue;
                var chip = UIKit.Img(collectStatus, "Chip", p.submitted ? UIKit.Hex("#dff5ec") : UIKit.Hex("#f5ede5"), UIKit.Round, 2.5f);
                var t = UIKit.Label(chip.transform, (p.submitted ? "✓ " : "… ") + p.name, 24, p.submitted ? UIKit.Ok : UIKit.Muted);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIKit.Stretch(t.rectTransform, 8, 8, 0, 0);
            }
            UpdateCollectButton();
        }

        List<string> CollectValues() => collectFields.Select(f => f.Value.Trim()).Where(v => v.Length > 0).Distinct().ToList();

        UIKit.Btn btnBringSubmit;
        void UpdateCollectButton()
        {
            if (btnBringSubmit == null) return;
            int have = CollectValues().Count, need = collectFields.Count;
            btnBringSubmit.Interactable = have > 0;
            btnBringSubmit.Text = have >= need ? "このお題で出す" : "このお題で出す（" + have + " / " + need + "）";
        }

        void FillCollectRandom()
        {
            var have = new HashSet<string>(CollectValues());
            var fromNote = new Queue<string>(TopicNote.Random(collectFields.Count, rng, have));
            var cats = view.genres.Count > 0 ? view.genres : Topics.Categories;
            var genrePool = cats.SelectMany(c => Topics.ByCategory.TryGetValue(c, out var a) ? a : new string[0])
                .Where(t => !have.Contains(t)).OrderBy(_ => rng.Next()).ToList();
            int gi = 0;
            foreach (var f in collectFields)
            {
                if (f.Value.Trim().Length > 0) continue;
                string t = fromNote.Count > 0 ? fromNote.Dequeue() : gi < genrePool.Count ? genrePool[gi++] : null;
                if (t == null) break;
                f.Set(t, false);
            }
            UpdateCollectButton();
        }

        void SubmitCollect()
        {
            var list = CollectValues();
            if (list.Count == 0) { Toast("お題を1つ以上入れてください"); return; }
            collectEditing = false;
            if (isHost) host.SubmitTopics(clientId, list);
            else Send("host", new D { { "t", "topics" }, { "list", list.Cast<object>().ToList() } });
            Toast("お題を出しました！");
        }

        // ----- お題 -----
        int topicKey = -1;
        void RenderTopic()
        {
            topicRound.text = "ラウンド " + view.round + " / " + view.totalRounds;
            topicHost.gameObject.SetActive(isHost);
            topicWait.gameObject.SetActive(!isHost);
            if (isHost)
            {
                topicText.text = host.Topic;
                if (topicKey != view.round) { topicKey = view.round; fTopic.Set("", false); fExample.Set("", false); }
            }
            RenderScores(topicScores, null);
        }

        // ----- 回答 -----
        void RenderAnswer()
        {
            var key = roomCode + ":" + view.round + ":" + view.topic;
            if (key != answerKey)
            {
                answerKey = key;
                localSubmitted = false;
                pad.ResetPad();
                fAnswer.Set("", false);
                SetMode(answerMode);
            }
            answerEndsAt = Time.realtimeSinceStartup + (float)(view.remaining / 1000.0);
            ansRound.text = "ラウンド " + view.round + " / " + view.totalRounds;
            ansTopic.text = view.topic;
            var me = Me;
            bool part = AmParticipant;
            bool submitted = localSubmitted || (me != null && me.submitted);
            ansInput.gameObject.SetActive(part && !submitted);
            ansSent.gameObject.SetActive(part && submitted);
            bool judgeOnly = isHost && !view.hostPlays;
            ansSpectate.gameObject.SetActive(!part);
            ansSpectateText.text = judgeOnly ? "あなたは判定役です。みんなの回答を待っています" : "途中参加なので、次のラウンドから参加できます";
            UIKit.ClearChildren(ansStatus);
            foreach (var id in view.participants)
            {
                var p = view.Player(id);
                if (p == null) continue;
                var chip = UIKit.Img(ansStatus, "Chip", p.submitted ? UIKit.Hex("#dff5ec") : UIKit.Hex("#f5ede5"), UIKit.Round, 2.5f);
                var t = UIKit.Label(chip.transform, (p.submitted ? "✓ " : "… ") + p.name + (p.connected ? "" : "（切断）"), 24,
                    p.submitted ? UIKit.Ok : UIKit.Muted);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIKit.Stretch(t.rectTransform, 8, 8, 0, 0);
            }
            UpdateSubmit();
            TickTimer();
        }

        void TickTimer()
        {
            if (view == null || view.phase != "answer" || current != sAnswer) return;
            float rem = Mathf.Max(0, answerEndsAt - Time.realtimeSinceStartup);
            int sec = Mathf.CeilToInt(rem);
            bool hurry = sec <= 10;
            if (sec != lastTickSec) { lastTickSec = sec; if (sec > 0 && sec <= 5) Sfx.Tick(); }
            ansTimer.text = sec.ToString();
            ansTimer.color = hurry ? UIKit.Ng : UIKit.Ink;
            float frac = Mathf.Clamp01(rem / Mathf.Max(1, view.timeLimit));
            ansBarFill.anchorMax = new Vector2(frac, 1);
            ansBarFill.GetComponent<Image>().color = hurry ? UIKit.Ng : UIKit.Teal;
            if (rem <= 0 && AmParticipant && !localSubmitted)
            {
                var me = Me;
                if (me == null || !me.submitted) AutoSubmit();
            }
        }

        Answer CurrentAnswer(string mode)
        {
            if (mode == "text") return Answer.Text(fAnswer.Value);
            return Answer.Draw(pad.strokes);
        }

        void Submit()
        {
            if (localSubmitted) return;
            var a = CurrentAnswer(answerMode);
            if (a.IsNone) { Toast(answerMode == "text" ? "答えを入力してください" : "答えを書いてください"); return; }
            localSubmitted = true;
            Sfx.Submit();
            SendAnswer(a);
            if (view != null && view.phase == "answer") RenderAnswer();
        }

        void AutoSubmit()
        {
            localSubmitted = true;
            var a = CurrentAnswer(answerMode);
            if (a.IsNone) a = CurrentAnswer(answerMode == "text" ? "draw" : "text");
            SendAnswer(a);
            Toast("時間切れ！ 書いたところまで送信しました");
            if (view != null && view.phase == "answer") RenderAnswer();
        }

        void SetMode(string m)
        {
            answerMode = m;
            drawArea.gameObject.SetActive(m == "draw");
            textArea.gameObject.SetActive(m == "text");
            StyleTab(tabDraw, m == "draw");
            StyleTab(tabText, m == "text");
            UpdateSubmit();
        }

        static void StyleTab(UIKit.Btn b, bool on)
        {
            b.SetColors(on ? UIKit.Hex("#fffaf0") : Color.white, on ? UIKit.Ink : UIKit.Muted);
            b.border.color = on ? UIKit.Ink : UIKit.Line;
        }

        void UpdateSubmit()
        {
            if (btnSubmit == null) return;
            btnSubmit.Interactable = !CurrentAnswer(answerMode).IsNone;
            btnUndo.Interactable = pad.CanUndo;
            btnRedo.Interactable = pad.CanRedo;
            btnClear.Interactable = pad.CanUndo;
        }

        void SetPenSize(string s)
        {
            pad.size = s; pad.eraser = false;
            RefreshTools();
        }

        void SetPenColor(int i)
        {
            pad.color = PenColors[i]; pad.eraser = false;
            RefreshTools();
        }

        void RefreshTools()
        {
            var sizes = new[] { "s", "m", "l" };
            for (int i = 0; i < sizeBtns.Count; i++) StyleTab(sizeBtns[i], !pad.eraser && pad.size == sizes[i]);
            StyleTab(btnEraser, pad.eraser);
            for (int i = 0; i < colorRings.Count; i++) colorRings[i].color = (!pad.eraser && pad.color == PenColors[i]) ? UIKit.Ink : new Color(0, 0, 0, 0);
        }

        // ----- 公開・判定 -----
        void RenderReveal()
        {
            if (view == null || view.phase != "reveal") return;
            revRound.text = "ラウンド " + view.round + " / " + view.totalRounds + "　回答オープン！";
            revTopic.text = view.topic;
            SetInfoLine(revExample);
            ClearCardTextures();
            UIKit.ClearChildren(revAnswers);
            foreach (var id in view.participants)
            {
                view.answers.TryGetValue(id, out var a);
                bool? judge = null;
                if (isHost && host.DraftJudge.TryGetValue(id, out var j)) judge = j;
                AnswerCard(revAnswers, id, view.Player(id)?.name, a, null, null, isHost, judge);
            }
            revHost.gameObject.SetActive(isHost);
            revWait.gameObject.SetActive(!isHost);
            if (isHost) btnConfirm.Interactable = host.AllJudged;
        }

        void OnJudge(string id, bool ok)
        {
            if (host == null) return;
            host.Judge(id, ok);
            RenderReveal();
        }

        // ----- 結果 -----
        void RenderResult()
        {
            resRound.text = "ラウンド " + view.round + " / " + view.totalRounds + "　結果";
            resTopic.text = view.topic;
            resBonus.gameObject.SetActive(view.allBonus);
            SetInfoLine(resExample);
            ClearCardTextures();
            UIKit.ClearChildren(resAnswers);
            foreach (var id in view.participants)
            {
                view.answers.TryGetValue(id, out var a);
                bool? ok = view.judgments != null && view.judgments.TryGetValue(id, out var j) ? j : (bool?)null;
                int? pts = view.roundPoints != null && view.roundPoints.TryGetValue(id, out var p) ? p : (int?)null;
                AnswerCard(resAnswers, id, view.Player(id)?.name, a, ok, pts, false, null);
            }
            RenderScores(resScores, view.roundPoints);
            btnNext.SetActive(isHost);
            btnNext.Text = view.round >= view.totalRounds ? "最終結果へ" : "次のラウンドへ";
            resWait.gameObject.SetActive(!isHost);
        }

        // ----- 最終結果 -----
        void RenderFinal()
        {
            UIKit.ClearChildren(finRanking);
            var sorted = view.players.Select((p, i) => (p, i)).OrderByDescending(x => x.p.score).ToList();
            int rank = 0, prev = int.MinValue;
            for (int k = 0; k < sorted.Count; k++)
            {
                var (p, i) = sorted[k];
                if (p.score != prev) { rank = k + 1; prev = p.score; }
                var row = UIKit.Img(finRanking, "Rank", rank == 1 ? UIKit.Hex("#fff1c7") : UIKit.Cream, UIKit.Round, 1.6f);
                if (rank == 1) UIKit.Border(row.transform, UIKit.Gold, 1.4f);
                UIKit.HL(row, 14, 14, TextAnchor.MiddleLeft, false).padding = new RectOffset(18, 22, 12, 12);
                UIKit.LE(row, 84);
                var medal = UIKit.Label(row.transform, rank == 1 ? "1位" : rank == 2 ? "2位" : rank == 3 ? "3位" : rank + "位", 30,
                    rank == 1 ? UIKit.Hex("#c98a00") : rank == 2 ? UIKit.Hex("#8a8f99") : rank == 3 ? UIKit.Hex("#b0703a") : UIKit.Muted);
                UIKit.LE(medal, -1, -1, 70, 0);
                UIKit.Avatar(row.transform, p.name, i, 48);
                var nm = UIKit.Label(row.transform, p.name, 32, UIKit.Ink, TextAnchor.MiddleLeft);
                UIKit.LE(nm, -1, -1, -1, 1);
                var sc = UIKit.Label(row.transform, p.score + "点", 38, UIKit.Ink, TextAnchor.MiddleRight);
                UIKit.LE(sc, -1, -1, 120, 0);
            }

            HistRound best = null;
            float bestRate = -1;
            foreach (var h in view.history ?? new List<HistRound>())
            {
                if (h.entries.Count == 0) continue;
                float rate = (float)h.entries.Count(x => x.correct) / h.entries.Count;
                if (rate > bestRate) { best = h; bestRate = rate; }
            }
            finBest.gameObject.SetActive(best != null);
            ClearCardTextures();
            UIKit.ClearChildren(finBestAnswers);
            if (best != null)
            {
                finBestTopic.text = "ラウンド" + best.round + "「" + best.topic + "」";
                int ok = best.entries.Count(x => x.correct);
                finBestRate.text = best.entries.Count + "人中 " + ok + "人が成功" + (best.allBonus ? "（全員成功！）" : "") +
                    (best.topicBy != "" ? "　出題：" + best.topicBy + " さん" : "");
                foreach (var e in best.entries) AnswerCard(finBestAnswers, e.id, e.name, e.answer, e.correct, null, false, null);
            }
            finHost.gameObject.SetActive(isHost);
            finWait.gameObject.SetActive(!isHost);
        }

        // ----- 共通パーツ -----
        void PlayerRow(Transform parent, PlayerInfo p, int idx, bool withScore, int gain)
        {
            var row = UIKit.Img(parent, "Player", UIKit.Cream, UIKit.Round, 1.8f);
            UIKit.HL(row, 0, 12, TextAnchor.MiddleLeft, false).padding = new RectOffset(14, 18, 10, 10);
            UIKit.LE(row, 70);
            UIKit.Avatar(row.transform, p.name, idx, 46);
            var nm = UIKit.Label(row.transform, p.name + (withScore && !p.connected ? "（切断）" : ""), 30, UIKit.Ink, TextAnchor.MiddleLeft);
            nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.LE(nm, -1, -1, -1, 1);
            if (!withScore)
            {
                if (p.isHost) Tag(row.transform, "ホスト", UIKit.Gold, UIKit.Ink);
                if (p.id == clientId) Tag(row.transform, "あなた", UIKit.Teal, Color.white);
                if (!p.connected) Tag(row.transform, "切断", UIKit.Hex("#dddddd"), UIKit.Hex("#777777"));
            }
            else
            {
                if (gain > 0) { var g = UIKit.Label(row.transform, "+" + gain, 26, UIKit.CoralD, TextAnchor.MiddleRight); UIKit.LE(g, -1, -1, 60, 0); }
                var sc = UIKit.Label(row.transform, p.score + "点", 32, UIKit.Ink, TextAnchor.MiddleRight);
                UIKit.LE(sc, -1, -1, 100, 0);
            }
        }

        void Tag(Transform parent, string text, Color bg, Color fg)
        {
            var img = UIKit.Img(parent, "Tag", bg, UIKit.Round, 3f);
            var t = UIKit.Label(img.transform, text, 22, fg);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Stretch(t.rectTransform);
            UIKit.LE(img, 40, 40, 96, 0);
        }

        void RenderScores(RectTransform list, Dictionary<string, int> gains)
        {
            UIKit.ClearChildren(list);
            var sorted = view.players.Select((p, i) => (p, i)).OrderByDescending(x => x.p.score).ToList();
            foreach (var (p, i) in sorted)
            {
                int g = 0;
                if (gains != null) gains.TryGetValue(p.id, out g);
                PlayerRow(list, p, i, true, g);
            }
        }

        void AnswerCard(Transform parent, string id, string name, Answer a, bool? correct, int? points, bool judgeButtons, bool? judgeValue)
        {
            a = a ?? Answer.None;
            name = name ?? "?";
            var card = UIKit.Img(parent, "AnswerCard", Color.white, UIKit.Round, 1.4f);
            var sh = card.gameObject.AddComponent<Shadow>();
            sh.effectColor = UIKit.Alpha(UIKit.Ink, 0.08f); sh.effectDistance = new Vector2(0, -5);
            UIKit.Border(card.transform, correct == true ? UIKit.Ok : correct == false ? UIKit.Ng : UIKit.Line, 1.2f);
            UIKit.VL(card, 12, 8);

            var who = UIKit.Rect("Who", card.transform);
            UIKit.HL(who, 0, 8, TextAnchor.MiddleLeft, false);
            UIKit.LE(who, 40);
            int idx = view != null ? view.PlayerIndex(id) : 0;
            UIKit.Avatar(who, name, idx, 34);
            var nm = UIKit.Label(who, name, 24, UIKit.Ink, TextAnchor.MiddleLeft);
            UIKit.LE(nm, -1, -1, -1, 1);

            float cellW = ((GridLayoutGroup)parent.GetComponent<GridLayoutGroup>()).cellSize.x;
            float bodySize = cellW - 24;
            var body = UIKit.Img(card.transform, "Body", UIKit.Hex("#fffdfa"), UIKit.Round, 2f);
            UIKit.Border(body.transform, UIKit.Line, 2f);
            UIKit.LE(body, bodySize, bodySize);
            if (a.type == "draw")
            {
                var raw = UIKit.Rect("Drawing", body.transform).gameObject.AddComponent<RawImage>();
                UIKit.Stretch(raw.rectTransform, 3, 3, 3, 3);
                var tex = StrokeRenderer.MakeTexture(a.strokes, 256);
                cardTextures.Add(tex);
                raw.texture = tex;
                var btn = body.gameObject.AddComponent<Button>();
                var strokes = a.strokes;
                btn.onClick.AddListener(() => OpenViewer(name, strokes));
            }
            else
            {
                var t = UIKit.Label(body.transform, a.type == "text" ? a.text : "（無回答）", a.type == "text" ? 40 : 26,
                    a.type == "text" ? UIKit.Ink : UIKit.Muted);
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 16;
                t.resizeTextMaxSize = 48;
                t.verticalOverflow = VerticalWrapMode.Truncate;
                UIKit.Stretch(t.rectTransform, 10, 10, 10, 10);
            }

            if (correct != null)
            {
                var stamp = UIKit.Label(body.transform, correct.Value ? "○" : "×", 96, correct.Value ? UIKit.Ok : UIKit.Ng);
                var srt = stamp.rectTransform;
                srt.anchorMin = srt.anchorMax = new Vector2(1, 1);
                srt.pivot = new Vector2(1, 1);
                srt.sizeDelta = new Vector2(110, 110);
                srt.anchoredPosition = new Vector2(4, 10);
                srt.localRotation = Quaternion.Euler(0, 0, 12);
                var outline = stamp.gameObject.AddComponent<Outline>();
                outline.effectColor = Color.white; outline.effectDistance = new Vector2(3, -3);
            }
            if (points != null)
            {
                var pt = UIKit.Label(card.transform, points.Value > 0 ? "+" + points.Value + "点" : "0点", 30, points.Value > 0 ? UIKit.CoralD : UIKit.Ink);
                UIKit.LE(pt, 44);
            }
            if (judgeButtons)
            {
                var row = UIKit.Rect("Judge", card.transform);
                UIKit.HL(row, 0, 8);
                UIKit.LE(row, 60);
                var okB = UIKit.Button(row, "○ 成功", judgeValue == true ? UIKit.Ok : Color.white, judgeValue == true ? Color.white : UIKit.Ink, 24, 56, () => OnJudge(id, true), false, 2f);
                var ngB = UIKit.Button(row, "× 失敗", judgeValue == false ? UIKit.Ng : Color.white, judgeValue == false ? Color.white : UIKit.Ink, 24, 56, () => OnJudge(id, false), false, 2f);
                if (judgeValue == true) okB.border.color = UIKit.Ok;
                if (judgeValue == false) ngB.border.color = UIKit.Ng;
            }
        }

        void ClearCardTextures()
        {
            foreach (var t in cardTextures) if (t) Destroy(t);
            cardTextures.Clear();
        }

        void OpenViewer(string name, List<Stroke> strokes)
        {
            viewerName.text = name + " さんの回答";
            if (viewerImage.texture) Destroy(viewerImage.texture);
            viewerImage.texture = StrokeRenderer.MakeTexture(strokes, 512);
            viewerRoot.gameObject.SetActive(true);
            viewerRoot.SetAsLastSibling();
        }

        // ============================================================
        //  トースト・モーダル
        // ============================================================
        void Toast(string msg)
        {
            toastText.text = msg;
            toastGroup.alpha = 1;
            toastUntil = Time.unscaledTime + 2.4f;
            toastGroup.transform.SetAsLastSibling();
        }

        void Modal(string text, params (string label, bool primary, Action onClick)[] buttons)
        {
            modalText.text = text;
            UIKit.ClearChildren(modalButtons);
            foreach (var b in buttons)
            {
                var cb = b.onClick;
                UIKit.Button(modalButtons, b.label, b.primary ? UIKit.Coral : Color.white, b.primary ? Color.white : UIKit.Ink, 28, 80, () =>
                {
                    CloseModal();
                    cb?.Invoke();
                });
            }
            modalRoot.gameObject.SetActive(true);
            modalRoot.SetAsLastSibling();
        }

        void CloseModal() { if (modalRoot) modalRoot.gameObject.SetActive(false); }

        // ============================================================
        //  レイアウト（画面サイズに合わせる）
        // ============================================================
        void UpdateLayout()
        {
            var size = new Vector2(Screen.width, Screen.height);
            if (size == lastScreen) return;
            lastScreen = size;
            float aspect = size.x / Mathf.Max(1, size.y);
            bool w = aspect >= 1.25f;
            if (w)
            {
                // 横長（パソコン）：高さを基準に拡大縮小
                scaler.referenceResolution = new Vector2(WideW, 860);
                scaler.matchWidthOrHeight = 1f;
            }
            else
            {
                // 縦長（スマホ）：幅を基準に。少し横に広い画面は高さを基準に
                scaler.referenceResolution = new Vector2(ColW, 1280);
                scaler.matchWidthOrHeight = aspect < ColW / 1280f ? 0f : 1f;
            }
            if (w != wide || flips.Count > 0) ApplyWide(w);
            // セーフエリア（スマホのノッチ）
            var sa = Screen.safeArea;
            if (size.x > 0 && size.y > 0)
            {
                safeRoot.anchorMin = new Vector2(sa.xMin / size.x, sa.yMin / size.y);
                safeRoot.anchorMax = new Vector2(sa.xMax / size.x, sa.yMax / size.y);
                safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
            }
        }

        void ApplyWide(bool w)
        {
            wide = w;
            foreach (var sc in screens) sc.content.sizeDelta = new Vector2(w && sc.wideOK ? WideW : ColW, 0);
            if (tbInner != null) tbInner.sizeDelta = new Vector2(w ? WideW : ColW, 0);
            foreach (var f in flips) f.Apply(w);
            foreach (var (g, pad) in answerGrids)
            {
                int n = w ? 4 : 2;
                float cw = (w ? WideW : ColW) - 48 - pad;
                float cell = (cw - 16f * (n - 1)) / n;
                g.constraintCount = n;
                g.cellSize = new Vector2(cell, cell + 132);
            }
            if (padLE != null)
            {
                float p = w ? PadSizeWide : PadSize;
                padLE.preferredHeight = padLE.minHeight = p; padLE.preferredWidth = p;
                if (padRowLE != null) { padRowLE.preferredHeight = padRowLE.minHeight = p; }
            }
        }

        /// <summary>横長なら横並び、縦長なら縦並びになる入れ物（左と右の 2 つ）。</summary>
        (RectTransform left, RectTransform right) TwoCols(Transform parent, float leftW)
        {
            var row = UIKit.Rect("Cols", parent);
            var flip = row.gameObject.AddComponent<Flip>();
            var left = UIKit.Rect("Left", row);
            UIKit.VL(left, 0, 18);
            UIKit.LE(left, -1, -1, leftW, 0, 0).minWidth = leftW;
            var right = UIKit.Rect("Right", row);
            UIKit.VL(right, 0, 18);
            UIKit.LE(right, -1, -1, 0, 1, 0);
            flips.Add(flip);
            flip.Apply(wide);
            return (left, right);
        }

        // ============================================================
        //  画面の組み立て
        // ============================================================
        void BuildUI()
        {
            var cgo = new GameObject("Canvas", typeof(RectTransform));
            DontDestroyOnLoad(cgo);
            canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ColW, 1280);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            cgo.AddComponent<GraphicRaycaster>();

            var bg = UIKit.Img(cgo.transform, "Background", UIKit.Bg);
            bgImg = bg;
            UIKit.Stretch(bg.rectTransform);
            bg.raycastTarget = false;

            safeRoot = UIKit.Rect("Safe", cgo.transform);
            UIKit.Stretch(safeRoot);

            BuildTopBar();
            screensRoot = UIKit.Rect("Screens", safeRoot);
            UIKit.Stretch(screensRoot, 0, 0, 92, 0);
            overlayRoot = UIKit.Rect("Overlay", safeRoot);
            UIKit.Stretch(overlayRoot);

            sHome = NewScreen("Home", true); BuildHome(sHome.content);
            sLobby = NewScreen("Lobby", true); BuildLobby(sLobby.content);
            sCollect = NewScreen("Collect"); BuildCollect(sCollect.content);
            sNote = NewScreen("Note"); BuildNote(sNote.content);
            sTopic = NewScreen("Topic"); BuildTopic(sTopic.content);
            sAnswer = NewScreen("Answer", true); BuildAnswer(sAnswer.content);
            sReveal = NewScreen("Reveal", true); BuildReveal(sReveal.content);
            sResult = NewScreen("Result", true); BuildResult(sResult.content);
            sFinal = NewScreen("Final"); BuildFinal(sFinal.content);
            BuildOverlays();
            BuildSettings();
            topBar.SetActive(false);
        }

        void BuildTopBar()
        {
            var bar = UIKit.Img(safeRoot, "TopBar", UIKit.Alpha(UIKit.Bg, 0.96f));
            topBar = bar.gameObject;
            topBarImg = bar;
            var rt = bar.rectTransform;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, 88); rt.anchoredPosition = Vector2.zero;
            var line = UIKit.Img(bar.transform, "Line", UIKit.Line);
            line.rectTransform.anchorMin = new Vector2(0, 0); line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.sizeDelta = new Vector2(0, 3); line.rectTransform.pivot = new Vector2(0.5f, 0);
            var inner = UIKit.Rect("Inner", bar.transform);
            tbInner = inner;
            inner.anchorMin = new Vector2(0.5f, 0); inner.anchorMax = new Vector2(0.5f, 1);
            inner.sizeDelta = new Vector2(ColW, 0);
            UIKit.HL(inner, 0, 12, TextAnchor.MiddleLeft, false).padding = new RectOffset(190, 24, 14, 14);   // 左は「せってい」ボタンの場所
            tbRoom = UIKit.Label(inner, "部屋 -----", 28, UIKit.Muted, TextAnchor.MiddleLeft);
            UIKit.LE(tbRoom, -1, -1, 250, 0);
            tbMe = UIKit.Label(inner, "", 28, UIKit.Ink, TextAnchor.MiddleRight);
            tbMe.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.LE(tbMe, -1, -1, -1, 1);
            var leave = UIKit.Button(inner, "退出", Color.white, UIKit.Ink, 26, 60, Leave, false, 3f);
            UIKit.LE(leave.bg, 60, 60, 110, 0);
        }

        Scr NewScreen(string name, bool wideOK = false)
        {
            var rt = UIKit.Rect(name, screensRoot);
            UIKit.Stretch(rt);
            var sr = rt.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.scrollSensitivity = 18;                          // 速く動きすぎて酔わないように
            sr.movementType = ScrollRect.MovementType.Clamped;  // ゴムのようなバウンドなし
            sr.inertia = false;
            var vp = UIKit.Img(rt, "Viewport", new Color(1, 1, 1, 0));
            UIKit.Stretch(vp.rectTransform);
            vp.gameObject.AddComponent<RectMask2D>();
            var content = UIKit.Rect("Content", vp.transform);
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = new Vector2(ColW, 0);
            var vl = UIKit.VL(content, 0, 18);
            vl.padding = new RectOffset(24, 24, 20, 90);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.viewport = vp.rectTransform;
            sr.content = content;
            var s = new Scr { go = rt.gameObject, content = content, scroll = sr, wideOK = wideOK };
            screens.Add(s);
            rt.gameObject.SetActive(false);
            return s;
        }

        Field MakeField(Transform parent, string title, string placeholder, int maxLen, int fontSize, float height, Action<string> onChanged)
        {
            var f = new Field { Title = title, Placeholder = placeholder, MaxLen = maxLen, OnChanged = onChanged };
            var box = UIKit.Img(parent, "Field", UIKit.Hex("#fffdfa"), UIKit.Round, 1.8f);
            UIKit.Border(box.transform, UIKit.Line, 1.6f);
            UIKit.LE(box, height, height);
            if (NetBridge.NativeTextInput)
            {
                // WebGL：タップすると HTML の入力欄が開く（日本語入力できる）
                var t = UIKit.Label(box.transform, placeholder, fontSize, UIKit.Muted, TextAnchor.MiddleLeft);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIKit.Stretch(t.rectTransform, 22, 22, 0, 0);
                f.valueText = t;
                var b = box.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() => AskText(f.Title, f.Value, f.MaxLen, f.Placeholder, v => f.Set(v, true)));
            }
            else
            {
                // エディタ：Unity の入力欄
                var t = UIKit.Label(box.transform, "", fontSize, UIKit.Ink, TextAnchor.MiddleLeft, "Text");
                t.supportRichText = false;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIKit.Stretch(t.rectTransform, 22, 22, 0, 0);
                var ph = UIKit.Label(box.transform, placeholder, fontSize, UIKit.Alpha(UIKit.Muted, 0.7f), TextAnchor.MiddleLeft, "Placeholder");
                UIKit.Stretch(ph.rectTransform, 22, 22, 0, 0);
                var input = box.gameObject.AddComponent<InputField>();
                input.textComponent = t;
                input.placeholder = ph;
                input.characterLimit = maxLen;
                input.lineType = InputField.LineType.SingleLine;
                input.onValueChanged.AddListener(v => { f.Value = v; f.OnChanged?.Invoke(v); });
                f.input = input;
            }
            f.Set("", false);
            return f;
        }

        Text Title(Transform parent, string s, int size = 34)
        {
            var t = UIKit.Label(parent, s, size, UIKit.Ink, TextAnchor.MiddleLeft);
            return t;
        }

        Text Waiting(Transform parent, string s)
        {
            var t = UIKit.Label(parent, s, 30, UIKit.Ink);
            t.gameObject.AddComponent<WaitingDots>();
            return t;
        }

        Text TopicCard(Transform parent, int fontSize = 40)
        {
            var c = UIKit.Img(parent, "TopicCard", UIKit.Ink, UIKit.Round, 1f);
            UIKit.VL(c, 26, 0, TextAnchor.MiddleCenter);
            var t = UIKit.Label(c.transform, "", fontSize, Color.white);
            return t;
        }

        Text RoundLabel(Transform parent)
        {
            return UIKit.Label(parent, "", 30, UIKit.CoralD, TextAnchor.MiddleLeft);
        }

        RectTransform Grid(Transform parent, bool responsive = true, float pad = 0)
        {
            var rt = UIKit.Rect("Answers", parent);
            var g = rt.gameObject.AddComponent<GridLayoutGroup>();
            float w = (ColW - 48 - pad - 16) / 2f;
            g.cellSize = new Vector2(w, w + 132);
            g.spacing = new Vector2(16, 16);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 2;
            g.childAlignment = TextAnchor.UpperLeft;
            if (responsive) answerGrids.Add((g, pad));
            return rt;
        }

        // ----- ホーム -----
        void BuildHome(Transform c)
        {
            var (colL, colR) = TwoCols(c, 470);
            var hero = UIKit.Rect("Hero", colL);
            UIKit.VL(hero, 0, 8);
            UIKit.LE(hero, 260);
            var logo = UIKit.Rect("Logo", hero);
            UIKit.LE(logo, 110);
            var a = UIKit.Img(logo, "A", UIKit.Coral, UIKit.Circle); a.type = Image.Type.Simple;
            var b = UIKit.Img(logo, "B", UIKit.Alpha(UIKit.Teal, 0.85f), UIKit.Circle); b.type = Image.Type.Simple;
            foreach (var (img, x) in new[] { (a, -34f), (b, 34f) })
            {
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.sizeDelta = new Vector2(104, 104);
                img.rectTransform.anchoredPosition = new Vector2(x, 0);
                img.gameObject.AddComponent<Bob>().amp = x > 0 ? -10 : 10;
            }
            UIKit.Label(hero, "以心伝心ゲーム", 60, UIKit.Ink);
            UIKit.Label(hero, "同じお題に答えて、みんなの心がそろうか試そう！", 26, UIKit.Muted);

            var card = UIKit.Card(colR);
            UIKit.Label(card, "なまえ", 24, UIKit.Muted, TextAnchor.MiddleLeft);
            fName = MakeField(card, "なまえを入力（10文字まで・空欄ならゲスト）", "タップして入力（空欄ならゲスト）", 10, 32, 90, null);
            fName.Set(myName, false);
            UIKit.Button(card, "部屋を作る（ホスト）", UIKit.Coral, Color.white, 34, 96, () =>
            {
                if (!ReadName()) return;
                if (!NetBridge.Available) { SetHomeStatus("エディタでは通信できません。WebGL でビルドして試してください。"); return; }
                StartHost();
            });
            UIKit.Label(card, "または", 24, UIKit.Muted);
            UIKit.Label(card, "部屋コード", 24, UIKit.Muted, TextAnchor.MiddleLeft);
            fCode = MakeField(card, "部屋コード（5文字）を入力", "例：K7QM2", 5, 40, 90, null);
            UIKit.Button(card, "部屋に参加する", UIKit.Teal, Color.white, 34, 96, () =>
            {
                if (!ReadName()) return;
                var code = new string(fCode.Value.ToUpperInvariant().Where(ch => (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')).ToArray());
                if (code.Length != CodeLen) { SetHomeStatus("部屋コード（" + CodeLen + "文字）を入力してください"); return; }
                if (!NetBridge.Available) { SetHomeStatus("エディタでは通信できません。WebGL でビルドして試してください。"); return; }
                StartGuest(code);
            });
            homeStatus = UIKit.Label(card, "", 26, UIKit.CoralD);
            UIKit.Button(colR, "お題ノート（自分のお題を作る）", UIKit.Gold, UIKit.Ink, 30, 86, OpenNote, true, 1.6f);

            var how = UIKit.Card(colR, 26, 8, UIKit.Cream);
            colL.GetComponentInParent<Flip>().OnApply += w => how.SetParent(w ? colL : colR, false);
            UIKit.Label(how, "あそびかた", 28, UIKit.Ink, TextAnchor.MiddleLeft);
            UIKit.Label(how,
                "①ホストが部屋を作って、部屋コードを友だちに伝えます。\n" +
                "②お題が出たら、制限時間内に手書きか文字で答えます。ほかの人の答えは見えません。\n" +
                "③全員の答えを同時に公開。そろったかどうか、ホストが「成功」「失敗」を判定します。\n" +
                "④成功で1点。全員成功ならみんなにボーナス2点！\n" +
                "お題の出し方は「ランダム」「ホストが出す」「みんなで持ち寄り」から選べます。",
                24, UIKit.Muted, TextAnchor.UpperLeft);
        }

        // ----- 待機室 -----
        void BuildLobby(Transform c)
        {
            var (colL, colR) = TwoCols(c, 460);
            var codeCard = UIKit.Card(colL);
            UIKit.Label(codeCard, "部屋コード", 24, UIKit.Muted);
            lobbyCode = UIKit.Label(codeCard, "-----", 84, UIKit.Ink);
            var copyRow = UIKit.Rect("CopyRow", codeCard);
            UIKit.HL(copyRow, 0, 0, TextAnchor.MiddleCenter, false);
            UIKit.LE(copyRow, 60);
            var copy = UIKit.Button(copyRow, "コードをコピー", Color.white, UIKit.Ink, 24, 60, () =>
            {
                NetBridge.CopyText(roomCode);
                Toast("部屋コードをコピーしました");
            }, false, 3f);
            UIKit.LE(copy.bg, 60, 60, 260, 0);

            var players = UIKit.Card(colL);
            lobbyCount = Title(players, "参加者");
            lobbyPlayers = UIKit.Rect("List", players);
            UIKit.VL(lobbyPlayers, 0, 10);

            lobbySettings = UIKit.Rect("Settings", colR);
            UIKit.VL(lobbySettings, 0, 18);

            // お題の出し方
            var modeCard = UIKit.Card(lobbySettings);
            Title(modeCard, "お題の出し方");
            var modeLabels = new[] { "ランダム\n誰も知らない", "ホストが出す\n選ぶ・書く", "みんなで持ち寄り\n全部まぜて出題" };
            var modeRow = UIKit.Rect("Modes", modeCard);
            UIKit.HL(modeRow, 0, 10);
            UIKit.LE(modeRow, 110);
            for (int i = 0; i < ModeIds.Length; i++)
            {
                var id = ModeIds[i];
                var b = UIKit.Button(modeRow, modeLabels[i], UIKit.Cream, UIKit.Ink, 24, 106, () => host?.SetMode(id), false, 1.6f);
                b.label.horizontalOverflow = HorizontalWrapMode.Wrap;
                b.label.lineSpacing = 1.15f;
                modeBtns.Add(b);
            }
            modeDesc = UIKit.Label(modeCard, "", 24, UIKit.Muted, TextAnchor.UpperLeft);

            // 持ち寄りの設定
            bringArea = UIKit.Card(lobbySettings);
            Title(bringArea, "持ち寄りの設定");
            dialBring = Dial.Create(bringArea, "1人が出すお題の数", "個", GameHost.BringMin, GameHost.BringMax, 1, 190, v => host?.SetBringCount(v));
            dialBring.Mood = v => BringMood(v);
            dialMix = Dial.Create(bringArea, "まぜるジャンルのお題", "個", GameHost.MixMin, GameHost.MixMax, 1, 190, v => host?.SetMixCount(v));
            dialMix.Mood = v => MixMood(v);

            // ジャンル（複数選択）
            var genreCard = UIKit.Card(lobbySettings);
            genreTitle = Title(genreCard, "お題のジャンル", 30);
            var grid = UIKit.Rect("Genres", genreCard);
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(196, 66);
            gl.spacing = new Vector2(10, 10);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gl.constraintCount = 3;
            btnAllGenres = UIKit.Button(grid, "すべて", UIKit.Cream, UIKit.Ink, 26, 0, () => host?.SetGenres(null), false, 2f);
            foreach (var g in Topics.Categories)
            {
                var gg = g;
                genreBtns[g] = UIKit.Button(grid, g, UIKit.Cream, UIKit.Ink, 26, 0, () => host?.ToggleGenre(gg), false, 2f);
            }

            // ラウンド数と時間（ダイヤル）
            var dialCard = UIKit.Card(lobbySettings);
            Title(dialCard, "ラウンド数と制限時間");
            UIKit.Label(dialCard, "ダイヤルを回すか、−／＋で調整できます", 22, UIKit.Muted, TextAnchor.MiddleLeft);
            dialRounds = Dial.Create(dialCard, "ラウンド数", "ラウンド", GameHost.RoundsMin, GameHost.RoundsMax, 1, 210, v => host?.SetRounds(v));
            dialRounds.Format = v => v == 0 ? "全部" : v.ToString();
            dialRounds.Mood = v => RoundsMood(v);
            dialTime = Dial.Create(dialCard, "制限時間", "秒", GameHost.TimeMin, GameHost.TimeMax, 5, 210, v => host?.SetTimeLimit(v));
            dialTime.Mood = v => TimeMood(v);

            var startCard = UIKit.Card(lobbySettings);
            btnHostPlays = UIKit.Button(startCard, "", UIKit.Cream, UIKit.Ink, 28, 76, () => host?.SetHostPlays(!host.HostPlays), false, 1.8f);
            UIKit.Label(startCard, "ホストは遊んでいる間この画面を閉じたり、別のタブ・アプリに切り替えたりしないでください（ホストが部屋を管理しています）。",
                22, UIKit.Muted, TextAnchor.UpperLeft);
            btnStart = UIKit.Button(startCard, "ゲーム開始", UIKit.Coral, Color.white, 34, 96, () => host?.StartGame());

            lobbyWait = UIKit.Card(colL);
            Waiting(lobbyWait, "ホストの開始を待っています");
            lobbyRules = UIKit.Label(lobbyWait, "", 24, UIKit.Muted);
        }

        // ----- 持ち寄り -----
        void BuildCollect(Transform c)
        {
            var title = RoundLabel(c);
            title.text = "お題を持ち寄ろう";
            var info = UIKit.Card(c);
            collectInfo = UIKit.Label(info, "", 28, UIKit.Ink);
            collectProgress = UIKit.Label(info, "", 24, UIKit.Muted);

            collectInput = UIKit.Card(c);
            Title(collectInput, "あなたのお題");
            collectSlots = UIKit.Rect("Slots", collectInput);
            UIKit.VL(collectSlots, 0, 10);
            var row = UIKit.Rect("Row", collectInput);
            UIKit.HL(row, 0, 10);
            UIKit.LE(row, 72);
            UIKit.Button(row, "ノートから選ぶ", UIKit.Cream, UIKit.Ink, 26, 68, () => OpenPicker("お題ノートから選ぶ", t =>
            {
                if (CollectValues().Contains(t)) { Toast("もう入っています"); return; }
                var empty = collectFields.FirstOrDefault(f => f.Value.Trim().Length == 0);
                if (empty == null) { Toast("空いている欄がありません"); return; }
                empty.Set(t, true);
            }), false, 1.8f);
            UIKit.Button(row, "おまかせで埋める", UIKit.Cream, UIKit.Ink, 26, 68, FillCollectRandom, false, 1.8f);
            btnBringSubmit = UIKit.Button(collectInput, "このお題で出す", UIKit.Coral, Color.white, 34, 96, SubmitCollect);

            collectSent = UIKit.Card(c);
            UIKit.Label(collectSent, "✓ お題を出しました", 40, UIKit.Ok);
            Waiting(collectSent, "ほかの人を待っています");
            var redo = UIKit.Button(collectSent, "お題を出し直す", Color.white, UIKit.Ink, 26, 70, () => { collectEditing = true; RenderCollect(); }, false, 1.8f);

            var st = UIKit.Card(c);
            Title(st, "提出状況");
            collectStatus = UIKit.Rect("Chips", st);
            var g = collectStatus.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(196, 54);
            g.spacing = new Vector2(10, 10);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 3;

            collectHost = UIKit.Card(c);
            UIKit.Label(collectHost, "全員が出すと自動で始まります。待ちきれないときは締め切れます（足りない分はジャンルのお題で補います）。", 22, UIKit.Muted, TextAnchor.UpperLeft);
            UIKit.Button(collectHost, "締め切って始める", Color.white, UIKit.Ink, 30, 84, () =>
                Modal("持ち寄りを締め切って始めますか？", ("もどる", false, null), ("始める", true, () => host?.CloseCollect())));
        }

        // ----- お題ノート -----
        void BuildNote(Transform c)
        {
            var head = UIKit.Rect("Head", c);
            UIKit.HL(head, 0, 12, TextAnchor.MiddleLeft, false);
            UIKit.LE(head, 70);
            var back = UIKit.Button(head, "← もどる", Color.white, UIKit.Ink, 26, 64, () => ShowScreen(sHome), false, 2.5f);
            UIKit.LE(back.bg, 64, 64, 170, 0);
            var t = UIKit.Label(head, "お題ノート", 40, UIKit.Ink, TextAnchor.MiddleLeft);
            UIKit.LE(t, -1, -1, -1, 1);
            UIKit.Label(c, "自分で考えたお題をためておけます。「みんなで持ち寄り」や「ホストが出す」のときに、ノートからすぐ選べます。お題はこの端末に保存されます。",
                24, UIKit.Muted, TextAnchor.UpperLeft);

            var add = UIKit.Card(c);
            Title(add, "お題を追加");
            fNoteNew = MakeField(add, "新しいお題（40文字まで）", "例：無人島に持っていくなら？", GameHost.MaxTopicLen, 28, 84, null);
            UIKit.Button(add, "ノートに追加", UIKit.Teal, Color.white, 32, 84, () =>
            {
                var v = fNoteNew.Value.Trim();
                if (v.Length == 0) { Toast("お題を入力してください"); return; }
                if (!TopicNote.Add(v)) { Toast(TopicNote.Items.Contains(v) ? "同じお題がもうあります" : "これ以上追加できません"); return; }
                fNoteNew.Set("", false);
                Toast("ノートに追加しました");
                RenderNote();
            });

            var listCard = UIKit.Card(c);
            noteCount = Title(listCard, "保存したお題");
            noteList = UIKit.Rect("List", listCard);
            UIKit.VL(noteList, 0, 10);
        }

        void OpenNote()
        {
            topBar.SetActive(false);
            ShowScreen(sNote);
            RenderNote();
        }

        void RenderNote()
        {
            var items = TopicNote.Items;
            noteCount.text = "保存したお題（" + items.Count + "個）";
            UIKit.ClearChildren(noteList);
            if (items.Count == 0)
            {
                UIKit.Label(noteList, "まだありません。上の欄から追加してみよう！", 24, UIKit.Muted);
                return;
            }
            foreach (var item in items.ToList())
            {
                var topic = item;
                var row = UIKit.Img(noteList, "Item", UIKit.Cream, UIKit.Round, 1.8f);
                UIKit.HL(row, 0, 10, TextAnchor.MiddleLeft, false).padding = new RectOffset(18, 10, 8, 8);
                UIKit.LE(row, 78);
                var lbl = UIKit.Label(row.transform, topic, 26, UIKit.Ink, TextAnchor.MiddleLeft);
                lbl.resizeTextForBestFit = true; lbl.resizeTextMinSize = 16; lbl.resizeTextMaxSize = 26;
                lbl.verticalOverflow = VerticalWrapMode.Truncate;
                UIKit.LE(lbl, -1, -1, -1, 1);
                if (NetBridge.NativeTextInput)
                {
                    var edit = UIKit.Button(row.transform, "直す", Color.white, UIKit.Ink, 22, 58, () =>
                        AskText("お題を直す（空にすると削除）", topic, GameHost.MaxTopicLen, "", v => { TopicNote.Replace(topic, v); RenderNote(); }), false, 2.5f);
                    UIKit.LE(edit.bg, 58, 58, 86, 0);
                }
                var del = UIKit.Button(row.transform, "削除", Color.white, UIKit.Ng, 22, 58, () => { TopicNote.Remove(topic); RenderNote(); }, false, 2.5f);
                UIKit.LE(del.bg, 58, 58, 86, 0);
            }
        }

        // ----- 選択リスト（ノートから選ぶ） -----
        void OpenPicker(string title, Action<string> onPick)
        {
            pickerTitle.text = title;
            UIKit.ClearChildren(pickerList);
            var items = TopicNote.Items;
            if (items.Count == 0)
                UIKit.Label(pickerList, "お題ノートが空です。\nホーム画面の「お題ノート」で作っておくと、ここからすぐ選べます。", 26, UIKit.Muted);
            foreach (var item in items)
            {
                var topic = item;
                var b = UIKit.Button(pickerList, topic, UIKit.Cream, UIKit.Ink, 26, 76, () => { pickerRoot.gameObject.SetActive(false); onPick(topic); }, false, 1.8f);
                b.label.horizontalOverflow = HorizontalWrapMode.Wrap;
                b.label.resizeTextForBestFit = true; b.label.resizeTextMinSize = 16; b.label.resizeTextMaxSize = 26;
            }
            pickerRoot.gameObject.SetActive(true);
            pickerRoot.SetAsLastSibling();
        }

        void AskText(string title, string value, int maxLen, string placeholder, Action<string> cb)
        {
            if (!NetBridge.NativeTextInput) return;
            pendingInput = cb;
            NetBridge.ShowInput(title, value, maxLen, placeholder);
        }

        void SetInfoLine(Text t)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(view.topicBy)) parts.Add("出題：" + view.topicBy + " さん");
            else if (!string.IsNullOrEmpty(view.topicGenre)) parts.Add("ジャンル：" + view.topicGenre);
            if (!string.IsNullOrEmpty(view.example)) parts.Add("答えの例：" + view.example);
            t.gameObject.SetActive(parts.Count > 0);
            t.text = string.Join("　／　", parts);
        }

        // ----- お題 -----
        void BuildTopic(Transform c)
        {
            topicRound = RoundLabel(c);
            topicHost = UIKit.Rect("HostArea", c);
            UIKit.VL(topicHost, 0, 18);
            var card = UIKit.Card(topicHost);
            UIKit.Label(card, "お題", 24, UIKit.Muted);
            topicText = UIKit.Label(card, "", 46, UIKit.Ink);
            var row = UIKit.Rect("Row", card);
            UIKit.HL(row, 0, 12);
            UIKit.LE(row, 76);
            UIKit.Button(row, "別のお題", Color.white, UIKit.Ink, 28, 70, () => host?.ShuffleTopic());
            UIKit.Button(row, "ノートから選ぶ", UIKit.Cream, UIKit.Ink, 26, 70, () => OpenPicker("お題ノートから選ぶ", t => fTopic.Set(t, true)), false, 1.8f);

            var card2 = UIKit.Card(topicHost);
            UIKit.Label(card2, "自分でお題を書く（任意）", 24, UIKit.Muted, TextAnchor.MiddleLeft);
            fTopic = MakeField(card2, "お題を入力（40文字まで）", "例：好きな飲み物は？", 40, 30, 84, null);
            UIKit.Label(card2, "答えの例（任意・公開時にみんなに表示）", 24, UIKit.Muted, TextAnchor.MiddleLeft);
            fExample = MakeField(card2, "答えの例を入力（30文字まで）", "例：お茶", 30, 30, 84, null);
            UIKit.Button(card2, "このお題でスタート", UIKit.Coral, Color.white, 34, 96, () =>
            {
                if (host == null) return;
                var t = fTopic.Value.Trim();
                host.StartRound(t.Length > 0 ? t : host.Topic, fExample.Value);
            });

            topicWait = UIKit.Card(c);
            Waiting(topicWait, "ホストがお題を選んでいます");

            var sc = UIKit.Card(c);
            Title(sc, "いまの得点");
            topicScores = UIKit.Rect("Scores", sc);
            UIKit.VL(topicScores, 0, 8);
        }

        // ----- 回答 -----
        void BuildAnswer(Transform c)
        {
            var (colL, colR) = TwoCols(c, 400);
            var head = UIKit.Rect("Head", colL);
            UIKit.HL(head, 0, 0, TextAnchor.MiddleLeft, true);
            UIKit.LE(head, 64);
            ansRound = RoundLabel(head);
            ansTimer = UIKit.Label(head, "60", 52, UIKit.Ink, TextAnchor.MiddleRight);

            var bar = UIKit.Img(colL, "TimeBar", UIKit.Line, UIKit.Round, 6f);
            UIKit.LE(bar, 14, 14);
            var fill = UIKit.Img(bar.transform, "Fill", UIKit.Teal, UIKit.Round, 6f);
            ansBarFill = fill.rectTransform;
            ansBarFill.anchorMin = Vector2.zero; ansBarFill.anchorMax = Vector2.one;
            ansBarFill.offsetMin = ansBarFill.offsetMax = Vector2.zero;

            ansTopic = TopicCard(colL);

            ansInput = UIKit.Rect("Input", colR);
            UIKit.VL(ansInput, 0, 14);
            var tabs = UIKit.Rect("Tabs", ansInput);
            UIKit.HL(tabs, 0, 10);
            UIKit.LE(tabs, 72);
            tabDraw = UIKit.Button(tabs, "手書き", Color.white, UIKit.Ink, 30, 68, () => SetMode("draw"), false, 1.8f);
            tabText = UIKit.Button(tabs, "文字入力", Color.white, UIKit.Muted, 30, 68, () => SetMode("text"), false, 1.8f);

            drawArea = UIKit.Rect("DrawArea", ansInput);
            UIKit.VL(drawArea, 0, 12);
            var padRow = UIKit.Rect("PadRow", drawArea);
            UIKit.HL(padRow, 0, 0, TextAnchor.MiddleCenter, false);
            padRowLE = UIKit.LE(padRow, PadSize);
            var frame = UIKit.Img(padRow, "PadFrame", UIKit.Ink, UIKit.Round, 1.6f);
            padLE = UIKit.LE(frame, PadSize, PadSize, PadSize, 0);
            var raw = UIKit.Rect("Pad", frame.transform).gameObject.AddComponent<RawImage>();
            UIKit.Stretch(raw.rectTransform, 4, 4, 4, 4);
            pad = raw.gameObject.AddComponent<DrawPad>();
            pad.Changed += UpdateSubmit;
            pad.ShowGrid = Sfx.GridOn;   // 方眼は絵の下に敷く（DrawPad 側で描く）

            var colors = UIKit.Rect("Colors", drawArea);
            UIKit.VL(colors, 0, 8);
            UIKit.LE(colors, 144);
            RectTransform colorRow = null;
            for (int i = 0; i < PenColors.Length; i++)
            {
                int idx = i;
                if (i % 6 == 0)
                {
                    colorRow = UIKit.Rect("ColorRow", colors);
                    UIKit.HL(colorRow, 0, 14, TextAnchor.MiddleCenter, false);
                    UIKit.LE(colorRow, 68);
                }
                var ring = UIKit.Img(colorRow, "Ring", new Color(0, 0, 0, 0), UIKit.Circle);
                ring.type = Image.Type.Simple;
                UIKit.LE(ring, 68, 68, 68, 0);
                var dot = UIKit.Img(ring.transform, "Dot", StrokeRenderer.ParseColor(PenColors[i]), UIKit.Circle);
                dot.type = Image.Type.Simple;
                UIKit.Stretch(dot.rectTransform, 7, 7, 7, 7);
                var b = ring.gameObject.AddComponent<Button>();
                b.targetGraphic = dot;
                b.onClick.AddListener(() => SetPenColor(idx));
                colorRings.Add(ring);
            }

            var tools = UIKit.Rect("Tools", drawArea);
            UIKit.HL(tools, 0, 8);
            UIKit.LE(tools, 64);
            sizeBtns.Add(UIKit.Button(tools, "細", Color.white, UIKit.Ink, 26, 60, () => SetPenSize("s"), false, 2f));
            sizeBtns.Add(UIKit.Button(tools, "中", Color.white, UIKit.Ink, 26, 60, () => SetPenSize("m"), false, 2f));
            sizeBtns.Add(UIKit.Button(tools, "太", Color.white, UIKit.Ink, 26, 60, () => SetPenSize("l"), false, 2f));
            btnEraser = UIKit.Button(tools, "消しゴム", Color.white, UIKit.Ink, 22, 60, () => { pad.eraser = !pad.eraser; RefreshTools(); }, false, 2f);
            UIKit.LE(btnEraser.bg, 60, 60, 120, 1.6f);
            var tools2 = UIKit.Rect("Tools2", drawArea);
            UIKit.HL(tools2, 0, 8);
            UIKit.LE(tools2, 64);
            btnUndo = UIKit.Button(tools2, "戻す", Color.white, UIKit.Ink, 24, 60, () => pad.Undo(), false, 2f);
            btnRedo = UIKit.Button(tools2, "やり直し", Color.white, UIKit.Ink, 24, 60, () => pad.Redo(), false, 2f);
            btnClear = UIKit.Button(tools2, "全部消す", Color.white, UIKit.Ink, 24, 60, () => pad.ClearAll(), false, 2f);
            RefreshTools();

            textArea = UIKit.Rect("TextArea", ansInput);
            UIKit.VL(textArea, 0, 10);
            fAnswer = MakeField(textArea, "答えを入力（30文字まで）", "ここをタップして答えを入力", 30, 40, 130, _ => UpdateSubmit());
            if (fAnswer.valueText != null) fAnswer.valueText.alignment = TextAnchor.MiddleCenter;
            if (fAnswer.input != null) { fAnswer.input.textComponent.alignment = TextAnchor.MiddleCenter; ((Text)fAnswer.input.placeholder).alignment = TextAnchor.MiddleCenter; }

            btnSubmit = UIKit.Button(ansInput, "送信する", UIKit.Coral, Color.white, 36, 100, Submit);

            ansSent = UIKit.Card(colR);
            UIKit.Label(ansSent, "✓ 送信済み", 42, UIKit.Ok);
            UIKit.Label(ansSent, "みんなの回答を待っています。公開まで答えは見えません。", 24, UIKit.Muted);
            ansSpectate = UIKit.Card(colR);
            ansSpectateText = Waiting(ansSpectate, "途中参加なので、次のラウンドから参加できます");

            var st = UIKit.Card(colR);
            Title(st, "回答状況");
            ansStatus = UIKit.Rect("Chips", st);
            var g = ansStatus.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(196, 54);
            g.spacing = new Vector2(10, 10);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 3;
            SetMode("draw");
        }

        // ----- 公開・判定 -----
        void BuildReveal(Transform c)
        {
            revRound = RoundLabel(c);
            revTopic = TopicCard(c);
            revExample = UIKit.Label(c, "", 28, UIKit.TealD);
            revAnswers = Grid(c);
            revHost = UIKit.Card(c);
            UIKit.Label(revHost, "各回答に「○ 成功」か「× 失敗」を付けて確定してください。確定後は変更できません。", 24, UIKit.Muted, TextAnchor.UpperLeft);
            var row = UIKit.Rect("Row", revHost);
            UIKit.HL(row, 0, 12);
            UIKit.LE(row, 92);
            UIKit.Button(row, "全員 成功", Color.white, UIKit.Ink, 30, 88, () => { host?.JudgeAllOk(); RenderReveal(); });
            btnConfirm = UIKit.Button(row, "判定を確定する", UIKit.Coral, Color.white, 30, 88, () =>
                Modal("この判定で確定しますか？ 確定後は変更できません。", ("もどる", false, null), ("確定する", true, () => host?.Confirm())));
            revWait = UIKit.Card(c);
            Waiting(revWait, "ホストが判定しています");
        }

        // ----- 結果 -----
        void BuildResult(Transform c)
        {
            resRound = RoundLabel(c);
            resTopic = TopicCard(c);
            var bonus = UIKit.Img(c, "Bonus", UIKit.Gold, UIKit.Round, 1.6f);
            UIKit.Border(bonus.transform, UIKit.Ink, 1.4f);
            UIKit.VL(bonus, 18, 0);
            UIKit.Label(bonus.transform, "全員成功！ 以心伝心ボーナス +2点", 32, UIKit.Ink);
            resBonus = bonus.rectTransform;
            resExample = UIKit.Label(c, "", 28, UIKit.TealD);
            resAnswers = Grid(c);
            var sc = UIKit.Card(c);
            Title(sc, "得点");
            resScores = UIKit.Rect("Scores", sc);
            UIKit.VL(resScores, 0, 8);
            btnNext = UIKit.Button(c, "次のラウンドへ", UIKit.Coral, Color.white, 34, 96, () => host?.Next());
            resWait = UIKit.Card(c);
            Waiting(resWait, "ホストが次へ進むのを待っています");
        }

        // ----- 最終結果 -----
        void BuildFinal(Transform c)
        {
            UIKit.LE(UIKit.Label(c, "最終結果", 60, UIKit.Ink), 100);
            var rk = UIKit.Card(c);
            finRanking = UIKit.Rect("Ranking", rk);
            UIKit.VL(finRanking, 0, 10);
            finBest = UIKit.Card(c);
            Title(finBest, "いちばん心がそろったお題");
            finBestTopic = TopicCard(finBest, 32);
            finBestRate = UIKit.Label(finBest, "", 26, UIKit.Muted);
            finBestAnswers = Grid(finBest, false, 52);
            finHost = UIKit.Rect("HostButtons", c);
            UIKit.HL(finHost, 0, 14);
            UIKit.LE(finHost, 100);
            UIKit.Button(finHost, "もう一度あそぶ", UIKit.Coral, Color.white, 32, 96, () => host?.Rematch());
            UIKit.Button(finHost, "待機室へ戻る", Color.white, UIKit.Ink, 32, 96, () => host?.ToLobby());
            finWait = UIKit.Card(c);
            Waiting(finWait, "ホストの操作を待っています");
        }

        // ----- 設定（音・方眼） -----
        void BuildSettings()
        {
            // 左上の「せってい」ボタン（どの画面でも押せる）
            var sb = UIKit.Button(safeRoot, "せってい", Color.white, UIKit.Ink, 26, 0, OpenSettings, false, 3f);
            var r = sb.bg.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.sizeDelta = new Vector2(150, 62); r.anchoredPosition = new Vector2(16, -13);
            r.SetSiblingIndex(overlayRoot.GetSiblingIndex());   // 確認ダイアログなどの下に置く

            var dim = UIKit.Img(overlayRoot, "Settings", UIKit.Alpha(UIKit.Ink, 0.5f));
            UIKit.Stretch(dim.rectTransform);
            settingsRoot = dim.rectTransform;
            var box = UIKit.Img(dim.transform, "Box", Color.white, UIKit.Round, 1f);
            var brt = box.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(600, 0);
            UIKit.VL(box, 32, 18);
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            UIKit.Label(box.transform, "せってい", 40, UIKit.Ink);
            btnBgm = UIKit.Button(box.transform, "", UIKit.Cream, UIKit.Ink, 30, 84, () => { Sfx.BgmOn = !Sfx.BgmOn; Sfx.Toggle(); RefreshSettings(); }, false, 1.8f);
            btnSe = UIKit.Button(box.transform, "", UIKit.Cream, UIKit.Ink, 30, 84, () => { Sfx.SeOn = !Sfx.SeOn; Sfx.Toggle(); RefreshSettings(); }, false, 1.8f);
            btnGrid = UIKit.Button(box.transform, "", UIKit.Cream, UIKit.Ink, 30, 84, () => { Sfx.GridOn = !Sfx.GridOn; if (pad != null) pad.ShowGrid = Sfx.GridOn; RefreshSettings(); }, false, 1.8f);
            btnTheme = UIKit.Button(box.transform, "", UIKit.Cream, UIKit.Ink, 30, 84, () => { Theme = (Theme + 1) % ThemeNames.Length; Sfx.Toggle(); ApplyTheme(); RefreshSettings(); }, false, 1.8f);
            UIKit.Button(box.transform, "とじる", Color.white, UIKit.Ink, 30, 84, () => settingsRoot.gameObject.SetActive(false), false, 1.8f);
            dim.gameObject.SetActive(false);
            RefreshSettings();
        }

        void OpenSettings()
        {
            RefreshSettings();
            settingsRoot.gameObject.SetActive(true);
            settingsRoot.SetAsLastSibling();
        }

        void RefreshSettings()
        {
            if (btnBgm == null) return;
            btnBgm.Text = "BGM（音楽）：" + (Sfx.BgmOn ? "ON" : "OFF"); StyleChoice(btnBgm, Sfx.BgmOn);
            btnSe.Text = "効果音：" + (Sfx.SeOn ? "ON" : "OFF"); StyleChoice(btnSe, Sfx.SeOn);
            btnGrid.Text = "手書きの方眼：" + (Sfx.GridOn ? "ON" : "OFF"); StyleChoice(btnGrid, Sfx.GridOn);
            if (btnTheme != null) btnTheme.Text = "はいけい：" + ThemeNames[Theme];
        }

        static readonly string[] ThemeNames = { "あさ", "ゆうやけ", "みどり", "そら" };
        static readonly Color[] ThemeColors = { new Color(1f, 0.965f, 0.925f), new Color(1f, 0.89f, 0.82f), new Color(0.90f, 0.96f, 0.88f), new Color(0.89f, 0.94f, 0.985f) };
        static int Theme
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt("ishin_theme", 0), 0, ThemeNames.Length - 1); }
            set { PlayerPrefs.SetInt("ishin_theme", value); PlayerPrefs.Save(); }
        }
        void ApplyTheme()
        {
            var c = ThemeColors[Theme];
            if (bgImg != null) bgImg.color = c;
            if (topBarImg != null) topBarImg.color = UIKit.Alpha(c, 0.96f);
            if (Camera.main != null) Camera.main.backgroundColor = c;
        }

        void ApplySettings()
        {
            ApplyTheme();
            RefreshSettings();
            if (pad != null) pad.ShowGrid = Sfx.GridOn;
        }

        // ----- オーバーレイ -----
        void BuildOverlays()
        {
            // トースト
            var toast = UIKit.Img(overlayRoot, "Toast", UIKit.Ink, UIKit.Round, 1.2f);
            toast.raycastTarget = false;
            var trt = toast.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0);
            trt.pivot = new Vector2(0.5f, 0);
            trt.anchoredPosition = new Vector2(0, 40);
            var fitter = toast.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var thl = UIKit.HL(toast, 0, 0);
            thl.padding = new RectOffset(32, 32, 18, 18);
            toastText = UIKit.Label(toast.transform, "", 26, Color.white);
            toastText.horizontalOverflow = HorizontalWrapMode.Overflow;
            toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            toastGroup.alpha = 0;
            toastGroup.blocksRaycasts = false;

            // モーダル
            var dim = UIKit.Img(overlayRoot, "Modal", UIKit.Alpha(UIKit.Ink, 0.5f));
            UIKit.Stretch(dim.rectTransform);
            modalRoot = dim.rectTransform;
            var box = UIKit.Img(dim.transform, "Box", Color.white, UIKit.Round, 1f);
            var brt = box.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(600, 0);
            UIKit.VL(box, 32, 22);
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            modalText = UIKit.Label(box.transform, "", 30, UIKit.Ink);
            modalButtons = UIKit.Rect("Buttons", box.transform);
            UIKit.HL(modalButtons, 0, 14);
            UIKit.LE(modalButtons, 86);
            dim.gameObject.SetActive(false);

            // ノートから選ぶリスト
            var pdim = UIKit.Img(overlayRoot, "Picker", UIKit.Alpha(UIKit.Ink, 0.5f));
            UIKit.Stretch(pdim.rectTransform);
            pickerRoot = pdim.rectTransform;
            var pbox = UIKit.Img(pdim.transform, "Box", UIKit.Bg, UIKit.Round, 1f);
            var pbr = pbox.rectTransform;
            pbr.anchorMin = new Vector2(0.5f, 0.08f); pbr.anchorMax = new Vector2(0.5f, 0.92f);
            pbr.sizeDelta = new Vector2(640, 0);
            pickerTitle = UIKit.Label(pbox.transform, "", 32, UIKit.Ink);
            var ptr = pickerTitle.rectTransform;
            ptr.anchorMin = new Vector2(0, 1); ptr.anchorMax = new Vector2(1, 1); ptr.pivot = new Vector2(0.5f, 1);
            ptr.sizeDelta = new Vector2(-40, 80); ptr.anchoredPosition = new Vector2(0, -10);
            var psr = UIKit.Rect("Scroll", pbox.transform);
            UIKit.Stretch(psr, 20, 20, 96, 110);
            var scroll = psr.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.scrollSensitivity = 18; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.inertia = false;
            var pvp = UIKit.Img(psr, "Viewport", new Color(1, 1, 1, 0));
            UIKit.Stretch(pvp.rectTransform);
            pvp.gameObject.AddComponent<RectMask2D>();
            pickerList = UIKit.Rect("List", pvp.transform);
            pickerList.anchorMin = new Vector2(0, 1); pickerList.anchorMax = new Vector2(1, 1); pickerList.pivot = new Vector2(0.5f, 1);
            pickerList.sizeDelta = Vector2.zero;
            UIKit.VL(pickerList, 0, 10);
            pickerList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = pvp.rectTransform; scroll.content = pickerList;
            var pclose = UIKit.Button(pbox.transform, "とじる", Color.white, UIKit.Ink, 28, 0, () => pickerRoot.gameObject.SetActive(false), false, 2f);
            var pcr = pclose.bg.rectTransform;
            pcr.anchorMin = new Vector2(0.5f, 0); pcr.anchorMax = new Vector2(0.5f, 0); pcr.pivot = new Vector2(0.5f, 0);
            pcr.sizeDelta = new Vector2(240, 76); pcr.anchoredPosition = new Vector2(0, 20);
            pdim.gameObject.SetActive(false);

            // 手書き回答の拡大表示
            var vdim = UIKit.Img(overlayRoot, "Viewer", UIKit.Alpha(UIKit.Ink, 0.55f));
            UIKit.Stretch(vdim.rectTransform);
            viewerRoot = vdim.rectTransform;
            var vb = vdim.gameObject.AddComponent<Button>();
            vb.onClick.AddListener(() => viewerRoot.gameObject.SetActive(false));
            var vbox = UIKit.Img(vdim.transform, "Box", Color.white, UIKit.Round, 1f);
            vbox.raycastTarget = false;
            var vrt = vbox.rectTransform;
            vrt.anchorMin = vrt.anchorMax = new Vector2(0.5f, 0.5f);
            vrt.sizeDelta = new Vector2(660, 0);
            UIKit.VL(vbox, 24, 14);
            vbox.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            viewerName = UIKit.Label(vbox.transform, "", 30, UIKit.Ink);
            viewerImage = UIKit.Rect("Image", vbox.transform).gameObject.AddComponent<RawImage>();
            viewerImage.raycastTarget = false;
            UIKit.LE(viewerImage, 612, 612);
            UIKit.Label(vbox.transform, "タップで閉じる", 22, UIKit.Muted);
            vdim.gameObject.SetActive(false);
        }
    }

    /// <summary>横長なら横並び（HorizontalLayoutGroup）、縦長なら縦並び（VerticalLayoutGroup）に切り替える。</summary>
    public class Flip : MonoBehaviour
    {
        public event Action<bool> OnApply;
        public float spacing = 24;
        public void Apply(bool wide)
        {
            var old = GetComponent<LayoutGroup>();
            bool isH = old is HorizontalLayoutGroup;
            if (old == null || isH != wide)
            {
                if (old != null) DestroyImmediate(old);
                if (wide)
                {
                    var g = gameObject.AddComponent<HorizontalLayoutGroup>();
                    g.spacing = spacing; g.childAlignment = TextAnchor.UpperLeft;
                    g.childControlWidth = g.childControlHeight = true;
                    g.childForceExpandWidth = false; g.childForceExpandHeight = false;
                }
                else
                {
                    var g = gameObject.AddComponent<VerticalLayoutGroup>();
                    g.spacing = 18; g.childAlignment = TextAnchor.UpperCenter;
                    g.childControlWidth = g.childControlHeight = true;
                    g.childForceExpandWidth = true; g.childForceExpandHeight = false;
                }
            }
            OnApply?.Invoke(wide);
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
        }
    }

    /// <summary>「待っています…」の点を動かす。</summary>
    public class WaitingDots : MonoBehaviour
    {
        Text t;
        string baseText;
        int n = -1;
        void Awake() { t = GetComponent<Text>(); }
        void Update()
        {
            if (t == null) return;
            var cur = t.text.TrimEnd('.');
            if (baseText != cur) baseText = cur;
            int k = (int)(Time.unscaledTime * 2.5f) % 4;
            if (k == n) return;
            n = k;
            t.text = baseText + new string('.', k);
        }
    }

    /// <summary>ロゴの丸をふわふわ動かす。</summary>
    public class Bob : MonoBehaviour
    {
        public float amp = 10;
        RectTransform rt;
        Vector2 basePos;
        void Start() { rt = (RectTransform)transform; basePos = rt.anchoredPosition; }
        void Update() { rt.anchoredPosition = basePos + new Vector2(Mathf.Sin(Time.unscaledTime * 2.6f) * amp, 0); }
    }
}
