// 通信でやり取りするデータ。
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace IshinDenshin
{
    public class Stroke
    {
        public string c = "#2b2b2b";   // 色
        public float w = 8;            // 太さ（キャンバス幅を 1000 とした値）
        public bool e;                 // 消しゴム
        public List<int> p = new List<int>();  // x0,y0,x1,y1,...（0〜1000）

        static readonly Regex ColorRe = new Regex("^#[0-9a-fA-F]{6}$");

        public D ToDict()
        {
            var pts = new List<object>(p.Count);
            foreach (var v in p) pts.Add(v);
            return new D { { "c", c }, { "w", w }, { "e", e ? 1 : 0 }, { "p", pts } };
        }

        public static Stroke FromDict(D d, ref int budget)
        {
            if (d == null) return null;
            var arr = Json.Arr(Json.Get(d, "p"));
            if (arr == null) return null;
            var s = new Stroke();
            var col = Json.Str(d, "c", "#2b2b2b");
            s.c = ColorRe.IsMatch(col) ? col : "#2b2b2b";
            s.w = (float)Math.Max(1, Math.Min(100, Json.Num(d, "w", 8)));
            s.e = Json.Bool(d, "e");
            for (int i = 0; i + 1 < arr.Count && budget > 0; i += 2, budget -= 2)
            {
                s.p.Add(Clamp(arr[i]));
                s.p.Add(Clamp(arr[i + 1]));
            }
            return s.p.Count > 0 ? s : null;
        }

        static int Clamp(object o)
        {
            double v = o is double n ? n : 0;
            if (double.IsNaN(v)) v = 0;
            return (int)Math.Max(0, Math.Min(1000, Math.Round(v)));
        }
    }

    public class Answer
    {
        public string type = "none";   // "none" | "text" | "draw"
        public string text = "";
        public List<Stroke> strokes = new List<Stroke>();

        public static Answer None => new Answer();
        public bool IsNone => type == "none";

        public static Answer Text(string t)
        {
            t = (t ?? "").Trim();
            if (t.Length > 30) t = t.Substring(0, 30);
            return t.Length == 0 ? None : new Answer { type = "text", text = t };
        }

        public static Answer Draw(List<Stroke> strokes)
        {
            bool any = false;
            foreach (var s in strokes) if (!s.e) { any = true; break; }
            return any ? new Answer { type = "draw", strokes = new List<Stroke>(strokes) } : None;
        }

        public D ToDict()
        {
            if (type == "text") return new D { { "type", "text" }, { "text", text } };
            if (type == "draw")
            {
                var l = new List<object>(strokes.Count);
                foreach (var s in strokes) l.Add(s.ToDict());
                return new D { { "type", "draw" }, { "strokes", l } };
            }
            return new D { { "type", "none" } };
        }

        // 受け取った回答を安全な形に整える
        public static Answer FromObject(object o)
        {
            var d = Json.Obj(o);
            if (d == null) return None;
            var t = Json.Str(d, "type");
            if (t == "text") return Text(Json.Str(d, "text"));
            if (t == "draw")
            {
                var arr = Json.Arr(Json.Get(d, "strokes"));
                if (arr == null) return None;
                var list = new List<Stroke>();
                int budget = 60000;
                for (int i = 0; i < arr.Count && i < 1500; i++)
                {
                    var s = Stroke.FromDict(Json.Obj(arr[i]), ref budget);
                    if (s != null) list.Add(s);
                }
                return Draw(list);
            }
            return None;
        }
    }

    public class PlayerInfo
    {
        public string id = "";
        public string name = "";
        public int score;
        public bool connected = true;
        public bool isHost;
        public bool submitted;
        public int av = -1;   // アイコン（-1 = おまかせ）

        public D ToDict() => new D {
            { "id", id }, { "name", name }, { "score", score }, { "connected", connected }, { "isHost", isHost }, { "submitted", submitted }, { "av", av } };

        public static PlayerInfo FromDict(D d) => new PlayerInfo
        {
            id = Json.Str(d, "id"),
            name = Json.Str(d, "name", "?"),
            score = Json.Int(d, "score"),
            connected = Json.Bool(d, "connected", true),
            isHost = Json.Bool(d, "isHost"),
            submitted = Json.Bool(d, "submitted"),
            av = Math.Max(-1, Math.Min(99, Json.Int(d, "av", -1))),
        };
    }

    public class HistEntry
    {
        public string id = "";
        public string name = "";
        public Answer answer = Answer.None;
        public bool correct;
    }

    public class HistRound
    {
        public int round;
        public string topic = "";
        public string example = "";
        public string topicBy = "";
        public string topicGenre = "";
        public bool allBonus;
        public List<HistEntry> entries = new List<HistEntry>();

        public D ToDict()
        {
            var es = new List<object>();
            foreach (var e in entries)
                es.Add(new D { { "id", e.id }, { "name", e.name }, { "answer", e.answer.ToDict() }, { "correct", e.correct } });
            return new D { { "round", round }, { "topic", topic }, { "example", example }, { "topicBy", topicBy }, { "topicGenre", topicGenre }, { "allBonus", allBonus }, { "entries", es } };
        }

        public static HistRound FromDict(D d)
        {
            var h = new HistRound
            {
                round = Json.Int(d, "round"),
                topic = Json.Str(d, "topic"),
                example = Json.Str(d, "example"),
                topicBy = Json.Str(d, "topicBy"),
                topicGenre = Json.Str(d, "topicGenre"),
                allBonus = Json.Bool(d, "allBonus"),
            };
            var arr = Json.Arr(Json.Get(d, "entries"));
            if (arr != null)
                foreach (var o in arr)
                {
                    var ed = Json.Obj(o);
                    if (ed == null) continue;
                    h.entries.Add(new HistEntry
                    {
                        id = Json.Str(ed, "id"),
                        name = Json.Str(ed, "name", "?"),
                        answer = Answer.FromObject(Json.Get(ed, "answer")),
                        correct = Json.Bool(ed, "correct"),
                    });
                }
            return h;
        }
    }

    /// <summary>ホストから全員に配られる、画面表示用の公開状態。</summary>
    public class GameView
    {
        public string phase = "lobby";   // lobby / collect / topic / answer / reveal / result / final
        public int round;
        public int totalRounds = 5;
        public int timeLimit = 60;
        public bool hostPlays = true;
        public string mode = Modes.Random;
        public List<string> genres = new List<string>();   // 空 = すべて
        public int roundsSetting = 5;
        public int bringCount = 3;
        public int mixCount;
        public int broughtTotal;
        public string topic = "";
        public string topicBy = "";      // reveal / result のときだけ
        public string topicGenre = "";   // reveal / result のときだけ
        public string hostId = "";
        public double remaining;         // 回答の残り時間（ミリ秒）
        public List<string> participants = new List<string>();
        public List<PlayerInfo> players = new List<PlayerInfo>();
        public Dictionary<string, Answer> answers;      // reveal / result のときだけ
        public string example = "";
        public Dictionary<string, bool> judgments;      // result のときだけ
        public Dictionary<string, int> roundPoints;     // result のときだけ
        public bool allBonus;
        public List<HistRound> history;                 // final のときだけ

        public PlayerInfo Player(string id)
        {
            foreach (var p in players) if (p.id == id) return p;
            return null;
        }
        public int PlayerIndex(string id)
        {
            for (int i = 0; i < players.Count; i++) if (players[i].id == id) return i;
            return 0;
        }

        public D ToDict()
        {
            var ps = new List<object>();
            foreach (var p in players) ps.Add(p.ToDict());
            var d = new D
            {
                { "phase", phase }, { "round", round }, { "totalRounds", totalRounds }, { "timeLimit", timeLimit },
                { "hostPlays", hostPlays }, { "mode", mode }, { "genres", new List<object>(genres) }, { "roundsSetting", roundsSetting },
                { "bringCount", bringCount }, { "mixCount", mixCount }, { "broughtTotal", broughtTotal },
                { "topic", topic }, { "topicBy", topicBy }, { "topicGenre", topicGenre }, { "hostId", hostId },
                { "remaining", remaining }, { "participants", new List<object>(participants) }, { "players", ps },
            };
            if (answers != null)
            {
                var a = new D();
                foreach (var kv in answers) a[kv.Key] = kv.Value.ToDict();
                d["answers"] = a;
                d["example"] = example;
            }
            if (judgments != null)
            {
                var j = new D(); foreach (var kv in judgments) j[kv.Key] = kv.Value;
                var r = new D(); foreach (var kv in roundPoints) r[kv.Key] = kv.Value;
                d["judgments"] = j; d["roundPoints"] = r; d["allBonus"] = allBonus;
            }
            if (history != null)
            {
                var h = new List<object>();
                foreach (var x in history) h.Add(x.ToDict());
                d["history"] = h;
            }
            return d;
        }

        public static GameView FromDict(D d)
        {
            var v = new GameView
            {
                phase = Json.Str(d, "phase", "lobby"),
                round = Json.Int(d, "round"),
                totalRounds = Json.Int(d, "totalRounds", 5),
                timeLimit = Math.Max(0, Json.Int(d, "timeLimit", 60)),
                hostPlays = Json.Bool(d, "hostPlays", true),
                mode = Json.Str(d, "mode", Modes.Random),
                roundsSetting = Json.Int(d, "roundsSetting", 5),
                bringCount = Json.Int(d, "bringCount", 3),
                mixCount = Json.Int(d, "mixCount"),
                broughtTotal = Json.Int(d, "broughtTotal"),
                topic = Json.Str(d, "topic"),
                topicBy = Json.Str(d, "topicBy"),
                topicGenre = Json.Str(d, "topicGenre"),
                hostId = Json.Str(d, "hostId"),
                remaining = Json.Num(d, "remaining"),
                example = Json.Str(d, "example"),
                allBonus = Json.Bool(d, "allBonus"),
            };
            var gs = Json.Arr(Json.Get(d, "genres"));
            if (gs != null) foreach (var o in gs) if (o is string g) v.genres.Add(g);
            var parts = Json.Arr(Json.Get(d, "participants"));
            if (parts != null) foreach (var o in parts) if (o is string s) v.participants.Add(s);
            var ps = Json.Arr(Json.Get(d, "players"));
            if (ps != null) foreach (var o in ps) { var pd = Json.Obj(o); if (pd != null) v.players.Add(PlayerInfo.FromDict(pd)); }
            var ans = Json.Obj(Json.Get(d, "answers"));
            if (ans != null)
            {
                v.answers = new Dictionary<string, Answer>();
                foreach (var kv in ans) v.answers[kv.Key] = Answer.FromObject(kv.Value);
            }
            var j = Json.Obj(Json.Get(d, "judgments"));
            if (j != null)
            {
                v.judgments = new Dictionary<string, bool>();
                foreach (var kv in j) v.judgments[kv.Key] = kv.Value is bool b ? b : (kv.Value is double n && n != 0);
                v.roundPoints = new Dictionary<string, int>();
                var r = Json.Obj(Json.Get(d, "roundPoints"));
                if (r != null) foreach (var kv in r) v.roundPoints[kv.Key] = kv.Value is double n ? (int)Math.Round(n) : 0;
            }
            var hist = Json.Arr(Json.Get(d, "history"));
            if (hist != null)
            {
                v.history = new List<HistRound>();
                foreach (var o in hist) { var hd = Json.Obj(o); if (hd != null) v.history.Add(HistRound.FromDict(hd)); }
            }
            return v;
        }
    }
}
