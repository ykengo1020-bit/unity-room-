// BGM と効果音。素材ファイルは使わず、コードで音を合成する（著作権の心配がなく、ファイルも増えない）。
using System;
using UnityEngine;

namespace IshinDenshin
{
    public class Sfx : MonoBehaviour
    {
        const int SR = 24000;
        static Sfx I;

        // ---- 設定（端末に保存） ----
        public static bool BgmOn { get => PlayerPrefs.GetInt("ishin_bgm", 1) == 1; set { PlayerPrefs.SetInt("ishin_bgm", value ? 1 : 0); PlayerPrefs.Save(); } }
        public static bool SeOn { get => PlayerPrefs.GetInt("ishin_se", 1) == 1; set { PlayerPrefs.SetInt("ishin_se", value ? 1 : 0); PlayerPrefs.Save(); } }
        // 音量などは 0〜10 の整数で保存
        static int GetI(string k, int d) => Mathf.Clamp(PlayerPrefs.GetInt(k, d), 0, 10);
        static void SetI(string k, int v) { PlayerPrefs.SetInt(k, Mathf.Clamp(v, 0, 10)); PlayerPrefs.Save(); }
        public static int MasterVol { get => GetI("ishin_vol_master", 10); set => SetI("ishin_vol_master", value); }
        public static int BgmVol { get => GetI("ishin_vol_bgm", 10); set => SetI("ishin_vol_bgm", value); }
        public static int SeVol { get => GetI("ishin_vol_se", 10); set => SetI("ishin_vol_se", value); }
        public static int ClickVol { get => GetI("ishin_vol_click", 10); set => SetI("ishin_vol_click", value); }
        public static int TickVol { get => GetI("ishin_vol_tick", 10); set => SetI("ishin_vol_tick", value); }
        public static int ResultVol { get => GetI("ishin_vol_result", 10); set => SetI("ishin_vol_result", value); }
        /// <summary>0: 場面に合わせる 1: いつもゆったり 2: いつもにぎやか</summary>
        public static int Mood { get => Mathf.Clamp(PlayerPrefs.GetInt("ishin_mood", 0), 0, 2); set { PlayerPrefs.SetInt("ishin_mood", Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); } }
        public static bool GridOn { get => PlayerPrefs.GetInt("ishin_grid", 1) == 1; set { PlayerPrefs.SetInt("ishin_grid", value ? 1 : 0); PlayerPrefs.Save(); } }

        AudioSource se, bgmA, bgmB;
        AudioClip cClick, cStart, cTick, cSubmit, cReveal, cOk, cNg, cBonus, cFinal, cToggle;
        float volA, volB;
        bool playing;      // true: 回答中の曲 / false: ゆったりした曲

        public static void Create(GameObject host)
        {
            if (I != null) return;
            I = host.AddComponent<Sfx>();
        }

