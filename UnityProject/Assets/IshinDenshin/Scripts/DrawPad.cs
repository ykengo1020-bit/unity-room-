// 手書きキャンバスと、線データ → テクスチャの描画。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IshinDenshin
{
    public static class StrokeRenderer
    {
        static readonly Dictionary<string, Color32> colorCache = new Dictionary<string, Color32>();
        public static readonly Color32 Paper = new Color32(255, 255, 255, 255);
        /// <summary>キャンバスの横:縦（座標は横も縦も 0〜1000 のまま）。</summary>
        public const float Aspect = 1.6f;
        public static int H(int w) => Mathf.RoundToInt(w / Aspect);

        public static Color32 ParseColor(string hex)
        {
            if (hex == null) hex = "#2b2b2b";
            if (colorCache.TryGetValue(hex, out var c)) return c;
            if (!ColorUtility.TryParseHtmlString(hex, out var col)) col = new Color(0.17f, 0.17f, 0.17f);
            c = col;
            c.a = 255;
            colorCache[hex] = c;
            return c;
        }

        public static void Clear(Color32[] buf)
        {
            for (int i = 0; i < buf.Length; i++) buf[i] = Paper;
        }

        // res = テクスチャの横幅。縦は H(res)。
        public static void Render(Color32[] buf, int res, IList<Stroke> strokes)
        {
            Clear(buf);
            if (strokes == null) return;
            foreach (var s in strokes) DrawStroke(buf, res, s);
        }

        public static void DrawStroke(Color32[] buf, int res, Stroke s)
        {
            var p = s.p;
            if (p.Count < 2) return;
            var col = s.e ? Paper : ParseColor(s.c);
            float r = Mathf.Max(0.6f, s.w / 1000f * res * 0.5f);
            if (p.Count == 2) { Disc(buf, res, X(p[0], res), Y(p[1], res), r, col); return; }
            for (int i = 2; i + 1 < p.Count; i += 2)
                Segment(buf, res, p[i - 2], p[i - 1], p[i], p[i + 1], r, col);
        }

        /// <summary>座標は 0〜1000（左上原点）。</summary>
        public static void SegmentNorm(Color32[] buf, int res, Stroke s, int x1, int y1, int x2, int y2)
        {
            var col = s.e ? Paper : ParseColor(s.c);
            float r = Mathf.Max(0.6f, s.w / 1000f * res * 0.5f);
            Segment(buf, res, x1, y1, x2, y2, r, col);
        }

        public static void DotNorm(Color32[] buf, int res, Stroke s, int x, int y)
        {
            var col = s.e ? Paper : ParseColor(s.c);
            float r = Mathf.Max(0.6f, s.w / 1000f * res * 0.5f);
            Disc(buf, res, X(x, res), Y(y, res), r, col);
        }

        static float X(int v, int res) => v / 1000f * res;
        static float Y(int v, int res) => (1f - v / 1000f) * H(res);   // テクスチャは下が原点

        static void Segment(Color32[] buf, int res, int x1, int y1, int x2, int y2, float r, Color32 col)
        {
            float ax = X(x1, res), ay = Y(y1, res), bx = X(x2, res), by = Y(y2, res);
            float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            float step = Mathf.Max(0.5f, r * 0.35f);
            int n = Mathf.Max(1, Mathf.CeilToInt(len / step));
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n;
                Disc(buf, res, ax + (bx - ax) * t, ay + (by - ay) * t, r, col);
            }
        }

        static void Disc(Color32[] buf, int res, float cx, float cy, float r, Color32 col)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r - 1)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt(cx + r + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r - 1)), y1 = Mathf.Min(H(res) - 1, Mathf.CeilToInt(cy + r + 1));
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - cy;
                int row = y * res;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = r + 0.5f - d;
                    if (a <= 0f) continue;
                    int idx = row + x;
                    if (a >= 1f) { buf[idx] = col; continue; }
                    var o = buf[idx];
                    buf[idx] = new Color32(
                        (byte)(o.r + (col.r - o.r) * a),
                        (byte)(o.g + (col.g - o.g) * a),
                        (byte)(o.b + (col.b - o.b) * a), 255);
                }
            }
        }

        public static Texture2D MakeTexture(IList<Stroke> strokes, int res)
        {
            var tex = new Texture2D(res, H(res), TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var buf = new Color32[res * H(res)];
            Render(buf, res, strokes);
            tex.SetPixels32(buf);
            tex.Apply(false);
            return tex;
        }
    }

    /// <summary>指・マウスで描けるキャンバス。RawImage と同じ GameObject に付ける。</summary>
    public class DrawPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public const int Res = 640;   // 横幅（縦は 400）
        static readonly int ResH = StrokeRenderer.H(Res);
        public static readonly Dictionary<string, float> Sizes = new Dictionary<string, float> { { "s", 8 }, { "m", 16 }, { "l", 30 } };
        public const float EraserSize = 60;

        public readonly List<Stroke> strokes = new List<Stroke>();
        readonly List<Stroke> undone = new List<Stroke>();
        public string color = "#2b2b2b";
        public string size = "s";
        public bool eraser;
        public event Action Changed;

        Stroke cur;
        bool drawing;
        int pointerId;
        Texture2D tex;
        Color32[] buf, disp;
        bool[] gridMask;
        bool showGrid = true;
        bool dirty;
        RectTransform rt;
        static readonly Color32 GridCol = new Color32(232, 218, 204, 255);

        /// <summary>方眼を表示する（線は絵の下に敷く。絵や消しゴムの跡には重ならない）。</summary>
        public bool ShowGrid { get => showGrid; set { if (showGrid == value) return; showGrid = value; dirty = true; } }

        public bool HasInk { get { foreach (var s in strokes) if (!s.e) return true; return false; } }
        public bool CanUndo => strokes.Count > 0;
        public bool CanRedo => undone.Count > 0;

        void Awake()
        {
            rt = (RectTransform)transform;
            tex = new Texture2D(Res, ResH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            buf = new Color32[Res * ResH];
            disp = new Color32[Res * ResH];
            gridMask = new bool[Res * ResH];
            const int cell = 40;   // 方眼は正方形（横 16 × 縦 10 マス）
            for (int p = cell; p < Res; p += cell)          // 縦の線
                for (int y = 0; y < ResH; y++)
                    for (int w = -1; w <= 0; w++) gridMask[y * Res + Mathf.Clamp(p + w, 0, Res - 1)] = true;
            for (int p = cell; p < ResH; p += cell)         // 横の線
                for (int x = 0; x < Res; x++)
                    for (int w = -1; w <= 0; w++) gridMask[Mathf.Clamp(p + w, 0, ResH - 1) * Res + x] = true;
            GetComponent<RawImage>().texture = tex;
            Redraw();
        }

        void OnDestroy() { if (tex) Destroy(tex); }

        bool ToNorm(PointerEventData e, out int x, out int y)
        {
            x = y = 0;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local)) return false;
            var r = rt.rect;
            x = Mathf.RoundToInt(Mathf.Clamp01((local.x - r.xMin) / r.width) * 1000f);
            y = Mathf.RoundToInt(Mathf.Clamp01(1f - (local.y - r.yMin) / r.height) * 1000f);
            return true;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (drawing) return;
            if (!ToNorm(e, out var x, out var y)) return;
            drawing = true;
            pointerId = e.pointerId;
            cur = new Stroke { c = color, w = eraser ? EraserSize : Sizes[size], e = eraser };
            cur.p.Add(x); cur.p.Add(y);
            undone.Clear();
            StrokeRenderer.DotNorm(buf, Res, cur, x, y);
            dirty = true;
        }

        public void OnBeginDrag(PointerEventData e) { }   // ScrollRect にドラッグを取られないようにする

        public void OnDrag(PointerEventData e)
        {
            if (!drawing || e.pointerId != pointerId) return;
            if (!ToNorm(e, out var x, out var y)) return;
            var p = cur.p;
            int lx = p[p.Count - 2], ly = p[p.Count - 1];
            if (Mathf.Abs(x - lx) + Mathf.Abs(y - ly) < 3) return;
            p.Add(x); p.Add(y);
            StrokeRenderer.SegmentNorm(buf, Res, cur, lx, ly, x, y);
            dirty = true;
        }

        public void OnEndDrag(PointerEventData e) => End(e);
        public void OnPointerUp(PointerEventData e) => End(e);

        void End(PointerEventData e)
        {
            if (!drawing || e.pointerId != pointerId) return;
            drawing = false;
            strokes.Add(cur);
            cur = null;
            Changed?.Invoke();
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            if (showGrid)
            {
                // 白い紙の部分だけ方眼の色にする → 線や消しゴムの跡が方眼の上に来る
                for (int i = 0; i < buf.Length; i++)
                {
                    var c = buf[i];
                    disp[i] = (gridMask[i] && c.r == 255 && c.g == 255 && c.b == 255) ? GridCol : c;
                }
                tex.SetPixels32(disp);
            }
            else tex.SetPixels32(buf);
            tex.Apply(false);
        }

        public void Redraw()
        {
            StrokeRenderer.Render(buf, Res, strokes);
            dirty = true;
        }

        public void Undo()
        {
            if (strokes.Count == 0) return;
            undone.Add(strokes[strokes.Count - 1]);
            strokes.RemoveAt(strokes.Count - 1);
            Redraw(); Changed?.Invoke();
        }

        public void Redo()
        {
            if (undone.Count == 0) return;
            strokes.Add(undone[undone.Count - 1]);
            undone.RemoveAt(undone.Count - 1);
            Redraw(); Changed?.Invoke();
        }

        /// <summary>全部消す（やり直しで戻せる）。</summary>
        public void ClearAll()
        {
            if (strokes.Count == 0) return;
            undone.Clear();
            for (int i = strokes.Count - 1; i >= 0; i--) undone.Add(strokes[i]);
            strokes.Clear();
            Redraw(); Changed?.Invoke();
        }

        /// <summary>新しいラウンド用にまっさらにする。</summary>
        public void ResetPad()
        {
            strokes.Clear(); undone.Clear(); cur = null; drawing = false;
            Redraw(); Changed?.Invoke();
        }
    }
}
