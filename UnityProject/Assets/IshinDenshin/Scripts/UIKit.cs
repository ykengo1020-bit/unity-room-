// コードで uGUI を組み立てるための小道具（角丸スプライト、ボタン、ラベル、レイアウト）。
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IshinDenshin
{
    public static class UIKit
    {
        public static Font Font;
        public static Sprite Round;        // 角丸（塗り）
        public static Sprite RoundLine;    // 角丸（枠線）
        public static Sprite Circle;
        public static Sprite Ring;         // ドーナツ形（ダイヤル用）

        public static readonly Color Bg = Hex("#fff6ec");
        public static readonly Color Ink = Hex("#3a2e2a");
        public static readonly Color Muted = Hex("#8a7b73");
        public static readonly Color Line = Hex("#f0e2d4");
        public static readonly Color Cream = Hex("#fffaf4");
        public static readonly Color Coral = Hex("#ff6f61");
        public static readonly Color CoralD = Hex("#e5574a");
        public static readonly Color Teal = Hex("#2bb3a3");
        public static readonly Color TealD = Hex("#1f978a");
        public static readonly Color Gold = Hex("#ffc548");
        public static readonly Color Ok = Hex("#22a06b");
        public static readonly Color Ng = Hex("#e5484d");
        public static readonly Color[] AvatarColors =
        {
            Hex("#ff6f61"), Hex("#2bb3a3"), Hex("#f5a524"), Hex("#8b5cf6"), Hex("#3b82f6"), Hex("#e2557b"), Hex("#22a06b"), Hex("#a0704b"),
        };

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
        public static Color Alpha(Color c, float a) { c.a = a; return c; }

        public static void Init()
        {
            Font = Resources.Load<Font>("IshinFont");
            if (Font == null)
            {
                Debug.LogWarning("日本語フォント Resources/IshinFont.ttf が見つかりません");
                try { Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
                if (Font == null) try { Font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            }
            Round = MakeRoundSprite(96, 32, 0);
            RoundLine = MakeRoundSprite(96, 32, 4);
            Circle = MakeRoundSprite(128, 64, 0);
            Ring = MakeRoundSprite(128, 64, 14);
        }

        // 角丸の距離関数でアンチエイリアス付きのスプライトを作る
        static Sprite MakeRoundSprite(int size, int radius, float line)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
                    float a = Mathf.Clamp01(0.5f - d);
                    if (line > 0) a *= Mathf.Clamp01(d + line + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            float b = Mathf.Min(radius, size / 2f - 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        // ===== 基本 =====
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Stretch(RectTransform rt, float l = 0, float r = 0, float t = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        public static Image Img(Transform parent, string name, Color c, Sprite s = null, float cornerScale = 1f)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            if (s != null)
            {
                img.sprite = s;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = cornerScale;
            }
            return img;
        }

        public static LayoutElement LE(Component c, float prefH = -1, float minH = -1, float prefW = -1, float flexW = -1, float flexH = -1)
        {
            var le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = prefH; le.minHeight = minH; le.preferredWidth = prefW; le.flexibleWidth = flexW; le.flexibleHeight = flexH;
            return le;
        }

        public static VerticalLayoutGroup VL(Component c, int pad = 0, float spacing = 0, TextAnchor align = TextAnchor.UpperCenter)
        {
            var g = c.gameObject.AddComponent<VerticalLayoutGroup>();
            g.padding = new RectOffset(pad, pad, pad, pad);
            g.spacing = spacing;
            g.childAlignment = align;
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = true; g.childForceExpandHeight = false;
            return g;
        }

        public static HorizontalLayoutGroup HL(Component c, int pad = 0, float spacing = 0, TextAnchor align = TextAnchor.MiddleCenter, bool expand = true)
        {
            var g = c.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.padding = new RectOffset(pad, pad, pad, pad);
            g.spacing = spacing;
            g.childAlignment = align;
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = expand; g.childForceExpandHeight = true;
            return g;
        }

        public static Text Label(Transform parent, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter, string name = "Label")
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = s;
            t.fontSize = size;
            t.color = c;
            t.alignment = a;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.1f;
            t.raycastTarget = false;
            t.supportRichText = false;
            return t;
        }

        /// <summary>白い角丸のカード（縦並び）。</summary>
        public static RectTransform Card(Transform parent, int pad = 26, float spacing = 14, Color? bg = null)
        {
            var img = Img(parent, "Card", bg ?? Color.white, Round, 1f);
            var sh = img.gameObject.AddComponent<Shadow>();
            sh.effectColor = Alpha(Ink, 0.08f); sh.effectDistance = new Vector2(0, -6);
            Border(img.transform, Line, 1f);
            VL(img, pad, spacing);
            return (RectTransform)img.transform;
        }

        /// <summary>枠線（レイアウトに影響しない）。</summary>
        public static Image Border(Transform parent, Color c, float cornerScale)
        {
            var b = Img(parent, "Border", c, RoundLine, cornerScale);
            b.raycastTarget = false;
            Stretch((RectTransform)b.transform);
            b.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return b;
        }

        public class Btn
        {
            public Button button;
            public Image bg;
            public Text label;
            public Image border;
            public GameObject go => button.gameObject;
            public bool Interactable { get => button.interactable; set { button.interactable = value; label.color = Alpha(label.color, value ? 1f : 0.45f); bg.color = Alpha(bg.color, value ? 1f : 0.5f); } }
            public string Text { get => label.text; set => label.text = value; }
            public void SetColors(Color back, Color fore) { bg.color = Alpha(back, button.interactable ? 1 : 0.5f); label.color = Alpha(fore, button.interactable ? 1 : 0.45f); }
            public void SetActive(bool v) => button.gameObject.SetActive(v);
        }

        public static Btn Button(Transform parent, string text, Color back, Color fore, int fontSize, float height, Action onClick, bool raised = true, float cornerScale = 1.4f)
        {
            var img = Img(parent, "Button:" + text, back, Round, cornerScale);
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.88f, 0.88f, 0.88f);   // カーソルを乗せると少し暗く
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.74f, 0.74f, 0.74f);       // 押すとさらに暗く
            colors.disabledColor = Color.white;
            colors.fadeDuration = 0.06f;
            b.colors = colors;
            b.onClick.AddListener(() => { Sfx.Click(); });
            if (onClick != null) b.onClick.AddListener(() => onClick());
            if (raised)
            {
                var sh = img.gameObject.AddComponent<Shadow>();
                sh.effectColor = Ink; sh.effectDistance = new Vector2(0, -5);
                img.gameObject.AddComponent<PressFx>().shadow = sh;   // 押すとぺこっと凹む
            }
            else img.gameObject.AddComponent<PressFx>();
            var border = Border(img.transform, raised ? Ink : Line, cornerScale * 0.9f);
            var t = Label(img.transform, text, fontSize, fore, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(t.rectTransform, 6, 6, 0, 0);
            if (height > 0) LE(img, height, height);
            return new Btn { button = b, bg = img, label = t, border = border };
        }

        /// <summary>どうぶつ風のアイコン（番号ごとに顔が変わる）。</summary>
        public static Image Avatar(Transform parent, string name, int index, float size)
        {
            // 枠（固定サイズ）の中に丸を置く。行の高さに引き伸ばされて楕円になるのを防ぐ。
            var wrap = Rect("AvatarWrap", parent);
            LE(wrap, size, size, size, 0);
            wrap.GetComponent<LayoutElement>().minWidth = size;
            int k = ((index % AvatarColors.Length) + AvatarColors.Length) % AvatarColors.Length;
            int kind = k % 6;
            float d = size * 0.8f;                       // 顔の大きさ
            Color baseC = AvatarColors[k];
            Color dark = new Color(0.24f, 0.18f, 0.16f);
            Color earC = kind == 4 ? dark : Color.Lerp(baseC, dark, 0.18f);
            // 耳（顔より先に作って後ろへ）
            if (kind == 1)       // うさぎ：長い耳
            {
                Blob(wrap, earC, new Vector2(-d * 0.22f, d * 0.52f), new Vector2(d * 0.26f, d * 0.62f));
                Blob(wrap, earC, new Vector2(d * 0.22f, d * 0.52f), new Vector2(d * 0.26f, d * 0.62f));
            }
            else if (kind == 3)  // いぬ：たれ耳
            {
                Blob(wrap, earC, new Vector2(-d * 0.5f, d * 0.12f), new Vector2(d * 0.26f, d * 0.5f));
                Blob(wrap, earC, new Vector2(d * 0.5f, d * 0.12f), new Vector2(d * 0.26f, d * 0.5f));
            }
            else if (kind != 5)  // くま・ねこ・パンダ：まるい耳
            {
                float ex = kind == 2 ? 0.34f : 0.4f;
                float es = kind == 2 ? 0.3f : 0.32f;
                Blob(wrap, earC, new Vector2(-d * ex, d * 0.42f), new Vector2(d * es, d * es));
                Blob(wrap, earC, new Vector2(d * ex, d * 0.42f), new Vector2(d * es, d * es));
            }
            var img = Img(wrap, "Avatar", kind == 4 ? new Color(0.97f, 0.97f, 0.97f) : baseC, Circle);
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(d, d);
            r.anchoredPosition = new Vector2(0, -size * 0.04f);
            // 顔
            if (kind == 4)       // パンダ：目のまわり
            {
                Blob(img.rectTransform, dark, new Vector2(-d * 0.22f, d * 0.06f), new Vector2(d * 0.22f, d * 0.28f));
                Blob(img.rectTransform, dark, new Vector2(d * 0.22f, d * 0.06f), new Vector2(d * 0.22f, d * 0.28f));
            }
            Color eye = kind == 4 ? Color.white : dark;
            Blob(img.rectTransform, kind == 4 ? Color.white : dark, new Vector2(-d * 0.2f, d * 0.06f), new Vector2(d * 0.1f, d * 0.12f));
            Blob(img.rectTransform, kind == 4 ? Color.white : dark, new Vector2(d * 0.2f, d * 0.06f), new Vector2(d * 0.1f, d * 0.12f));
            if (kind == 5)       // ひよこ：くちばし
                Blob(img.rectTransform, new Color(1f, 0.55f, 0.1f), new Vector2(0, -d * 0.12f), new Vector2(d * 0.2f, d * 0.12f));
            else
                Blob(img.rectTransform, dark, new Vector2(0, -d * 0.14f), new Vector2(d * 0.14f, d * 0.09f));
            return img;
        }

        static void Blob(Transform parent, Color c, Vector2 pos, Vector2 sz)
        {
            var i = Img(parent, "Part", c, Circle);
            i.type = Image.Type.Simple;
            i.raycastTarget = false;
            var r = i.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = sz;
            r.anchoredPosition = pos;
        }

        public static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i).gameObject;
                c.SetActive(false);
                UnityEngine.Object.Destroy(c);
            }
        }
    }

    /// <summary>ボタンを押している間だけ、少し沈ませる（影が小さくなる）。</summary>
    public class PressFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Shadow shadow;
        bool pressed;
        Vector2 shadowDist;
        const float Sink = 4f;

        void Awake() { if (shadow != null) shadowDist = shadow.effectDistance; }

        public void OnPointerDown(PointerEventData e)
        {
            if (pressed) return;
            var b = GetComponent<Button>();
            if (b != null && !b.interactable) return;
            pressed = true;
            var rt = (RectTransform)transform;
            rt.anchoredPosition += new Vector2(0, -Sink);
            if (shadow != null) shadow.effectDistance = new Vector2(shadowDist.x, shadowDist.y + Sink);
        }

        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();
        void OnDisable() => Release();

        void Release()
        {
            if (!pressed) return;
            pressed = false;
            var rt = (RectTransform)transform;
            rt.anchoredPosition += new Vector2(0, Sink);
            if (shadow != null) shadow.effectDistance = shadowDist;
        }
    }
}
