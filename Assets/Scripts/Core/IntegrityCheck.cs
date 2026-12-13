using System;
using System.IO;
using UnityEngine;

namespace TienLen.Core
{
    // Light environment checks (v17 anti-hacker): rooted device, attached
    // debugger, emulator. LOG ONLY - this never blocks gameplay, never shows
    // UI and never throws. The point is visibility in logcat / crash reports
    // (and a small deterrent), not enforcement: every one of these signals
    // can be spoofed by a determined attacker, and some legitimate players
    // use rooted phones, so punishing them would hurt real users.
    //
    // Call once at startup, before anything else reads saved data:
    // Bootstrap.Awake, first line:
    //     TienLen.Core.IntegrityCheck.RunOnce();
    public static class IntegrityCheck
    {
        const string Tag = "[TienLenIntegrity]";
        static bool _ran;

        public static void RunOnce()
        {
            if (_ran) return;
            _ran = true;
            try
            {
                int findings = 0;
                findings += CheckDebugger();
#if UNITY_ANDROID && !UNITY_EDITOR
                findings += CheckRootFiles();
                findings += CheckBuildTags();
                findings += CheckEmulator();
#endif
                if (findings == 0)
                    Debug.Log(Tag + " environment checks done, no indicators found.");
            }
            catch (Exception e)
            {
                // Never let a check break startup.
                Debug.LogWarning(Tag + " check failed: " + e.Message);
            }
        }

        static int CheckDebugger()
        {
            int findings = 0;
            try
            {
                if (System.Diagnostics.Debugger.IsAttached)
                {
                    Debug.LogWarning(Tag + " managed debugger attached.");
                    findings++;
                }
            }
            catch { }
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (AndroidJavaClass debug = new AndroidJavaClass("android.os.Debug"))
                {
                    if (debug.CallStatic<bool>("isDebuggerConnected"))
                    {
                        Debug.LogWarning(Tag + " Android debugger connected.");
                        findings++;
                    }
                }
            }
            catch { }
#endif
            return findings;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static readonly string[] RootPaths =
        {
            "/system/bin/su", "/system/xbin/su", "/sbin/su", "/su/bin/su",
            "/data/local/xbin/su", "/data/local/bin/su", "/data/local/su",
            "/system/sd/xbin/su", "/system/bin/failsafe/su",
            "/system/app/Superuser.apk", "/system/app/SuperSU.apk",
            "/sbin/.magisk", "/data/adb/magisk", "/system/etc/init.d/99SuperSUDaemon",
        };

        static int CheckRootFiles()
        {
            int findings = 0;
            foreach (string path in RootPaths)
            {
                try
                {
                    if (File.Exists(path) || Directory.Exists(path))
                    {
                        Debug.LogWarning(Tag + " root indicator found: " + path);
                        findings++;
                    }
                }
                catch { }
            }
            return findings;
        }

        static int CheckBuildTags()
        {
            try
            {
                string tags = BuildField("TAGS");
                if (tags != null && tags.IndexOf("test-keys", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Debug.LogWarning(Tag + " build signed with test-keys (custom/rooted ROM?): " + tags);
                    return 1;
                }
            }
            catch { }
            return 0;
        }

        static int CheckEmulator()
        {
            int findings = 0;
            try
            {
                string fingerprint = BuildField("FINGERPRINT") ?? "";
                string model = BuildField("MODEL") ?? "";
                string manufacturer = BuildField("MANUFACTURER") ?? "";
                string brand = BuildField("BRAND") ?? "";
                string device = BuildField("DEVICE") ?? "";
                string product = BuildField("PRODUCT") ?? "";
                string hardware = BuildField("HARDWARE") ?? "";

                if (ContainsAny(fingerprint, "generic", "unknown", "emulator") ||
                    ContainsAny(model, "google_sdk", "emulator", "android sdk built for", "sdk_gphone") ||
                    ContainsAny(manufacturer, "genymotion") ||
                    (ContainsAny(brand, "generic") && ContainsAny(device, "generic")) ||
                    ContainsAny(product, "sdk", "emulator", "simulator") ||
                    ContainsAny(hardware, "goldfish", "ranchu"))
                {
                    Debug.LogWarning(Tag + " emulator indicators: fingerprint=" + fingerprint +
                                     " model=" + model + " hardware=" + hardware);
                    findings++;
                }
            }
            catch { }
            return findings;
        }

        static string BuildField(string field)
        {
            try
            {
                using (AndroidJavaClass build = new AndroidJavaClass("android.os.Build"))
                    return build.GetStatic<string>(field);
            }
            catch
            {
                return null;
            }
        }
#endif

        static bool ContainsAny(string text, params string[] needles)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string needle in needles)
                if (text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
