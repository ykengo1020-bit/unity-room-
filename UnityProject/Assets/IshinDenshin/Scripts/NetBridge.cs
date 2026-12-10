// ブラウザ側（Plugins/WebGL/IshinNet.jslib）との橋渡し。
// WebGL ビルドでは PeerJS(WebRTC) で通信し、エディタでは通信なし（ひとりで練習のみ）になる。
using System.Runtime.InteropServices;
using UnityEngine;

namespace IshinDenshin
{
    public static class NetBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void IshinNet_Init();
        [DllImport("__Internal")] static extern int IshinNet_Ready();
        [DllImport("__Internal")] static extern void IshinNet_Host(string prefix, string code, string optsJson);
        [DllImport("__Internal")] static extern void IshinNet_Join(string prefix, string code, string optsJson);
        [DllImport("__Internal")] static extern void IshinNet_Send(string pid, string json);
        [DllImport("__Internal")] static extern void IshinNet_CloseConn(string pid);
        [DllImport("__Internal")] static extern void IshinNet_Shutdown();
        [DllImport("__Internal")] static extern void IshinNet_HubStart(string optsJson);
        [DllImport("__Internal")] static extern void IshinNet_HubStop();
        [DllImport("__Internal")] static extern void IshinNet_HubSend(string json);
        [DllImport("__Internal")] static extern string IshinNet_HubPoll();
        [DllImport("__Internal")] static extern string IshinNet_Poll();
        [DllImport("__Internal")] static extern void IshinNet_ShowInput(string title, string value, int maxLen, string placeholder);
        [DllImport("__Internal")] static extern string IshinNet_PollInput();
        [DllImport("__Internal")] static extern void IshinNet_EditBegin(string value, int maxLen, string placeholder, float fontFrac, int centered);
        [DllImport("__Internal")] static extern void IshinNet_EditRect(float x, float y, float w, float h, int visible);
        [DllImport("__Internal")] static extern string IshinNet_EditPoll();
        [DllImport("__Internal")] static extern void IshinNet_EditEnd();
        [DllImport("__Internal")] static extern void IshinNet_CopyText(string text);
        [DllImport("__Internal")] static extern string IshinNet_GetParam(string name);

        public static bool Available => true;
        public static void Init() => IshinNet_Init();
        /// <summary>1: 準備完了 / 0: 読み込み中 / -1: 失敗</summary>
        public static int Ready() => IshinNet_Ready();
        public static void Host(string prefix, string code) => IshinNet_Host(prefix, code, PeerOptions());
        public static void Join(string prefix, string code) => IshinNet_Join(prefix, code, PeerOptions());
        public static void Send(string pid, string json) => IshinNet_Send(pid, json);
        public static void CloseConn(string pid) => IshinNet_CloseConn(pid);
        public static void Shutdown() => IshinNet_Shutdown();
        public static void HubStart() => IshinNet_HubStart(PeerOptions());
        public static void HubStop() => IshinNet_HubStop();
        public static void HubSend(string json) => IshinNet_HubSend(json);
        public static string HubPoll() => IshinNet_HubPoll();
        public static string Poll() => IshinNet_Poll();
        public static bool NativeTextInput => true;
        public static void ShowInput(string title, string value, int maxLen, string placeholder)
        {
            SetCaptureKeyboard(false);   // HTML の入力欄に文字（日本語）を打てるようにする
            IshinNet_ShowInput(title, value ?? "", maxLen, placeholder ?? "");
        }
        public static string PollInput()
        {
            var r = IshinNet_PollInput();
            if (r != null) SetCaptureKeyboard(true);
            return r;
        }
        // UnityEngine.WebGLInput は Unity のバージョンによって参照できないことがあるため、リフレクションで安全に呼ぶ。
        // （入力欄側でも JS でキーを Unity に渡さないようにしているので、見つからなくても動く）
        static void SetCaptureKeyboard(bool on)
        {
            try
            {
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    var t = asm.GetType("UnityEngine.WebGLInput");
                    if (t == null) continue;
                    var p = t.GetProperty("captureAllKeyboardInput", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (p != null) p.SetValue(null, on, null);
                    return;
                }
            }
            catch (System.Exception) { }
        }
        // その場で入力（HTML の入力欄を Unity の入力欄に重ねる）
        public static void EditBegin(string value, int maxLen, string placeholder, float fontFrac, bool centered)
        {
            SetCaptureKeyboard(false);
            IshinNet_EditBegin(value ?? "", maxLen, placeholder ?? "", fontFrac, centered ? 1 : 0);
        }
        public static void EditRect(float x, float y, float w, float h, bool visible) => IshinNet_EditRect(x, y, w, h, visible ? 1 : 0);
        public static string EditPoll() => IshinNet_EditPoll();
        public static void EditEnd() => IshinNet_EditEnd();
        public static void CopyText(string t) => IshinNet_CopyText(t);
        public static string GetParam(string name) => IshinNet_GetParam(name);

        // ローカルの PeerServer でテストするとき用: ページの URL に ?peerhost=localhost&peerport=9000
        static string PeerOptions()
        {
            var host = GetParam("peerhost");
            if (string.IsNullOrEmpty(host)) return "{}";
            var d = new System.Collections.Generic.Dictionary<string, object>
            {
                { "host", host },
                { "port", int.TryParse(GetParam("peerport"), out var port) ? port : 9000 },
                { "path", string.IsNullOrEmpty(GetParam("peerpath")) ? "/" : GetParam("peerpath") },
                { "secure", GetParam("peersecure") == "1" },
            };
            return Json.Stringify(d);
        }
#else
        public static bool Available => false;
        public static void Init() { }
        public static int Ready() => -1;
        public static void Host(string prefix, string code) { }
        public static void Join(string prefix, string code) { }
        public static void Send(string pid, string json) { }
        public static void CloseConn(string pid) { }
        public static void Shutdown() { }
        public static void HubStart() { }
        public static void HubStop() { }
        public static void HubSend(string json) { }
        public static string HubPoll() => null;
        public static string Poll() => null;
        public static bool NativeTextInput => false;
        public static void ShowInput(string title, string value, int maxLen, string placeholder) { }
        public static string PollInput() => null;
        public static void EditBegin(string value, int maxLen, string placeholder, float fontFrac, bool centered) { }
        public static void EditRect(float x, float y, float w, float h, bool visible) { }
        public static string EditPoll() => null;
        public static void EditEnd() { }
        public static void CopyText(string t) { GUIUtility.systemCopyBuffer = t; }
        public static string GetParam(string name) => "";
#endif
    }
}