        void Awake()
        {
            se = gameObject.AddComponent<AudioSource>();
            se.playOnAwake = false;
            bgmA = gameObject.AddComponent<AudioSource>();
            bgmB = gameObject.AddComponent<AudioSource>();
            foreach (var b in new[] { bgmA, bgmB }) { b.loop = true; b.playOnAwake = false; b.volume = 0; }

            cClick = Clip("click", 0.07f, b => { Pluck(b, 0, 1318.5f, 0.5f, 28); });
            cToggle = Clip("toggle", 0.12f, b => { Pluck(b, 0, 880f, 0.45f, 22); Pluck(b, 0.05f, 1174.7f, 0.4f, 22); });
            cTick = Clip("tick", 0.08f, b => { Pluck(b, 0, 1760f, 0.4f, 40); });
            cSubmit = Clip("submit", 0.4f, b => { Bell(b, 0, Hz(79), 0.45f, 9); Bell(b, 0.09f, Hz(84), 0.5f, 7); });
            cStart = Clip("start", 0.9f, b =>
            {
                float[] n = { 72, 76, 79, 84 };
                for (int i = 0; i < n.Length; i++) Bell(b, i * 0.11f, Hz(n[i]), 0.5f, 5);
            });
            cReveal = Clip("reveal", 0.9f, b =>
            {
                Whoosh(b, 0, 0.38f, 0.28f);
                Bell(b, 0.34f, Hz(88), 0.5f, 5); Bell(b, 0.34f, Hz(83), 0.3f, 5);
            });
            cOk = Clip("ok", 0.7f, b =>
            {
                float[] n = { 72, 76, 79 };
                for (int i = 0; i < n.Length; i++) Bell(b, i * 0.08f, Hz(n[i]), 0.5f, 6);
            });
            cNg = Clip("ng", 0.7f, b =>
            {
                float[] n = { 67, 64, 60 };
                for (int i = 0; i < n.Length; i++) Soft(b, i * 0.13f, Hz(n[i]), 0.35f, 6);
            });
            cBonus = Clip("bonus", 1.6f, b =>
            {
                float[] n = { 72, 76, 79, 84, 88 };
                for (int i = 0; i < n.Length; i++) Bell(b, i * 0.09f, Hz(n[i]), 0.5f, 3.5f);
                float t = 0.55f;
                foreach (var m in new float[] { 72, 76, 79, 84 }) Bell(b, t, Hz(m), 0.32f, 2.2f);
                Pluck(b, t, Hz(48), 0.5f, 3);
            });
            cFinal = Clip("final", 2.6f, b =>
            {
                float[] n = { 67, 72, 76, 79, 84, 79, 84, 88 };
                for (int i = 0; i < n.Length; i++) Bell(b, i * 0.13f, Hz(n[i]), 0.45f, 3.2f);
                float t = 1.1f;
                foreach (var m in new float[] { 72, 76, 79, 84, 88 }) Bell(b, t, Hz(m), 0.3f, 1.7f);
                Pluck(b, t, Hz(48), 0.5f, 2.5f); Pluck(b, t, Hz(36), 0.5f, 2.5f);
            });

            // 2 曲：ゆったり（ホーム・待機・結果）／ すこし軽快（回答中）
            bgmA.clip = Track(104, 8, false);
            bgmA.Play();
            StartCoroutine(MakeLively());   // 起動が重くならないよう、もう 1 曲は少しあとに作る
        }

        System.Collections.IEnumerator MakeLively()
        {
            yield return null;
            bgmB.clip = Track(128, 8, true);
            bgmB.Play();
        }

        // ---- 公開 API ----
        public static void Click() => P(I?.cClick, 0.55f * ClickVol / 10f);
        public static void Toggle() => P(I?.cToggle, 0.6f * ClickVol / 10f);
        public static void Tick() => P(I?.cTick, 0.5f * TickVol / 10f);
        public static void Submit() => P(I?.cSubmit, 0.7f);
        public static void StartRound() => P(I?.cStart, 0.7f);
        public static void Reveal() => P(I?.cReveal, 0.7f * ResultVol / 10f);
        public static void Ok() => P(I?.cOk, 0.7f * ResultVol / 10f);
        public static void Ng() => P(I?.cNg, 0.7f * ResultVol / 10f);
        public static void Bonus() => P(I?.cBonus, 0.8f * ResultVol / 10f);
        public static void Final() => P(I?.cFinal, 0.8f * ResultVol / 10f);
        /// <summary>true: 回答中の曲、false: ゆったりした曲</summary>
        public static void SetPlaying(bool p) { if (I != null) I.playing = p; }

        static void P(AudioClip c, float v)
        {
            if (I == null || c == null || !SeOn) return;
            if (v <= 0.001f) return;
            I.se.PlayOneShot(c, v * SeVol / 10f * MasterVol / 10f);
        }

        void Update()
        {
            float on = BgmOn ? BgmVol / 10f * MasterVol / 10f : 0f;
            bool lively = Mood == 0 ? playing : Mood == 2;
            float ta = on * (lively ? 0f : 0.22f), tb = on * (lively ? 0.2f : 0f);
            float d = Time.unscaledDeltaTime * 0.7f;
            volA = Mathf.MoveTowards(volA, ta, d);
            volB = Mathf.MoveTowards(volB, tb, d);
            bgmA.volume = volA; bgmB.volume = volB;
        }

        // ============================================================
        //  合成
        // ============================================================
        static float Hz(float midi) => 440f * Mathf.Pow(2f, (midi - 69f) / 12f);

        static AudioClip Clip(string name, float sec, Action<float[]> fill)
        {
            var buf = new float[Mathf.CeilToInt(sec * SR)];
            fill(buf);
            for (int i = 0; i < buf.Length; i++) buf[i] = Mathf.Clamp(buf[i], -1f, 1f);
            var c = AudioClip.Create(name, buf.Length, 1, SR, false);
            c.SetData(buf, 0);
            return c;
        }

