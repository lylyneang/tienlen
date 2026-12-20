using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TienLen.EditorTools
{
    public static class BatchBuild
    {
        public static void BuildApk()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<TienLen.Bootstrap>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

            try
            {
                var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AppIcon/icon_512.png");
                if (icon != null)
                {
                    PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { icon }, IconKind.Application);
                    PlayerSettings.SetIcons(NamedBuildTarget.iOS, new[] { icon }, IconKind.Application);
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("icon: " + ex.Message); }

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.samneang.tienlen");
            PlayerSettings.productName = "Tien Len";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            // TEST BUILD on the assistant's low-memory VM: Mono + ARMv7.
            // IL2CPP's C++ compile swarm (683 objects) got the Editor killed
            // by the VM's memory limit at ~40% on 2026-12-03. Mono skips that
            // step entirely and is fine for a phone tap-test APK. The public
            // release build stays IL2CPP + ARM64 on Neang's own computer.
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.Mono2x);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = "/home/hatch/workspace/TienLenV11.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("BATCHBUILD_RESULT: " + report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        // CI build (GitHub Actions / GameCI): V12 LANDSCAPE, Mono + ARMv7 for
        // a fast test APK; output goes to <project>/build/Android/TienLen.apk.
        public static void BuildApkCI()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<TienLen.Bootstrap>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

            try
            {
                var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AppIcon/icon_512.png");
                if (icon != null)
                {
                    PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { icon }, IconKind.Application);
                    PlayerSettings.SetIcons(NamedBuildTarget.iOS, new[] { icon }, IconKind.Application);
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("icon: " + ex.Message); }

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.samneang.tienlen");
            PlayerSettings.productName = "Tien Len";
            // Start PORTRAIT (login gate, full-width keyboard); runtime
            // switches to landscape after verified login. Both allowed.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            // V15: Unity Ads 4.17.0 native deps (AndroidX) require
            // compileSdk 33+; automatic target picked android-32 in CI
            // and Gradle checkReleaseAarMetadata failed the build.
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel33;
            // v17 anti-hacker: IL2CPP (native code, no easily decompiled
            // managed DLLs) for both 32/64-bit ARM, engine code stripping
            // on, medium managed stripping, release build (no dev/debug).
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Medium);
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            // V13 FIX: force the LEGACY input manager. All game code uses
            // UnityEngine.Input + StandaloneInputModule; if the project's
            // Active Input Handling is not "Input Manager (Old)", every
            // touch is dead on the phone while the game renders fine -
            // the suspected root cause of the dead PLAY button since V5.
            try
            {
                var psAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
                var so = new SerializedObject(psAsset);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null) { prop.intValue = 0; so.ApplyModifiedProperties(); }
            }
            catch (System.Exception ex) { Debug.LogWarning("activeInputHandler: " + ex.Message); }

            var outDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "build", "Android"));
            System.IO.Directory.CreateDirectory(outDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = System.IO.Path.Combine(outDir, "TienLen.apk"),
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("BATCHBUILD_RESULT: " + report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }
        // CI build for iOS (GitHub Actions macOS runner / GameCI): produces
        // the Xcode project under <project>/build/iOS/TienLenXcode. Signing
        // and installing on an iPhone still need a Mac + an Apple ID (and
        // the $99/yr Apple Developer Program for TestFlight / App Store) -
        // this step only proves the game compiles for iPhone and keeps the
        // pipeline ready. iOS requires IL2CPP (Mono is not allowed there).
        public static void BuildIosCI()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<TienLen.Bootstrap>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

            try
            {
                var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AppIcon/icon_512.png");
                if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.iOS, new[] { icon }, IconKind.Application);
            }
            catch (System.Exception ex) { Debug.LogWarning("icon: " + ex.Message); }

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.samneang.tienlen");
            PlayerSettings.productName = "Tien Len";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            try { PlayerSettings.iOS.targetOSVersionString = "12.0"; } catch (System.Exception) { }
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);
            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.iOS;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);

            // Same V13 fix as Android: force the legacy input manager.
            try
            {
                var psAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
                var so = new SerializedObject(psAsset);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null) { prop.intValue = 0; so.ApplyModifiedProperties(); }
            }
            catch (System.Exception ex) { Debug.LogWarning("activeInputHandler: " + ex.Message); }

            var outDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "build", "iOS"));
            System.IO.Directory.CreateDirectory(outDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = System.IO.Path.Combine(outDir, "TienLenXcode"),
                target = BuildTarget.iOS,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("BATCHBUILD_RESULT: " + report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        // CI build for WebGL (GitHub Actions ubuntu runner / GameCI):
        // produces the browser version under <project>/build/WebGL, which
        // is then deployed to GitHub Pages. This is the no-Mac, no-Apple-
        // account way to play on iPhone: open the link in Safari. Unity
        // Ads does not serve ads in WebGL builds, so this version is for
        // playing/sharing; the Android APK stays the monetised version.
        // Gzip compression: GitHub Pages sends no Content-Encoding for
        // Unity files, and Unity's loader decompresses gzip in JS.
        public static void BuildWebGLCI()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<TienLen.Bootstrap>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

            PlayerSettings.productName = "Tien Len";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "PROJECT:Landscape";
            PlayerSettings.WebGL.dataCaching = false;
            PlayerSettings.WebGL.memorySize = 256;
            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.WebGL;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);

            // Same V13 fix as Android/iOS: force the legacy input manager.
            try
            {
                var psAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
                var so = new SerializedObject(psAsset);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null) { prop.intValue = 0; so.ApplyModifiedProperties(); }
            }
            catch (System.Exception ex) { Debug.LogWarning("activeInputHandler: " + ex.Message); }

            var outDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "build", "WebGL"));
            System.IO.Directory.CreateDirectory(outDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("BATCHBUILD_RESULT: " + report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }
    }
}
