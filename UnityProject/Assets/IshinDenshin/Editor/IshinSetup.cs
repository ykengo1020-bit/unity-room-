// エディタ用：シーン作成・unityroom 向けの設定・WebGL ビルドをメニューから実行できるようにする。
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace IshinDenshin.EditorTools
{
    [InitializeOnLoad]
    public static class IshinSetup
    {
        const string ScenePath = "Assets/IshinDenshin/Scenes/Main.unity";
        const string BuildDir = "Builds/unityroom";
        const string AutoKey = "IshinDenshin.AutoSetupDone";

        static IshinSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool(AutoKey, false)) return;
                SessionState.SetBool(AutoKey, true);
                if (!File.Exists(ScenePath)) Setup(false);
            };
        }

        [MenuItem("以心伝心/1. セットアップ（シーンと unityroom 用の設定）", priority = 1)]
        public static void SetupMenu() => Setup(true);

        static void Setup(bool interactive)
        {
            // シーン（中身は空でOK。ゲームは起動時に自動で組み立てられる）
            if (!File.Exists(ScenePath))
            {
                if (EditorSceneManager.GetActiveScene().isDirty)
                {
                    if (!interactive)
                    {
                        Debug.Log("[以心伝心] 未保存のシーンがあるため自動セットアップをスキップしました。メニュー「以心伝心 > 1. セットアップ」を実行してください。");
                        return;
                    }
                    if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                var cam = Camera.main;
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(1f, 0.965f, 0.925f);
                    cam.orthographic = true;
                }
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.Refresh();
            }
            else if (interactive && EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    EditorSceneManager.OpenScene(ScenePath);
            }

            // ビルドに含めるシーンを Main だけにする
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            ApplyPlayerSettings();
            Debug.Log("[以心伝心] セットアップ完了。Play で「ひとりで練習」を試せます。通信は WebGL ビルドで動きます。");
            if (interactive)
                EditorUtility.DisplayDialog("以心伝心", "セットアップが終わりました。\n\n・▶ Play で「ひとりで練習」を試せます\n・メニュー「以心伝心 > 2. unityroom 用に WebGL ビルド」でアップロード用ファイルを作れます", "OK");
        }

        static void ApplyPlayerSettings() => ApplyPlayerSettings(false);

        static void ApplyPlayerSettings(bool forGitHubPages)
        {
            PlayerSettings.productName = "以心伝心ゲーム";
            PlayerSettings.runInBackground = true;
            // unityroom の指定：Gzip 圧縮・解凍フォールバックなし・開発ビルドなし
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            // GitHub Pages は .gz を圧縮ファイルとして配信しないので、ブラウザ側で解凍する（フォールバック）を使う
            PlayerSettings.WebGL.decompressionFallback = forGitHubPages;
            PlayerSettings.WebGL.dataCaching = true;
            EditorUserBuildSettings.development = false;
        }

        [MenuItem("以心伝心/2. unityroom 用に WebGL ビルド", priority = 2)]
        public static void BuildForUnityroom()
        {
            var outDir = BuildDir;
            if (!RunBuild(outDir, false)) return;
            var buildFolder = Path.Combine(outDir, "Build");
            var files = Directory.Exists(buildFolder) ? Directory.GetFiles(buildFolder).Select(Path.GetFileName).OrderBy(x => x).ToArray() : new string[0];
            Debug.Log("[以心伝心] ビルド完了: " + Path.GetFullPath(outDir) + "\nunityroom にアップロードするファイル（Build フォルダ内）:\n" + string.Join("\n", files));
            EditorUtility.DisplayDialog("以心伝心",
                "ビルドが終わりました。\n\n" + Path.GetFullPath(buildFolder) + "\n\nこのフォルダの中の\n" + string.Join("\n", files) + "\nを unityroom の「Webビルドアップロード」から登録してください。", "OK");
            EditorUtility.RevealInFinder(buildFolder);
        }

        const string RepoPrefKey = "IshinDenshin.RepoFolder";

        [MenuItem("以心伝心/3. GitHub Pages 用に WebGL ビルド", priority = 3)]
        public static void BuildForGitHubPages()
        {
            // GitHub リポジトリのフォルダ（index.html がある場所）を選んでもらう
            var repo = EditorPrefs.GetString(RepoPrefKey, "");
            if (string.IsNullOrEmpty(repo) || !Directory.Exists(repo) ||
                !EditorUtility.DisplayDialog("以心伝心", "このフォルダの unity/ に出力します:\n" + repo, "OK", "別のフォルダを選ぶ"))
            {
                repo = EditorUtility.OpenFolderPanel("GitHub リポジトリのフォルダを選んでください（unity-room-Isindensin）", repo, "");
                if (string.IsNullOrEmpty(repo)) return;
                EditorPrefs.SetString(RepoPrefKey, repo);
            }
            var outDir = Path.Combine(repo, "unity");
            if (!RunBuild(outDir, true)) return;
            Debug.Log("[以心伝心] GitHub Pages 用ビルド完了: " + outDir);
            EditorUtility.DisplayDialog("以心伝心",
                "ビルドが終わりました。\n\n" + outDir + "\n\nこの unity フォルダを GitHub に push（または GitHub の Add file → Upload files でフォルダごとアップロード）すると、\nhttps://ykengo1020-bit.github.io/unity-room-Isindensin/unity/\nで遊べるようになります。", "OK");
            EditorUtility.RevealInFinder(outDir);
        }

        [MenuItem("以心伝心/4. 前回のビルドエラーを見る", priority = 4)]
        public static void ShowLastErrors()
        {
            if (!File.Exists(ErrorLogPath)) { EditorUtility.DisplayDialog("以心伝心", "記録されたビルドエラーはありません。", "OK"); return; }
            var text = File.ReadAllText(ErrorLogPath);
            EditorGUIUtility.systemCopyBuffer = text;
            EditorUtility.DisplayDialog("以心伝心", Shorten(text, 900) + "\n\n（全文をコピーしました。チャットに Ctrl+V で貼り付けてください）", "OK");
            EditorUtility.RevealInFinder(ErrorLogPath);
        }

        const string ErrorLogPath = "Builds/ishin-build-errors.txt";

        /// <summary>ビルドを実行。失敗したら原因をダイアログに出し、全文をクリップボードとファイルに残す。</summary>
        static bool RunBuild(string outDir, bool forGitHubPages)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                EditorUtility.DisplayDialog("以心伝心",
                    "WebGL（Web）のビルドサポートが入っていません。\n\nUnity Hub → インストール → 6000.0.x の右の歯車 → モジュールを加える → 「Web Build Support」にチェックしてインストールしてから、もう一度実行してください。", "OK");
                return false;
            }

            // WebGL のビルドは、フォルダの場所に日本語や空白があると失敗しやすい
            var projectPath = Path.GetDirectoryName(Application.dataPath) ?? "";
            var fullOut = Path.GetFullPath(outDir);
            foreach (var (label, path) in new[] { ("プロジェクトの場所", projectPath), ("出力先", fullOut) })
            {
                if (path.Any(ch => ch > 127) || path.Contains(" "))
                {
                    bool go = EditorUtility.DisplayDialog("以心伝心",
                        label + "に日本語や空白が入っています。\n\n" + path +
                        "\n\nWebGL のビルドはこれが原因で失敗することがよくあります。\nプロジェクトのフォルダを、例えば\n  C:\\UnityProjects\\IshinDenshin\nのような英数字だけの場所に移してから、Unity Hub の「追加」で開き直すのがおすすめです。",
                        "このままビルドする", "やめる");
                    if (!go) return false;
                    break;
                }
            }

            Setup(false);
            if (!File.Exists(ScenePath)) Setup(true);
            if (!File.Exists(ScenePath)) { EditorUtility.DisplayDialog("以心伝心", "シーンを作れませんでした。メニュー「以心伝心 > 1. セットアップ」を先に実行してください。", "OK"); return false; }

            // ビルド中のエラーを集める
            var errors = new List<string>();
            Application.LogCallback collect = (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    errors.Add(msg.Trim() + (type == LogType.Exception && !string.IsNullOrEmpty(stack) ? "\n" + stack.Trim() : ""));
            };
            Application.logMessageReceived += collect;
            ApplyPlayerSettings(forGitHubPages);
            UnityEditor.Build.Reporting.BuildReport report = null;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                });
            }
            catch (System.Exception e)
            {
                errors.Add(e.ToString());
            }
            finally
            {
                Application.logMessageReceived -= collect;
                ApplyPlayerSettings(false);   // unityroom 用の設定に戻す
            }

            if (report != null && report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) return true;

            if (report != null)
                foreach (var step in report.steps)
                    foreach (var m in step.messages)
                        if ((m.type == LogType.Error || m.type == LogType.Exception) && !errors.Contains(m.content.Trim()))
                            errors.Add(m.content.Trim());

            var sb = new StringBuilder();
            sb.AppendLine("以心伝心ゲーム ビルドエラー");
            sb.AppendLine("Unity " + Application.unityVersion + " / 結果: " + (report != null ? report.summary.result.ToString() : "例外"));
            sb.AppendLine("プロジェクト: " + projectPath);
            sb.AppendLine();
            if (errors.Count == 0) sb.AppendLine("（エラーの詳細を取得できませんでした。Console ウィンドウの赤いメッセージを確認してください）");
            foreach (var e in errors.Distinct()) { sb.AppendLine(e); sb.AppendLine("----"); }
            var text = sb.ToString();
            try { Directory.CreateDirectory(Path.GetDirectoryName(ErrorLogPath)); File.WriteAllText(ErrorLogPath, text, Encoding.UTF8); } catch { }
            EditorGUIUtility.systemCopyBuffer = text;
            Debug.LogError("[以心伝心] ビルドに失敗しました。\n" + text);

            EditorUtility.DisplayDialog("以心伝心",
                "ビルドに失敗しました。\n\n" + Shorten(string.Join("\n\n", errors.Distinct().Take(3)), 700) +
                "\n\nエラーの全文をコピーしました。\nチャットに Ctrl+V で貼り付けて送ってください。\n（あとから見るときは メニュー「以心伝心 > 4. 前回のビルドエラーを見る」）", "OK");
            return false;
        }

        static string Shorten(string s, int max) => string.IsNullOrEmpty(s) ? "（詳細なし）" : s.Length <= max ? s : s.Substring(0, max) + "…";
    }
}
