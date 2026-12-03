using UnityEditor; using UnityEditor.Build; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.SceneManagement;
namespace TienLen.EditorTools
{
    public static class BuildSetup
    {
        [MenuItem("Tien Len/Setup Scene & Build Android")]
        public static void SetupSceneAndBuildAndroid()
        {
            // 1) Create the Main scene programmatically: one GameObject with Bootstrap.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<TienLen.Bootstrap>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

            // 1b) App icon (V2): original icon drawn for this game, in Assets/AppIcon.
            // If this ever fails on another Unity version, set it by hand:
            // Edit > Project Settings > Player > Icon > pick Assets/AppIcon/icon_512.png
            try
            {
                var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AppIcon/icon_512.png");
                if (icon != null)
                {
                    PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { icon }, IconKind.Application);
                    PlayerSettings.SetIcons(NamedBuildTarget.iOS, new[] { icon }, IconKind.Application);
                    Debug.Log("Tien Len: app icon set from Assets/AppIcon/icon_512.png");
                }
                else Debug.LogWarning("Tien Len: icon not found at Assets/AppIcon/icon_512.png - set it in Player Settings > Player > Icon.");
            }
            catch (System.Exception ex) { Debug.LogWarning("Tien Len: could not set app icon automatically (" + ex.Message + "). Set it in Player Settings > Player > Icon."); }

            // 2) Android settings (AAB, as Google Play requires)
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.samneang.tienlen");
            PlayerSettings.productName = "Tien Len";
            // V12: the UI is designed LANDSCAPE (1920x1080), as Neang asked -
            // like the reference game. (V7-V11 were portrait; V5's stretched
            // ovals came from forcing landscape on a portrait-designed UI.)
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            // V13 FIX: force the LEGACY input manager (see BatchBuild.cs) -
            // otherwise every touch is dead on the phone.
            try
            {
                var psAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
                var so = new SerializedObject(psAsset);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null) { prop.intValue = 0; so.ApplyModifiedProperties(); }
            }
            catch (System.Exception ex) { Debug.LogWarning("activeInputHandler: " + ex.Message); }
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            EditorUserBuildSettings.buildAppBundle = true; // .aab
            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            Debug.Log("Tien Len: Main scene created + Android AAB settings set. Now use File > Build Settings > Build.");
            EditorUtility.DisplayDialog("Tien Len", "Scene ready: Assets/Scenes/Main.unity\nAndroid set to AAB.\nNow: File > Build Settings > Build.", "OK");
        }
    }
}
