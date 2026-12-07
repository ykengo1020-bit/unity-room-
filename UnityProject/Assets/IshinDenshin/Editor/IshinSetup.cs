// エディタ用：シーン作成・unityroom 向けの設定・WebGL ビルドをメニューから実行できるようにする。
using System.IO;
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
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                EditorUtility.DisplayDialog("以心伝心",
                    "WebGL（Web）のビルドサポートが入っていません。\nUnity Hub → インストール → このバージョンの歯車 → モジュールを加える → 「WebGL Build Support（Web Build Support）」を追加してください。", "OK");
                return;
            }
            Setup(false);
            if (!File.Exists(ScenePath)) Setup(true);
            ApplyPlayerSettings();

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = BuildDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                EditorUtility.DisplayDialog("以心伝心", "ビルドに失敗しました。Console のエラーを確認してください。", "OK");
                return;
            }

            var buildFolder = Path.Combine(BuildDir, "Build");
            var files = Directory.Exists(buildFolder) ? Directory.GetFiles(buildFolder).Select(Path.GetFileName).OrderBy(x => x).ToArray() : new string[0];
            Debug.Log("[以心伝心] ビルド完了: " + Path.GetFullPath(BuildDir) + "\nunityroom にアップロードするファイル（Build フォルダ内）:\n" + string.Join("\n", files));
            EditorUtility.DisplayDialog("以心伝心",
                "ビルドが終わりました。\n\n" + Path.GetFullPath(buildFolder) + "\n\nこのフォルダの中の\n" + string.Join("\n", files) + "\nを unityroom の「WebGL アップロード」から登録してください。", "OK");
            EditorUtility.RevealInFinder(buildFolder);
        }
    
        const string RepoPrefKey = "IshinDenshin.RepoFolder";

        [MenuItem("以心伝心/3. GitHub Pages 用に WebGL ビルド", priority = 3)]
        public static void BuildForGitHubPages()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                EditorUtility.DisplayDialog("以心伝心",
                    "WebGL（Web）のビルドサポートが入っていません。\nUnity Hub → インストール → このバージョンの歯車 → モジュールを加える → 「WebGL Build Support（Web Build Support）」を追加してください。", "OK");
                return;
            }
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

            Setup(false);
            if (!File.Exists(ScenePath)) Setup(true);
            ApplyPlayerSettings(true);
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                {
                    EditorUtility.DisplayDialog("以心伝心", "ビルドに失敗しました。Console のエラーを確認してください。", "OK");
                    return;
                }
            }
            finally
            {
                ApplyPlayerSettings(false);   // unityroom 用の設定に戻す
            }
            Debug.Log("[以心伝心] GitHub Pages 用ビルド完了: " + outDir);
            EditorUtility.DisplayDialog("以心伝心",
                "ビルドが終わりました。\n\n" + outDir + "\n\nこの unity フォルダを GitHub に push（または GitHub の Add file → Upload files でフォルダごとアップロード）すると、\nhttps://ykengo1020-bit.github.io/unity-room-Isindensin/unity/\nで遊べるようになります。", "OK");
            EditorUtility.RevealInFinder(outDir);
        }
    }
}
