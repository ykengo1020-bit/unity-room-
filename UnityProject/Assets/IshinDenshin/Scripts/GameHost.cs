// ホストが持つゲーム本体の状態と進行ルール（Unity に依存しない純粋な C#）。
using System;
using System.Collections.Generic;
using System.Linq;

namespace IshinDenshin
{
    public static class Modes
    {
        public const string Random = "random";   // ランダム：ジャンルの山札から。ホストも誰もお題を知らない
        public const string Host = "host";       // ホストが毎回お題を選ぶ・書く
        public const string Bring = "bring";     // みんなで持ち寄り：全員のお題を混ぜてランダムに出題

        public static string Label(string m) =>
            m == Host ? "ホストが出す" : m == Bring ? "みんなで持ち寄り" : "ランダム";
    }

    public class GameHost
    {
        public const int MaxPlayers = 8;
        public const long GraceMs = 2500;   // 時間切れ後、自動送信を待つ猶予
        public const int MaxTopicLen = 40;

        // ダイヤルで選べる範囲
        public const int RoundsMin = 0, RoundsMax = 30;   // 0 = むせいげん（持ち寄りでは「山札ぜんぶ」）
        public const int TimeMin = 10, TimeMax = 180;     // TimeLimit 0 = むせいげん
        public const int BringMin = 1, BringMax = 10;
        public const int MixMin = 0, MixMax = 20;

        class HostPlayer
        {
            public string id, name;
            public int score;
            public bool connected = true, isHost;
            public int av = -1;
        }

        class DeckItem
        {
            public string topic, byId = "", byName = "", genre = "";
        }

        // ===== ルール（待機室でホストが決める）=====
        public string Mode { get; private set; } = Modes.Random;
        public List<string> Genres { get; private set; } = new List<string>();   // 空 = すべてのジャンル
        public int RoundsSetting { get; private set; } = 5;    // 持ち寄りモードで 0 のときは「山札ぜんぶ」
        public int TimeLimit { get; private set; } = 60;       // 0 = 時間制限なし
        public int BringCount { get; private set; } = 3;      // 1人が持ち寄るお題の数
        public int MixCount { get; private set; } = 0;        // 持ち寄りに混ぜるジャンルのお題の数
        public bool HostPlays { get; private set; } = true;

        // ===== 進行状態 =====
        public string Phase { get; private set; } = "lobby";
        public int Round { get; private set; }
        public int TotalRounds { get; private set; } = 5;     // このゲームで実際に遊ぶラウンド数（0 = むせいげん）
        public bool Unlimited => Mode != Modes.Bring && TotalRounds == 0;
        public string Topic { get; private set; } = "";
        public string TopicBy { get; private set; } = "";     // 持ち寄りの出題者の名前
        public string TopicGenre { get; private set; } = "";  // ジャンルから出たときのジャンル名
        public string Example { get; private set; } = "";
        public readonly string HostId;
        public readonly Dictionary<string, bool> DraftJudge = new Dictionary<string, bool>();
        public List<string> Participants { get; private set; } = new List<string>();
        public Dictionary<string, Answer> Answers { get; private set; } = new Dictionary<string, Answer>();

        long endsAt;
        long revealAt = -1;
        Dictionary<string, bool> judgments = new Dictionary<string, bool>();
        Dictionary<string, int> roundPoints = new Dictionary<string, int>();
        bool allBonus;
        readonly List<HistRound> history = new List<HistRound>();
        List<HostPlayer> players = new List<HostPlayer>();
        readonly Dictionary<string, List<string>> brought = new Dictionary<string, List<string>>();
        List<DeckItem> deck = new List<DeckItem>();
        readonly Func<long> now;
        readonly Random rng;

        /// <summary>状態が変わったら true。呼び出し側が全員に配信したあと false に戻す。</summary>
        public bool Dirty = true;
        /// <summary>画面に短く表示したいメッセージ。</summary>
        public event Action<string> Toast;

        public GameHost(string hostId, string hostName, Func<long> nowMs, int seed = 0)
        {
            HostId = hostId;
            now = nowMs;
            rng = seed == 0 ? new Random() : new Random(seed);
            players.Add(new HostPlayer { id = hostId, name = hostName, isHost = true });
        }

