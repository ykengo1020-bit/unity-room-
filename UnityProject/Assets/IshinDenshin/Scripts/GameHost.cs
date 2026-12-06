// ホストが持つゲーム本体の状態と進行ルール（Unity に依存しない純粋な C#）。
using System;
using System.Collections.Generic;
using System.Linq;

namespace IshinDenshin
{
    public class GameHost
    {
        public const int MaxPlayers = 8;
        public const long GraceMs = 2500;   // 時間切れ後、自動送信を待つ猶予

        class HostPlayer
        {
            public string id, name;
            public int score;
            public bool connected = true, isHost;
        }

        public string Phase { get; private set; } = "lobby";
        public int Round { get; private set; }
        public int TotalRounds = 5;
        public int TimeLimit = 60;
        public bool HostPlays = true;
        public string Category = "all";
        public string Topic { get; set; } = "";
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
        readonly Func<long> now;
        readonly Random rng = new Random();

        /// <summary>状態が変わったら true。呼び出し側が全員に配信したあと false に戻す。</summary>
        public bool Dirty = true;
        /// <summary>画面に短く表示したいメッセージ。</summary>
        public event Action<string> Toast;

        public GameHost(string hostId, string hostName, Func<long> nowMs)
        {
            HostId = hostId;
            now = nowMs;
            players.Add(new HostPlayer { id = hostId, name = hostName, isHost = true });
        }

        HostPlayer P(string id) => players.FirstOrDefault(p => p.id == id);
        public int ConnectedCount => players.Count(p => p.connected);
        public bool HasPlayer(string id) => P(id) != null;
        public bool IsConnected(string id) { var p = P(id); return p != null && p.connected; }
        public string NameOf(string id) { var p = P(id); return p != null ? p.name : "?"; }
        void Changed() => Dirty = true;
        void Say(string m) => Toast?.Invoke(m);

        string UniqueName(string name, string id)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) name = "ななし";
            if (name.Length > 10) name = name.Substring(0, 10);
            string n = name; int i = 2;
            while (players.Any(p => p.id != id && p.name == n)) n = name + i++;
            return n;
        }

        // ===== 接続 =====
        /// <returns>エラーメッセージ（参加できたら null）</returns>
        public string Join(string id, string name)
        {
            var p = P(id);
            if (p == null && ConnectedCount >= MaxPlayers) return "部屋がいっぱいです（最大" + MaxPlayers + "人）";
            if (p != null)
            {
                p.connected = true;
                p.name = UniqueName(name, id);
                Say(p.name + " さんが戻ってきました");
            }
            else
            {
                p = new HostPlayer { id = id, name = UniqueName(name, id) };
                players.Add(p);
                Say(p.name + " さんが参加しました");
            }
            Changed();
            return null;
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
            Changed();
        }

        // ===== 設定 =====
        public void SetRules(int rounds, int time, string category, bool hostPlays)
        {
            if (Phase != "lobby") return;
            TotalRounds = rounds; TimeLimit = time; Category = category; HostPlays = hostPlays;
            Changed();
        }

        // ===== 進行 =====
        public bool StartGame()
        {
            if (ConnectedCount < 2) { Say("2人以上そろうと開始できます"); return false; }
            players = players.Where(p => p.connected).ToList();
            foreach (var p in players) p.score = 0;
            history.Clear();
            Round = 1;
            GoTopic();
            return true;
        }

        void GoTopic()
        {
            Phase = "topic";
            Topic = RandomTopic(Category, null);
            Example = "";
            ResetRound();
            Participants = new List<string>();
            Changed();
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

        public void ShuffleTopic() { if (Phase == "topic") { Topic = RandomTopic(Category, Topic); Changed(); } }
        public void SetTopicCategory(string cat) { if (Phase == "topic") { Category = cat; Topic = RandomTopic(cat, null); Changed(); } }

        public bool StartRound(string topic, string example)
        {
            if (Phase != "topic") return false;
            var parts = players.Where(p => p.connected && (!p.isHost || HostPlays)).Select(p => p.id).ToList();
            if (parts.Count == 0) { Say("回答する人がいません"); return false; }
            Topic = string.IsNullOrWhiteSpace(topic) ? Topic : topic.Trim();
            Example = (example ?? "").Trim();
            ResetRound();
            Participants = parts;
            endsAt = now() + TimeLimit * 1000L;
            Phase = "answer";
            Changed();
            return true;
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
            foreach (var id in Participants) if (Answers[id].IsNone) DraftJudge[id] = false;   // 無回答は不正解にしておく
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
            if (!AllJudged) { Say("全員の判定を付けてください"); return false; }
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
            var h = new HistRound { round = Round, topic = Topic, example = Example, allBonus = all };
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
            if (Round >= TotalRounds) { Phase = "final"; Changed(); return; }
            Round++;
            GoTopic();
        }

        public bool Rematch()
        {
            if (Phase != "final") return false;
            players = players.Where(p => p.connected).ToList();
            if (players.Count < 2) { Say("2人以上そろうと開始できます"); return false; }
            foreach (var p in players) p.score = 0;
            history.Clear();
            Round = 1;
            GoTopic();
            return true;
        }

        public void ToLobby()
        {
            players = players.Where(p => p.connected).ToList();
            foreach (var p in players) p.score = 0;
            history.Clear();
            Round = 0;
            Phase = "lobby";
            Participants = new List<string>();
            ResetRound();
            Changed();
        }

        public string RandomTopic(string cat, string avoid)
        {
            var list = new List<string>();
            if (cat != "all" && Topics.ByCategory.TryGetValue(cat, out var arr)) list.AddRange(arr);
            else foreach (var a in Topics.ByCategory.Values) list.AddRange(a);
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
            var v = new GameView
            {
                phase = Phase, round = Round, totalRounds = TotalRounds, timeLimit = TimeLimit, hostPlays = HostPlays,
                category = Category, topic = Topic, hostId = HostId,
                remaining = Phase == "answer" ? Math.Max(0, endsAt - now()) : 0,
                participants = new List<string>(Participants),
            };
            foreach (var p in players)
                v.players.Add(new PlayerInfo { id = p.id, name = p.name, score = p.score, connected = p.connected, isHost = p.isHost, submitted = Answers.ContainsKey(p.id) });
            if (Phase == "reveal" || Phase == "result")
            {
                v.answers = new Dictionary<string, Answer>(Answers);   // 回答は公開フェーズまで配らない
                v.example = Example;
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
