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
        [DllImport("__Internal")] static extern string IshinNet_Poll();
        [DllImport("__Internal")] static extern void IshinNet_ShowInput(string title, string value, int maxLen, string placeholder);
        [DllImport("__Internal")] static extern string IshinNet_PollInput();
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
        public static string Poll() => IshinNet_Poll();
        public static bool NativeTextInput => true;
        public static void ShowInput(string title, string value, int maxLen, string placeholder)
        {
            WebGLInput.captureAllKeyboardInput = false;   // HTML の入力欄に文字（日本語）を打てるようにする
            IshinNet_ShowInput(title, value ?? "", maxLen, placeholder ?? "");
        }
        public static string PollInput()
        {
            var r = IshinNet_PollInput();
            if (r != null) WebGLInput.captureAllKeyboardInput = true;
            return r;
        }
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
        public static string Poll() => null;
        public static bool NativeTextInput => false;
        public static void ShowInput(string title, string value, int maxLen, string placeholder) { }
        public static string PollInput() => null;
        public static void CopyText(string t) { GUIUtility.systemCopyBuffer = t; }
        public static string GetParam(string name) => "";
#endif
    }
}