        HostPlayer P(string id) => players.FirstOrDefault(p => p.id == id);
        public int ConnectedCount => players.Count(p => p.connected);
        public bool HasPlayer(string id) => P(id) != null;
        public bool IsConnected(string id) { var p = P(id); return p != null && p.connected; }
        public string NameOf(string id) { var p = P(id); return p != null ? p.name : "?"; }
        public int BroughtTotal => brought.Values.Sum(l => l.Count);
        public bool HasBrought(string id) => brought.ContainsKey(id);
        void Changed() => Dirty = true;
        void Say(string m) => Toast?.Invoke(m);

        static string Clean(string s, int max)
        {
            s = (s ?? "").Replace("\n", " ").Replace("\r", " ").Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }

        string UniqueName(string name, string id)
        {
            name = Clean(name, 10);
            if (name.Length == 0) name = "ななし";
            string n = name; int i = 2;
            while (players.Any(p => p.id != id && p.name == n)) n = name + i++;
            return n;
        }

        // ===== 接続 =====
        /// <returns>エラーメッセージ（参加できたら null）</returns>
        public string Join(string id, string name, int av = -1)
        {
            var p = P(id);
            if (p == null && ConnectedCount >= MaxPlayers) return "部屋がいっぱいです（最大" + MaxPlayers + "人）";
            if (p != null)
            {
                p.connected = true;
                p.av = av;
                p.name = UniqueName(name, id);
                Say(p.name + " さんが戻ってきました");
            }
            else
            {
                p = new HostPlayer { id = id, name = UniqueName(name, id), av = av };
                players.Add(p);
                Say(p.name + " さんが参加しました");
            }
            Changed();
            return null;
        }

        public void SetAvatar(string id, int av)
        {
            var p = P(id);
            if (p == null) return;
            p.av = Math.Max(-1, Math.Min(99, av));
            Changed();
        }

        public void Disconnect(string id, bool leaving)
        {
            var p = P(id);
            if (p == null || p.isHost) return;
            if (Phase == "lobby")
            {
                players.Remove(p);
                Say(p.name + " さんが退出しました");
            }
            else
            {
                p.connected = false;
                Say(p.name + (leaving ? " さんが退出しました" : " さんの接続が切れました"));
            }
            if (Phase == "answer") CheckAllAnswered();
            if (Phase == "collect") CheckAllBrought();
            Changed();
        }

        // ===== ルール設定 =====
        public void SetMode(string mode)
        {
            if (Phase != "lobby") return;
            if (mode != Modes.Random && mode != Modes.Host && mode != Modes.Bring) return;
            Mode = mode;
            Changed();
        }
        public void SetGenres(IEnumerable<string> genres)
        {
            if (Phase != "lobby" && Phase != "topic") return;
            Genres = (genres ?? Enumerable.Empty<string>()).Where(g => Topics.ByCategory.ContainsKey(g)).Distinct().ToList();
            Changed();
        }
        public void ToggleGenre(string g)
        {
            var l = new List<string>(Genres);
            if (!l.Remove(g)) l.Add(g);
            SetGenres(l);
        }
        public void SetRounds(int v)
        {
            if (Phase != "lobby") return;
            RoundsSetting = Math.Max(RoundsMin, Math.Min(RoundsMax, v));
            Changed();
        }
        public void SetTimeLimit(int v) { if (Phase != "lobby") return; TimeLimit = v < TimeMin ? 0 : Math.Min(TimeMax, v); Changed(); }
        public void SetBringCount(int v) { if (Phase != "lobby") return; BringCount = Math.Max(BringMin, Math.Min(BringMax, v)); Changed(); }
        public void SetMixCount(int v) { if (Phase != "lobby") return; MixCount = Math.Max(MixMin, Math.Min(MixMax, v)); Changed(); }
        public void SetHostPlays(bool v) { if (Phase != "lobby") return; HostPlays = v; Changed(); }

