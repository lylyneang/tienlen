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
adb shell pm list packages | grep tienlen
shot() {
  adb shell screencap -p /sdcard/$1.png
  adb pull /sdcard/$1.png shots/$1.png
  ls -lh shots/$1.png
}
echo "=== launch ==="
adb shell am start -n com.samneang.tienlen/com.unity3d.player.UnityPlayerActivity
sleep 15
shot 01_launch_15s
sleep 20
shot 02_login_35s
adb shell pidof com.samneang.tienlen
adb shell dumpsys window windows | grep -i -A2 -B2 tienlen | head -40
# Tap email field (center, upper third) and type test account if provided
SIZE=$(adb shell wm size | grep -o '[0-9]*x[0-9]*' | tail -1)
echo "wm size: $SIZE"
W=2560; H=1440  # landscape surface after rotation
# Landscape: width is the long side after rotation; use fractions of reported size
tap_frac() {
  X=$(awk "BEGIN{printf \"%d\", $W*$1}")
  Y=$(awk "BEGIN{printf \"%d\", $H*$2}")
  echo "tap $X $Y"
  adb shell input tap $X $Y
  sleep 2
}
# 18+ consent teal button
tap_frac 0.50 0.62
sleep 5
shot 03_after_consent
if [ -n "$TEST_EMAIL" ]; then
  tap_frac 0.50 0.335
  shot 04_email_tap
  adb shell input text "$TEST_EMAIL"
  sleep 1
  shot 05_email_typed
  adb shell input keyevent 111
  sleep 1
  tap_frac 0.50 0.435
  adb shell input text "$TEST_PASSWORD"
  sleep 1
  shot 06_password_typed
  adb shell input keyevent 111
  sleep 1
  tap_frac 0.50 0.62
  sleep 10
  shot 07_after_login_tap
  sleep 15
  shot 08_lobby
fi
adb logcat -d > shots/logcat.txt
grep -i -E "unity|tienlen|fatal|exception" shots/logcat.txt | tail -50
echo "=== done ==="
ls -lh shots/
exit 0
