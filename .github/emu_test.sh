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
# Email field, type test account, Tab to password
tap_frac 0.50 0.374; sleep 3; shot 02_email_tap
adb shell input text "$TEST_EMAIL"; sleep 2; shot 03_email_typed
adb shell input keyevent 61; sleep 2
adb shell input text "$TEST_PASSWORD"; sleep 2; shot 04_pass_typed
adb shell input keyevent 4; sleep 3; shot 05_before_login
# LOGIN button
tap_frac 0.50 0.546; sleep 10; shot 06_after_login
# Consent 18+ then personalised (teal button A)
tap_frac 0.50 0.615; sleep 4; shot 07_consent2
tap_frac 0.50 0.615; sleep 6; shot 08_lobby
# Online 10K card PLAY (5th card)
tap_frac 0.624 0.633; sleep 8; shot 09_online
sleep 10; shot 10_online_wait
adb shell pidof com.samneang.tienlen
adb logcat -d > shots/logcat.txt
grep -i -E "InvalidCast|BuildUI failed|exception" shots/logcat.txt | head -20
echo "=== done ==="; ls -lh shots/
exit 0