        // ===== 進行 =====
        public bool StartGame()
        {
            if (ConnectedCount < 2) { Say("2人以上そろうと開始できます"); return false; }
            players = players.Where(p => p.connected).ToList();
            foreach (var p in players) p.score = 0;
            history.Clear();
            brought.Clear();
            deck.Clear();
            Round = 0;
            ResetRound();
            Participants = new List<string>();
            if (Mode == Modes.Bring)
            {
                Phase = "collect";
                TotalRounds = RoundsSetting;
                Changed();
                return true;
            }
            TotalRounds = RoundsSetting;   // 0 = むせいげん
            if (Mode == Modes.Random)
            {
                deck = GenreItems(TotalRounds == 0 ? 60 : TotalRounds, new HashSet<string>());
                Round = 1;
                BeginDeckRound();
            }
            else
            {
                Round = 1;
                GoTopic();
            }
            return true;
        }

        // --- 持ち寄り ---
        /// <summary>持ち寄ったお題を受け取る（出し直しもできる）。</summary>
        public void SubmitTopics(string pid, IEnumerable<string> list)
        {
            if (Phase != "collect" || !HasPlayer(pid)) return;
            var clean = (list ?? Enumerable.Empty<string>())
                .Select(t => Clean(t, MaxTopicLen)).Where(t => t.Length > 0).Distinct().Take(BringCount).ToList();
            if (clean.Count == 0) return;
            brought[pid] = clean;
            Changed();
            CheckAllBrought();
        }

        void CheckAllBrought()
        {
            if (Phase != "collect") return;
            if (players.Where(p => p.connected).All(p => brought.ContainsKey(p.id)))
            {
                Say("全員のお題がそろいました！");
                CloseCollect();
            }
        }

        /// <summary>持ち寄りを締め切って、山札を作ってゲームを始める。</summary>
        public void CloseCollect()
        {
            if (Phase != "collect") return;
            var items = new List<DeckItem>();
            var used = new HashSet<string>();
            foreach (var kv in brought)
                foreach (var t in kv.Value)
                    if (used.Add(t)) items.Add(new DeckItem { topic = t, byId = kv.Key, byName = NameOf(kv.Key) });
            items.AddRange(GenreItems(MixCount, used));
            Shuffle(items);
            int rounds = RoundsSetting == 0 ? items.Count : RoundsSetting;
            if (rounds <= 0) rounds = 3;
            if (items.Count > rounds)
            {
                // 足りすぎる分は、ジャンルのお題から先に外す（持ち寄りのお題をなるべく使う）
                while (items.Count > rounds)
                {
                    int i = items.FindLastIndex(x => x.byId == "");
                    items.RemoveAt(i >= 0 ? i : items.Count - 1);
                }
            }
            if (items.Count < rounds)
            {
                foreach (var x in items) used.Add(x.topic);
                items.AddRange(GenreItems(rounds - items.Count, used));
                Shuffle(items);
            }
            deck = items;
            TotalRounds = deck.Count;
            Round = 1;
            BeginDeckRound();
        }

        List<DeckItem> GenreItems(int count, HashSet<string> used)
        {
            var pool = new List<DeckItem>();
            var cats = Genres.Count > 0 ? Genres : Topics.Categories;
            foreach (var c in cats)
                if (Topics.ByCategory.TryGetValue(c, out var arr))
                    foreach (var t in arr) if (!used.Contains(t)) pool.Add(new DeckItem { topic = t, genre = c });
            Shuffle(pool);
            var res = pool.Take(count).ToList();
            // ジャンルのお題が足りないときは重複を許す
            while (res.Count < count)
            {
                var all = cats.SelectMany(c => Topics.ByCategory.TryGetValue(c, out var a) ? a.Select(t => new DeckItem { topic = t, genre = c }) : Enumerable.Empty<DeckItem>()).ToList();
                if (all.Count == 0) all.Add(new DeckItem { topic = "好きな飲み物は？", genre = "食べ物" });
                res.Add(all[rng.Next(all.Count)]);
            }
            foreach (var r in res) used.Add(r.topic);
            return res;
        }

        void Shuffle<T>(List<T> l)
        {
            for (int i = l.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = l[i]; l[i] = l[j]; l[j] = t; }
        }