        // buf に加算（wrap=true なら端を回り込む＝ループがつながる）
        static void Add(float[] buf, int i, float v, bool wrap)
        {
            if (i < 0) return;
            if (i >= buf.Length) { if (!wrap) return; i %= buf.Length; }
            buf[i] += v;
        }

        static void Pluck(float[] b, float t0, float f, float vol, float decay, bool wrap = false)
        {
            int s = (int)(t0 * SR), n = (int)(Mathf.Min(1.2f, 7f / decay) * SR);
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / SR;
                float a = Mathf.Min(1f, t / 0.003f);
                float v = Mathf.Sin(6.2832f * f * t) * Mathf.Exp(-decay * t)
                        + 0.35f * Mathf.Sin(12.566f * f * t) * Mathf.Exp(-decay * 1.8f * t)
                        + 0.15f * Mathf.Sin(18.85f * f * t) * Mathf.Exp(-decay * 2.6f * t);
                Add(b, s + k, v * a * vol, wrap);
            }
        }

        static void Bell(float[] b, float t0, float f, float vol, float decay, bool wrap = false)
        {
            int s = (int)(t0 * SR), n = (int)(Mathf.Min(2.2f, 6f / decay) * SR);
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / SR;
                float a = Mathf.Min(1f, t / 0.002f);
                float v = Mathf.Sin(6.2832f * f * t) * Mathf.Exp(-decay * t)
                        + 0.3f * Mathf.Sin(6.2832f * f * 2.01f * t) * Mathf.Exp(-decay * 1.7f * t)
                        + 0.12f * Mathf.Sin(6.2832f * f * 3.99f * t) * Mathf.Exp(-decay * 3f * t);
                Add(b, s + k, v * a * vol, wrap);
            }
        }

        // やわらかい三角波（失敗音・ベース用）
        static void Soft(float[] b, float t0, float f, float vol, float decay, bool wrap = false)
        {
            int s = (int)(t0 * SR), n = (int)(Mathf.Min(1.4f, 6f / decay) * SR);
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / SR;
                float a = Mathf.Min(1f, t / 0.006f);
                float ph = (f * t) % 1f;
                float tri = 4f * Mathf.Abs(ph - 0.5f) - 1f;
                Add(b, s + k, (tri * 0.8f + Mathf.Sin(6.2832f * f * t) * 0.3f) * Mathf.Exp(-decay * t) * a * vol, wrap);
            }
        }

        // ゆっくり立ち上がる持続音（パッド）
        static void Pad(float[] b, float t0, float dur, float f, float vol, bool wrap = false)
        {
            int s = (int)(t0 * SR), n = (int)(dur * SR);
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / SR;
                float env = Mathf.Min(t / 0.35f, 1f) * Mathf.Min((dur - t) / 0.5f, 1f);
                float v = Mathf.Sin(6.2832f * f * t) + 0.4f * Mathf.Sin(6.2832f * f * 2f * t + 0.5f) + 0.5f * Mathf.Sin(6.2832f * f * 1.004f * t);
                Add(b, s + k, v * env * vol, wrap);
            }
        }

        static void Kick(float[] b, float t0, float vol, bool wrap)
        {
            int s = (int)(t0 * SR), n = (int)(0.28f * SR);
            float ph = 0;
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / SR;
                ph += (48f + 110f * Mathf.Exp(-28f * t)) / SR;
                Add(b, s + k, Mathf.Sin(6.2832f * ph) * Mathf.Exp(-9f * t) * vol, wrap);
            }
        }

        static void Hat(float[] b, float t0, float vol, bool wrap)
        {
            int s = (int)(t0 * SR), n = (int)(0.05f * SR);
            uint r = (uint)(s * 2654435761u + 12345u);
            float prev = 0;
            for (int k = 0; k < n; k++)
            {
                r = r * 1664525u + 1013904223u;
                float x = ((r >> 9) / 8388608f) - 1f;
                float hp = x - prev; prev = x;
                Add(b, s + k, hp * Mathf.Exp(-70f * (float)k / SR) * vol, wrap);
            }
        }

        static void Whoosh(float[] b, float t0, float dur, float vol)
        {
            int s = (int)(t0 * SR), n = (int)(dur * SR);
            uint r = 777u; float lp = 0;
            for (int k = 0; k < n; k++)
            {
                r = r * 1664525u + 1013904223u;
                float x = ((r >> 9) / 8388608f) - 1f;
                float u = (float)k / n;
                float cut = 0.04f + 0.55f * u * u;
                lp += (x - lp) * cut;
                Add(b, s + k, lp * Mathf.Sin(3.1416f * u) * vol * 2.2f, false);
            }
        }

        // 8 小節ループの BGM。C → G → Am → F をくり返す。
        static AudioClip Track(int bpm, int bars, bool lively)
        {
            float beat = 60f / bpm, barLen = beat * 4f;
            float total = barLen * bars;
            var buf = new float[Mathf.RoundToInt(total * SR)];
            int[] roots = { 60, 55, 57, 53 };                       // C G Am F（明るい高さ）
            int[][] chords = { new[] { 0, 4, 7 }, new[] { 0, 4, 7 }, new[] { 0, 3, 7 }, new[] { 0, 4, 7 } };
            int[] pent = { 0, 2, 4, 7, 9 };                          // ペンタトニック
            // メロディ（和音ごとのスケール度数。-1 は休み）
            int[][] mel =
            {
                new[] { 4, -1, 2, 3, 4, -1, 2, -1 },
                new[] { 3, -1, 1, 2, 3, -1, 4, -1 },
                new[] { 2, -1, 0, 1, 2, -1, 1, -1 },
                new[] { 3, 4, 3, 2, 1, -1, 0, -1 },
            };
            for (int bar = 0; bar < bars; bar++)
            {
                float t0 = bar * barLen;
                int ci = bar % 4;
                int root = roots[ci];
                // パッド
                foreach (var iv in chords[ci]) Pad(buf, t0, barLen * 1.02f, Hz(root + 12 + iv), lively ? 0.025f : 0.035f, true);
                // ベース
                Soft(buf, t0, Hz(root - 12), 0.20f, 2.2f, true);
                Soft(buf, t0 + beat * 2f, Hz(root - 12), 0.14f, 2.5f, true);
                if (lively) { Soft(buf, t0 + beat * 1f, Hz(root - 12), 0.10f, 3f, true); Soft(buf, t0 + beat * 3f, Hz(root - 5), 0.10f, 3f, true); }
                // アルペジオ（8 分音符）
                for (int i = 0; i < 8; i++)
                {
                    int iv = chords[ci][(i % 4 == 3 ? 1 : i % 3)] + 12;
                    Pluck(buf, t0 + i * beat * 0.5f, Hz(root + iv), lively ? 0.20f : 0.16f, 6.5f, true);
                }
                // メロディ（後半 4 小節はオクターブ上でちょっと変化）
                var m = mel[ci];
                for (int i = 0; i < 8; i++)
                {
                    if (m[i] < 0) continue;
                    
                    int deg = m[i] + (bar >= 4 ? 1 : 0);
                    int note = 79 + pent[deg % 5] + (deg >= 5 ? 12 : 0) + (ci == 3 ? -5 : 0);
                    Bell(buf, t0 + i * beat * 0.5f, Hz(note), lively ? 0.26f : 0.22f, 3.5f, true);
                }
                // リズム
                if (lively)
                {
                    for (int i = 0; i < 4; i++) Kick(buf, t0 + i * beat, 0.32f, true);
                    for (int i = 0; i < 8; i++) Hat(buf, t0 + i * beat * 0.5f + (i % 2 == 1 ? 0 : 0), i % 2 == 1 ? 0.2f : 0.1f, true);
                }
                else
                {
                    Kick(buf, t0, 0.25f, true); Kick(buf, t0 + beat * 2f, 0.2f, true);
                    for (int i = 0; i < 8; i++) Hat(buf, t0 + i * beat * 0.5f, i % 2 == 1 ? 0.13f : 0.06f, true);
                }
            }
            // 全体を整える
            float peak = 0.001f;
            for (int i = 0; i < buf.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(buf[i]));
            float g = 0.85f / peak;
            for (int i = 0; i < buf.Length; i++) buf[i] *= g;
            var c = AudioClip.Create(lively ? "bgm-play" : "bgm-calm", buf.Length, 1, SR, false);
            c.SetData(buf, 0);
            return c;
        }
    }
}
