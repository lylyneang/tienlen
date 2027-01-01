#!/bin/bash
set +e
mkdir -p shots
exec > >(tee shots/emu_log.txt) 2>&1
echo "=== device ==="
adb shell getprop ro.product.cpu.abi
adb shell wm size
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1
echo "=== install ==="
adb install -r TienLen.apk
echo "install exit: $?"
adb shell pm clear com.samneang.tienlen
shot() { adb shell screencap -p /sdcard/$1.png; adb pull /sdcard/$1.png shots/$1.png; ls -lh shots/$1.png; }
W=2560; H=1440
tap_frac() { X=$(awk "BEGIN{printf \"%d\", $W*$1}"); Y=$(awk "BEGIN{printf \"%d\", $H*$2}"); echo "tap $X $Y"; adb shell input tap $X $Y; sleep 2; }
echo "=== launch ==="
adb shell am start -n com.samneang.tienlen/com.unity3d.player.UnityPlayerActivity
sleep 18; shot 01_login
sleep 15; shot 01b_login_landscape
# Login screen proof done. adb text does not reach Unity's native
# InputField keyboard, so seed the test session directly (emulator
# root + Firebase REST with the TEST secrets, nothing echoed).
adb shell am force-stop com.samneang.tienlen
APIKEY=$(grep -o 'ApiKey = "[^"]*"' Assets/Scripts/Core/FirebaseServer.cs | cut -d'"' -f2)
RESP=$(curl -s -X POST "https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key=$APIKEY" -H 'Content-Type: application/json' -d "{\"email\":\"$TEST_EMAIL\",\"password\":\"$TEST_PASSWORD\",\"returnSecureToken\":true}")
UIDV=$(echo "$RESP" | python3 -c "import sys,json;print(json.load(sys.stdin).get('localId',''))")
REFRESH=$(echo "$RESP" | python3 -c "import sys,json;print(json.load(sys.stdin).get('refreshToken',''))")
echo "seed uid set: $([ -n "$UIDV" ] && echo yes || echo NO) refresh set: $([ -n "$REFRESH" ] && echo yes || echo NO)"
adb root; sleep 3; adb wait-for-device
cat > /tmp/prefs.xml <<XML
<?xml version='1.0' encoding='utf-8' standalone='yes' ?>
<map>
    <string name="tl_fb_email">$TEST_EMAIL</string>
    <string name="tl_fb_uid">$UIDV</string>
    <string name="tl_fb_refresh">$REFRESH</string>
    <int name="tienlen_consent_set" value="1" />
    <int name="tienlen_age18" value="1" />
    <int name="tienlen_consent_personalised" value="0" />
</map>
XML
adb push /tmp/prefs.xml /data/local/tmp/prefs.xml
adb shell "mkdir -p /data/data/com.samneang.tienlen/shared_prefs && cp /data/local/tmp/prefs.xml /data/data/com.samneang.tienlen/shared_prefs/com.samneang.tienlen.v2.playerprefs.xml && chmod 660 /data/data/com.samneang.tienlen/shared_prefs/com.samneang.tienlen.v2.playerprefs.xml && ls -l /data/data/com.samneang.tienlen/shared_prefs/"
adb shell am start -n com.samneang.tienlen/com.unity3d.player.UnityPlayerActivity
sleep 25; shot 06_after_login
sleep 8; shot 08_lobby
# SecureStore migration proof: seeded plaintext tl_fb_refresh must be
# gone, Keystore ciphertext tl_sec_tl_fb_refresh must exist. Key NAMES
# only in the log, never values (refresh token is a secret).
echo "=== prefs keys (names only) ==="
adb shell "grep -o 'name=\"[^\"]*\"' /data/data/com.samneang.tienlen/shared_prefs/com.samneang.tienlen.v2.playerprefs.xml" | sort
# Relaunch: session must survive via Keystore decrypt (still lobby,
# no login gate).
adb shell am force-stop com.samneang.tienlen; sleep 2
adb shell am start -n com.samneang.tienlen/com.unity3d.player.UnityPlayerActivity
sleep 25; shot 08b_relaunch_lobby
# Profile open/close (top-left avatar, X top-right of panel)
tap_frac 0.088 0.058; sleep 4; shot 09_profile
tap_frac 0.925 0.130; sleep 3; shot 10_lobby_after_profile
# Settings open/close (top-right, X in drawer)
tap_frac 0.845 0.058; sleep 4; shot 11_settings
tap_frac 0.968 0.033; sleep 3; shot 12_lobby_after_settings
# Offline FUN room PLAY -> join panel -> QUICK PLAY -> table -> exit
tap_frac 0.128 0.633; sleep 4; shot 13_join_panel
tap_frac 0.500 0.872; sleep 6; shot 14_offline_table
tap_frac 0.969 0.058; sleep 4; shot 15_lobby_after_offline
# Online 10K card PLAY (5th card) -> wait 5s for real humans,
# then exactly 1 bot sits; other seats keep waiting (2/4 shot).
# Dara+Malis test humans join from outside during this window,
# making 3 humans + 1 bot, then the game starts.
tap_frac 0.624 0.633; sleep 8; shot 16_online_waiting_1bot
sleep 45; shot 17_online_table_3humans_1bot
sleep 20; shot 17a_online_playing
# Settings from online top bar, then close drawer
tap_frac 0.803 0.077; sleep 4; shot 17b_online_settings
tap_frac 0.968 0.033; sleep 3; shot 17c_online_after_settings
# Exit mid-game: small exit-request panel (tap again to cancel;
# auto-leave at game end was verified in the previous build)
tap_frac 0.928 0.077; sleep 3; shot 17d_exit_request_panel
tap_frac 0.928 0.077; sleep 3; shot 18_online_after_exit_cancel
adb shell pidof com.samneang.tienlen
adb logcat -d > shots/logcat.txt
grep -i -E "InvalidCast|BuildUI failed|exception" shots/logcat.txt | head -20
echo "=== done ==="; ls -lh shots/
exit 0
