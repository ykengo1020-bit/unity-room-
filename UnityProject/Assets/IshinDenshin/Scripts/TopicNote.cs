// お題ノート：自分で作ったお題をこの端末に保存しておく（持ち寄り・ホストが出すときにすぐ使える）。
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace IshinDenshin
{
    public static class TopicNote
    {
        const string Key = "ishin_note_v1";
        public const int MaxItems = 200;
        static List<string> cache;

        public static List<string> Items
        {
            get
            {
                if (cache != null) return cache;
                cache = new List<string>();
                var arr = Json.Arr(Json.Parse(PlayerPrefs.GetString(Key, "[]")));
                if (arr != null) foreach (var o in arr) if (o is string s && s.Trim().Length > 0) cache.Add(s.Trim());
                return cache;
            }
        }

        static void Save()
        {
            PlayerPrefs.SetString(Key, Json.Stringify(Items.Cast<object>().ToList()));
            PlayerPrefs.Save();
        }

        /// <returns>追加できたら true（空・重複・上限なら false）</returns>
        public static bool Add(string topic)
        {
            topic = (topic ?? "").Replace("\n", " ").Trim();
            if (topic.Length == 0) return false;
            if (topic.Length > GameHost.MaxTopicLen) topic = topic.Substring(0, GameHost.MaxTopicLen);
            if (Items.Contains(topic) || Items.Count >= MaxItems) return false;
            Items.Insert(0, topic);
            Save();
            return true;
        }

        public static void Remove(string topic)
        {
            if (Items.Remove(topic)) Save();
        }

        public static void Replace(string oldTopic, string newTopic)
        {
            newTopic = (newTopic ?? "").Replace("\n", " ").Trim();
            int i = Items.IndexOf(oldTopic);
            if (i < 0) return;
            if (newTopic.Length == 0) { Items.RemoveAt(i); Save(); return; }
            if (newTopic.Length > GameHost.MaxTopicLen) newTopic = newTopic.Substring(0, GameHost.MaxTopicLen);
            if (newTopic != oldTopic && Items.Contains(newTopic)) { Items.RemoveAt(i); Save(); return; }
            Items[i] = newTopic;
            Save();
        }

        /// <summary>まだ持っていないお題をランダムに n 個。</summary>
        public static List<string> Random(int n, System.Random rng, IEnumerable<string> exclude)
        {
            var ex = new HashSet<string>(exclude ?? Enumerable.Empty<string>());
            return Items.Where(t => !ex.Contains(t)).OrderBy(_ => rng.Next()).Take(n).ToList();
        }
    }
}
