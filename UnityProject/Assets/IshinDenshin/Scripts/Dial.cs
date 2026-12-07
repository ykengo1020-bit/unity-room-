// 回して数を決めるダイヤル。ドラッグで回す／−＋ボタンで1つずつ。値に合わせて「雰囲気」の言葉と色が変わる。
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IshinDenshin
{
    public class Dial : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        const float Sweep = 270f;          // 回せる角度（下が空いている）

        public int Min, Max, Step = 1;
        public int Value { get; private set; }
        public event Action<int> Changed;
        /// <summary>値を表示用の文字にする（例：0 → "ぜんぶ"）。</summary>
        public Func<int, string> Format = v => v.ToString();
        /// <summary>値に合わせた雰囲気（言葉と色）。</summary>
        public Func<int, (string mood, Color color)> Mood;
        public bool Interactable = true;

        Image arc, track;
        RectTransform knob, face;
        Text valueText, unitText, moodText;

        public static Dial Create(Transform parent, string title, string unit, int min, int max, int step, float size, Action<int> onChanged)
        {
            // 外側：タイトル・[−] ダイヤル [＋]・雰囲気
            var col = UIKit.Rect("Dial:" + title, parent);
            UIKit.VL(col, 0, 6);
            var t = UIKit.Label(col, title, 26, UIKit.Muted);
            UIKit.LE(t, 34);

            var row = UIKit.Rect("Row", col);
            UIKit.HL(row, 0, 10, TextAnchor.MiddleCenter, false);
            UIKit.LE(row, size);

            Dial d = null;
            var minus = UIKit.Button(row, "−", Color.white, UIKit.Ink, 34, 64, () => d.Nudge(-1), false, 3f);
            UIKit.LE(minus.bg, 64, 64, 64, 0);

            var face = UIKit.Img(row, "Face", Color.white, UIKit.Circle);
            face.type = Image.Type.Simple;
            UIKit.LE(face, size, size, size, 0);
            var sh = face.gameObject.AddComponent<Shadow>();
            sh.effectColor = UIKit.Alpha(UIKit.Ink, 0.12f); sh.effectDistance = new Vector2(0, -6);

            var plus = UIKit.Button(row, "＋", Color.white, UIKit.Ink, 34, 64, () => d.Nudge(1), false, 3f);
            UIKit.LE(plus.bg, 64, 64, 64, 0);

            d = face.gameObject.AddComponent<Dial>();
            d.face = face.rectTransform;
            d.Min = min; d.Max = max; d.Step = Math.Max(1, step);
            if (onChanged != null) d.Changed += onChanged;

            // 目盛りの輪（灰色）と、値までの輪（色つき）
            d.track = Ring(face.transform, "Track", UIKit.Line, size);
            d.track.fillAmount = Sweep / 360f;
            d.arc = Ring(face.transform, "Arc", UIKit.Teal, size);

            // 目盛り
            int ticks = 12;
            for (int i = 0; i <= ticks; i++)
            {
                float ang = -Sweep / 2 + Sweep * i / ticks;
                var tick = UIKit.Img(face.transform, "Tick", UIKit.Alpha(UIKit.Ink, 0.25f));
                tick.raycastTarget = false;
                var r = tick.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.sizeDelta = new Vector2(3, i % 3 == 0 ? 14 : 8);
                r.localRotation = Quaternion.Euler(0, 0, -ang);
                r.anchoredPosition = Dir(ang) * (size * 0.5f - 34);
            }

            // つまみ
            var knob = UIKit.Img(face.transform, "Knob", UIKit.Ink, UIKit.Circle);
            knob.type = Image.Type.Simple;
            knob.raycastTarget = false;
            d.knob = knob.rectTransform;
            d.knob.anchorMin = d.knob.anchorMax = new Vector2(0.5f, 0.5f);
            d.knob.sizeDelta = new Vector2(30, 30);
            var knobIn = UIKit.Img(knob.transform, "In", Color.white, UIKit.Circle);
            knobIn.type = Image.Type.Simple; knobIn.raycastTarget = false;
            UIKit.Stretch(knobIn.rectTransform, 9, 9, 9, 9);

            // 真ん中の数字
            d.valueText = UIKit.Label(face.transform, "", (int)(size * 0.26f), UIKit.Ink);
            d.valueText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var vr = d.valueText.rectTransform;
            vr.anchorMin = vr.anchorMax = new Vector2(0.5f, 0.5f);
            vr.sizeDelta = new Vector2(size, size * 0.34f);
            vr.anchoredPosition = new Vector2(0, 8);
            d.unitText = UIKit.Label(face.transform, unit, (int)(size * 0.11f), UIKit.Muted);
            var ur = d.unitText.rectTransform;
            ur.anchorMin = ur.anchorMax = new Vector2(0.5f, 0.5f);
            ur.sizeDelta = new Vector2(size, size * 0.14f);
            ur.anchoredPosition = new Vector2(0, -size * 0.2f);

            d.moodText = UIKit.Label(col, "", 28, UIKit.TealD);
            UIKit.LE(d.moodText, 38);

            d.SetValue(min, false);
            return d;
        }

        static Image Ring(Transform parent, string name, Color c, float size)
        {
            var img = UIKit.Img(parent, name, c, UIKit.Ring);
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Bottom;
            img.fillClockwise = true;
            img.raycastTarget = false;
            var r = img.rectTransform;
            UIKit.Stretch(r, 6, 6, 6, 6);
            // 開始位置を左下（-135°）にする
            r.localRotation = Quaternion.Euler(0, 0, -(180f - Sweep / 2f));
            return img;
        }

        // 上を 0°、時計回りを＋とした角度の方向
        static Vector2 Dir(float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
        }

        public void SetValue(int v, bool notify)
        {
            v = Mathf.Clamp(Min + Mathf.RoundToInt((float)(v - Min) / Step) * Step, Min, Max);
            bool changed = v != Value;
            Value = v;
            Refresh();
            if (notify && changed) Changed?.Invoke(v);
        }

        public void Nudge(int dir) { if (Interactable) SetValue(Value + dir * Step, true); }

        void Refresh()
        {
            if (valueText == null) return;
            float t = Max > Min ? (float)(Value - Min) / (Max - Min) : 0;
            float ang = -Sweep / 2 + Sweep * t;
            arc.fillAmount = Sweep / 360f * t;
            knob.anchoredPosition = Dir(ang) * (face.rect.width > 0 ? face.rect.width * 0.5f - 18 : 0);
            valueText.text = Format(Value);
            var col = UIKit.Teal;
            if (Mood != null)
            {
                var (m, c) = Mood(Value);
                moodText.text = m;
                col = c;
            }
            arc.color = col;
            moodText.color = Color.Lerp(col, UIKit.Ink, 0.35f);
        }

        void LateUpdate()
        {
            // 最初はレイアウト前で大きさが 0 なので、決まったらつまみの位置を直す
            if (knob != null && Mathf.Abs(lastWidth - face.rect.width) > 0.5f) { lastWidth = face.rect.width; Refresh(); }
        }
        float lastWidth = -1;

        void FromPointer(PointerEventData e)
        {
            if (!Interactable) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(face, e.position, e.pressEventCamera, out var local)) return;
            local -= face.rect.center;
            if (local.magnitude < 6) return;
            float ang = Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg;   // 上が 0°、時計回りが＋
            ang = Mathf.Clamp(ang, -Sweep / 2, Sweep / 2);   // 下のすき間は近い端へ
            float t = (ang + Sweep / 2) / Sweep;
            SetValue(Mathf.RoundToInt(Min + t * (Max - Min)), true);
        }

        public void OnPointerDown(PointerEventData e) => FromPointer(e);
        public void OnBeginDrag(PointerEventData e) => FromPointer(e);   // ScrollRect にドラッグを取られないようにする
        public void OnDrag(PointerEventData e) => FromPointer(e);
        public void OnEndDrag(PointerEventData e) { }
    }
}