        void BeginDeckRound()
        {
            var item = deck[Math.Min(Round - 1, deck.Count - 1)];
            Topic = item.topic;
            TopicBy = item.byName;
            TopicGenre = item.genre;
            Example = "";
            StartAnswering();
        }

        // --- ホストが出す ---
        void GoTopic()
        {
            Phase = "topic";
            Topic = RandomTopic(null);
            TopicBy = ""; TopicGenre = "";
            Example = "";
            ResetRound();
            Participants = new List<string>();
            Changed();
        }

        public void ShuffleTopic() { if (Phase == "topic") { Topic = RandomTopic(Topic); Changed(); } }

        public bool StartRound(string topic, string example)
        {
            if (Phase != "topic") return false;
            var t = Clean(topic, MaxTopicLen);
            if (t.Length > 0) Topic = t;
            TopicBy = ""; TopicGenre = "";
            Example = Clean(example, 30);
            return StartAnswering();
        }

        bool StartAnswering()
        {
            var parts = players.Where(p => p.connected && (!p.isHost || HostPlays)).Select(p => p.id).ToList();
            if (parts.Count == 0) { Say("回答する人がいません"); return false; }
            ResetRound();
            Participants = parts;
            endsAt = TimeLimit == 0 ? now() + 1000L * 3600 * 24 * 365 : now() + TimeLimit * 1000L;
            Phase = "answer";
            Changed();
            return true;
        }

        void ResetRound()
        {
            Answers = new Dictionary<string, Answer>();
            DraftJudge.Clear();
            judgments = new Dictionary<string, bool>();
            roundPoints = new Dictionary<string, int>();
            allBonus = false;
            revealAt = -1;
        }

        public void ReceiveAnswer(string pid, Answer a)
        {
            if (Phase != "answer") return;
            if (!Participants.Contains(pid)) return;
            if (Answers.ContainsKey(pid)) return;
            if (now() > endsAt + GraceMs) return;
            Answers[pid] = a ?? Answer.None;
            Changed();
            CheckAllAnswered();
        }

        void CheckAllAnswered()
        {
            if (Phase != "answer") return;
            bool waiting = Participants.Any(id => IsConnected(id) && !Answers.ContainsKey(id));
            if (!waiting && revealAt < 0) revealAt = now() + 400;
        }

        /// <summary>毎フレーム呼ぶ。時間切れや全員送信を処理する。</summary>
        public void Tick()
        {
            if (Phase != "answer") return;
            long t = now();
            if (t >= endsAt + GraceMs || (revealAt >= 0 && t >= revealAt)) Reveal();
        }

        void Reveal()
        {
            if (Phase != "answer") return;
            foreach (var id in Participants) if (!Answers.ContainsKey(id)) Answers[id] = Answer.None;
            Phase = "reveal";
            DraftJudge.Clear();
            foreach (var id in Participants) if (Answers[id].IsNone) DraftJudge[id] = false;   // 無回答は失敗にしておく
            Changed();
        }

        /// <summary>ホストが回答をしめきる（時間制限なしのときや、早く進めたいとき）。</summary>
        public void CloseAnswering()
        {
            if (Phase != "answer") return;
            endsAt = now();
            Changed();
        }

        public void JudgeAllNg()
        {
            if (Phase != "reveal") return;
            foreach (var id in Participants) DraftJudge[id] = false;
        }

        /// <summary>ホストがここでゲームを終わらせて最終結果へ。</summary>
        public void EndGame()
        {
            if (Phase != "result" && Phase != "reveal" && Phase != "answer" && Phase != "topic") return;
            Phase = "final";
            Changed();
        }

        public void Judge(string pid, bool ok) { if (Phase == "reveal" && Participants.Contains(pid)) DraftJudge[pid] = ok; }

        public void JudgeAllOk()
        {
            if (Phase != "reveal") return;
            foreach (var id in Participants) if (!Answers[id].IsNone) DraftJudge[id] = true;
        }

        public bool AllJudged => Participants.All(id => DraftJudge.ContainsKey(id));

        public bool Confirm()
        {
            if (Phase != "reveal") return false;
            if (!AllJudged) { Say("全員に「成功」か「失敗」を付けてください"); return false; }
            bool all = Participants.Count >= 2 && Participants.All(id => DraftJudge[id]);
            judgments = new Dictionary<string, bool>();
            roundPoints = new Dictionary<string, int>();
            foreach (var id in Participants)
            {
                bool ok = DraftJudge[id];
                int pts = (ok ? 1 : 0) + (all ? 2 : 0);
                judgments[id] = ok;
                roundPoints[id] = pts;
                var p = P(id);
                if (p != null) p.score += pts;
            }
            allBonus = all;
            var h = new HistRound { round = Round, topic = Topic, example = Example, allBonus = all, topicBy = TopicBy, topicGenre = TopicGenre };
            foreach (var id in Participants)
                h.entries.Add(new HistEntry { id = id, name = NameOf(id), answer = Answers[id], correct = judgments[id] });
            history.Add(h);
            Phase = "result";
            Changed();
            return true;
        }

        public void Next()
        {
            if (Phase != "result") return;
            if (TotalRounds > 0 && Round >= TotalRounds) { Phase = "final"; Changed(); return; }
            Round++;
            if (Mode == Modes.Random && Round > deck.Count)
                deck.AddRange(GenreItems(60, new HashSet<string>(deck.Select(d => d.topic).Skip(Math.Max(0, deck.Count - 40)))));
            if (Mode == Modes.Host) GoTopic();
            else BeginDeckRound();
        }

        public bool Rematch()
        {
            if (Phase != "final") return false;
            return StartGame();
        }

        public void ToLobby()
        {
            players = players.Where(p => p.connected).ToList();
            foreach (var p in players) p.score = 0;
            history.Clear();
            brought.Clear();
            deck.Clear();
            Round = 0;
            Phase = "lobby";
            Participants = new List<string>();
            ResetRound();
            Changed();
        }

        public string RandomTopic(string avoid)
        {
            var cats = Genres.Count > 0 ? Genres : Topics.Categories;
            var list = new List<string>();
            foreach (var c in cats) if (Topics.ByCategory.TryGetValue(c, out var arr)) list.AddRange(arr);
            if (list.Count == 0) list.Add("好きな飲み物は？");
            var used = new HashSet<string>(history.Select(h => h.topic));
            var pool = list.Where(t => !used.Contains(t) && t != avoid).ToList();
            if (pool.Count == 0) pool = list.Where(t => t != avoid).ToList();
            if (pool.Count == 0) pool = list;
            return pool[rng.Next(pool.Count)];
        }

        // ===== 公開状態 =====
        public GameView PublicState()
        {
            bool open = Phase == "reveal" || Phase == "result";
            var v = new GameView
            {
                phase = Phase, round = Round, totalRounds = Phase == "lobby" ? RoundsSetting : TotalRounds, timeLimit = TimeLimit,
                hostPlays = HostPlays, mode = Mode, genres = new List<string>(Genres), roundsSetting = RoundsSetting,
                bringCount = BringCount, mixCount = MixCount, broughtTotal = BroughtTotal,
                topic = Phase == "collect" || Phase == "lobby" ? "" : Topic, hostId = HostId,
                remaining = Phase == "answer" ? Math.Max(0, endsAt - now()) : 0,   // 時間制限なしのときは約1年ぶん
                participants = new List<string>(Participants),
            };
            foreach (var p in players)
                v.players.Add(new PlayerInfo
                {
                    id = p.id, name = p.name, score = p.score, connected = p.connected, isHost = p.isHost, av = p.av,
                    submitted = Phase == "collect" ? brought.ContainsKey(p.id) : Answers.ContainsKey(p.id),
                });
            if (open)
            {
                v.answers = new Dictionary<string, Answer>(Answers);   // 回答は公開フェーズまで配らない
                v.example = Example;
                v.topicBy = TopicBy;           // 誰のお題かも公開まで秘密
                v.topicGenre = TopicGenre;
            }
            if (Phase == "result")
            {
                v.judgments = new Dictionary<string, bool>(judgments);
                v.roundPoints = new Dictionary<string, int>(roundPoints);
                v.allBonus = allBonus;
            }
            if (Phase == "final") v.history = new List<HistRound>(history);
            return v;
        }
    }
}
