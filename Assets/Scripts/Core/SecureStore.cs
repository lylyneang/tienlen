using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace TienLen.Core
{
    // Encrypted integer storage on top of PlayerPrefs (v17 anti-hacker).
    //
    // Why: plain PlayerPrefs values (e.g. the old coin balance) can be edited
    // with any prefs-editor / root tool. Here each value is AES-256-CBC
    // encrypted and protected with an HMAC-SHA256 checksum, under storage key
    // names that are hashes (nothing readable like "coins" in the prefs file).
    // The encryption key is derived (PBKDF2) from the device id plus an
    // in-code salt, so a prefs file copied to another phone will not verify.
    //
    // Tamper behaviour: if the checksum does not match (edited value, copied
    // from another device, corrupted data), we log a warning, overwrite the
    // entry with the caller's safe default and return that default. This
    // class never throws.
    //
    // Migration: GetInt can take the old plain PlayerPrefs key. If no secure
    // entry exists yet but the legacy key does, the legacy value is moved
    // into secure storage and the plain key is deleted, so existing players
    // keep their balance. Once a secure entry exists, a legacy key that
    // reappears (someone re-adding it by hand) is ignored and deleted.
    //
    // WARNING for future versions: the salt fragments and the logical ids
    // passed by callers must never change, or every stored value will fail
    // verification and reset to the safe default.
    public static class SecureStore
    {
        // Salt split into fragments, each XOR-obfuscated (fragment 2 also
        // stored reversed), so no single readable secret sits in the binary.
        static readonly byte[] FragA = { 0x9B, 0xF0, 0x8A, 0xF9, 0x4E, 0x81, 0x57, 0x08, 0x30, 0x7F, 0x56, 0x8F };
        static readonly byte[] FragB = { 0x8E, 0x12, 0x15, 0x45, 0x9F, 0x01, 0xA4, 0x02, 0x3D, 0x9C };
        static readonly byte[] FragC = { 0x89, 0x09, 0xC3, 0x8F, 0x62, 0xAB, 0x5C, 0xDA, 0xDC, 0x14, 0xDA, 0xFF, 0xFE, 0x3D };

        static byte[] _aesKey;
        static byte[] _hmacKey;
        static readonly object Gate = new object();

        // Read an int. `id` is an internal logical name (hashed into the real
        // storage key, never stored readable). `def` is the safe default for
        // a new install AND the value restored if tampering is detected.
        // `legacyKey` (optional) is the old plain PlayerPrefs key to migrate.
        public static int GetInt(string id, int def, string legacyKey = null)
        {
            try
            {
                string dataKey = StorageKey(id, 0);
                string macKey = StorageKey(id, 1);

                if (PlayerPrefs.HasKey(dataKey))
                {
                    // Secure entry exists: it always wins. A legacy plain key
                    // showing up again is either leftovers or an edit attempt.
                    if (legacyKey != null && PlayerPrefs.HasKey(legacyKey))
                    {
                        PlayerPrefs.DeleteKey(legacyKey);
                        PlayerPrefs.Save();
                    }

                    int value;
                    if (TryRead(dataKey, macKey, out value))
                        return value;

                    Debug.LogWarning("[SecureStore] Checksum mismatch for entry '" + id +
                                     "' (edited or copied data). Resetting to safe default.");
                    WriteEntry(dataKey, macKey, def);
                    return def;
                }

                if (legacyKey != null && PlayerPrefs.HasKey(legacyKey))
                {
                    int legacy = PlayerPrefs.GetInt(legacyKey, def);
                    WriteEntry(dataKey, macKey, legacy);
                    PlayerPrefs.DeleteKey(legacyKey);
                    PlayerPrefs.Save();
                    Debug.Log("[SecureStore] Migrated legacy entry '" + id + "' to secure storage.");
                    return legacy;
                }

                // Truly new install: persist the default right away so the
                // secure entry exists from the first launch (closes the
                // window where a hand-added legacy key would be migrated).
                WriteEntry(dataKey, macKey, def);
                return def;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SecureStore] GetInt failed for '" + id + "': " + e.Message);
                return def;
            }
        }

        public static void SetInt(string id, int value)
        {
            try
            {
                WriteEntry(StorageKey(id, 0), StorageKey(id, 1), value);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SecureStore] SetInt failed for '" + id + "': " + e.Message);
            }
        }

        // ---- string secrets (session refresh token, FB fallback pw) ----
        //
        // On Android the value is AES-256-GCM encrypted with a key in
        // the Android Keystore (SecureStoreBridge.java, alias
        // tienlen_secure_v1, no user-auth requirement so the session
        // survives reboot/lockscreen change). PlayerPrefs holds only
        // "v1:<iv>:<ciphertext>" under tl_sec_<key>. Editor/non-Android
        // uses a clearly marked dev encoding; that path never ships.
        // Any crypto failure returns "" (clean re-login), never throws,
        // and never falls back to storing plaintext.
        //
        // Migration: if no secure entry exists but the legacy plaintext
        // key does, the value is encrypted, stored secure, and the
        // plaintext key deleted, so existing players stay logged in.
        // If encryption fails during migration the plaintext is kept
        // (session preserved) and migration retries next launch.
        public static string GetString(string key, string legacyKey = null)
        {
            try
            {
                string stored = PlayerPrefs.GetString("tl_sec_" + key, "");
                if (!string.IsNullOrEmpty(stored))
                {
                    // Secure entry wins; a reappearing plaintext key is
                    // leftover or tampering, remove it.
                    if (legacyKey != null && PlayerPrefs.HasKey(legacyKey))
                    {
                        PlayerPrefs.DeleteKey(legacyKey);
                        PlayerPrefs.Save();
                    }
                    return DecryptSecret(stored) ?? "";
                }
                if (legacyKey != null)
                {
                    string legacy = PlayerPrefs.GetString(legacyKey, "");
                    if (!string.IsNullOrEmpty(legacy))
                    {
                        if (SetString(key, legacy))
                        {
                            PlayerPrefs.DeleteKey(legacyKey);
                            PlayerPrefs.Save();
                            Debug.Log("[SecureStore] Migrated '" + key + "' to Keystore storage.");
                        }
                        return legacy;
                    }
                }
                return "";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SecureStore] GetString failed for '" + key + "': " + e.Message);
                return "";
            }
        }

        // Returns false if encryption failed; the previously stored
        // value (if any) is left untouched in that case.
        public static bool SetString(string key, string value)
        {
            try
            {
                if (string.IsNullOrEmpty(value))
                {
                    PlayerPrefs.DeleteKey("tl_sec_" + key);
                    PlayerPrefs.Save();
                    return true;
                }
                string enc = EncryptSecret(value);
                if (string.IsNullOrEmpty(enc))
                {
                    Debug.LogWarning("[SecureStore] Encrypt failed for '" + key + "', not stored.");
                    return false;
                }
                PlayerPrefs.SetString("tl_sec_" + key, enc);
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SecureStore] SetString failed for '" + key + "': " + e.Message);
                return false;
            }
        }

        public static void DeleteString(string key, string legacyKey = null)
        {
            try
            {
                PlayerPrefs.DeleteKey("tl_sec_" + key);
                if (legacyKey != null) PlayerPrefs.DeleteKey(legacyKey);
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SecureStore] DeleteString failed for '" + key + "': " + e.Message);
            }
        }

        static string EncryptSecret(string plain)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var bridge = new AndroidJavaClass("com.samneang.tienlen.SecureStoreBridge"))
                return bridge.CallStatic<string>("encrypt", plain);
#else
            return "dev:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plain));
#endif
        }

        static string DecryptSecret(string stored)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Only Keystore ciphertext is accepted on device; a "dev:"
            // or plaintext value here is tampering, reject it.
            if (!stored.StartsWith("v1:")) return null;
            using (var bridge = new AndroidJavaClass("com.samneang.tienlen.SecureStoreBridge"))
                return bridge.CallStatic<string>("decrypt", stored);
#else
            if (!stored.StartsWith("dev:")) return null;
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(stored.Substring(4))); }
            catch { return null; }
#endif
        }

        // ---- internals ---------------------------------------------------

        static bool TryRead(string dataKey, string macKey, out int value)
        {
            value = 0;
            try
            {
                if (!PlayerPrefs.HasKey(macKey)) return false;
                byte[] blob = Convert.FromBase64String(PlayerPrefs.GetString(dataKey, ""));
                byte[] mac = Convert.FromBase64String(PlayerPrefs.GetString(macKey, ""));
                if (blob.Length < 32) return false; // 16-byte IV + at least 1 block

                EnsureKeys();
                byte[] expected = ComputeMac(dataKey, blob);
                if (!FixedTimeEquals(expected, mac)) return false;

                byte[] iv = new byte[16];
                byte[] cipher = new byte[blob.Length - 16];
                Array.Copy(blob, 0, iv, 0, 16);
                Array.Copy(blob, 16, cipher, 0, cipher.Length);

                using (Aes aes = Aes.Create())
                {
                    aes.Key = _aesKey;
                    aes.IV = iv;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        byte[] plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
                        if (plain.Length != 4) return false;
                        value = plain[0] | (plain[1] << 8) | (plain[2] << 16) | (plain[3] << 24);
                        return true;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        static void WriteEntry(string dataKey, string macKey, int value)
        {
            EnsureKeys();
            byte[] plain = { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) };
            byte[] iv = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
                rng.GetBytes(iv);

            byte[] cipher;
            using (Aes aes = Aes.Create())
            {
                aes.Key = _aesKey;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                using (ICryptoTransform enc = aes.CreateEncryptor())
                    cipher = enc.TransformFinalBlock(plain, 0, plain.Length);
            }

            byte[] blob = new byte[16 + cipher.Length];
            Array.Copy(iv, 0, blob, 0, 16);
            Array.Copy(cipher, 0, blob, 16, cipher.Length);

            PlayerPrefs.SetString(dataKey, Convert.ToBase64String(blob));
            PlayerPrefs.SetString(macKey, Convert.ToBase64String(ComputeMac(dataKey, blob)));
            PlayerPrefs.Save();
        }

        // Encrypt-then-MAC: the HMAC covers the storage key name too, so a
        // blob copied into a different entry (e.g. coins -> remove-ads)
        // does not verify there.
        static byte[] ComputeMac(string dataKey, byte[] blob)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(dataKey);
            byte[] input = new byte[keyBytes.Length + blob.Length];
            Array.Copy(keyBytes, 0, input, 0, keyBytes.Length);
            Array.Copy(blob, 0, input, keyBytes.Length, blob.Length);
            using (HMACSHA256 hmac = new HMACSHA256(_hmacKey))
                return hmac.ComputeHash(input);
        }

        static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        // Obfuscated storage key name: hash of (salt fragment + logical id),
        // so the prefs file shows nothing readable. Derived from the salt
        // only (not the device id), so the entry is still found - and then
        // rejected by the HMAC - if the device id ever changes.
        static string StorageKey(string id, int slot)
        {
            byte[] salt = Decode(FragA, 0x5A, false);
            byte[] idBytes = Encoding.UTF8.GetBytes(id + "#" + slot);
            byte[] input = new byte[salt.Length + idBytes.Length];
            Array.Copy(salt, 0, input, 0, salt.Length);
            Array.Copy(idBytes, 0, input, salt.Length, idBytes.Length);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(input);
                StringBuilder sb = new StringBuilder("p", 21);
                for (int i = 0; i < 10; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static void EnsureKeys()
        {
            if (_aesKey != null) return;
            lock (Gate)
            {
                if (_aesKey != null) return;

                string deviceId = "";
                try { deviceId = SystemInfo.deviceUniqueIdentifier ?? ""; }
                catch { deviceId = ""; }

                byte[] a = Decode(FragA, 0x5A, false);
                byte[] b = Decode(FragB, 0xA6, true);
                byte[] c = Decode(FragC, 0x3C, false);

                byte[] password = Combine(Encoding.UTF8.GetBytes(deviceId), a, c);
                byte[] salt = Combine(b, a);
                byte[] derived;
                using (Rfc2898DeriveBytes pbkdf2 =
                       new Rfc2898DeriveBytes(password, salt, 4096, HashAlgorithmName.SHA256))
                    derived = pbkdf2.GetBytes(64);

                _aesKey = new byte[32];
                _hmacKey = new byte[32];
                Array.Copy(derived, 0, _aesKey, 0, 32);
                Array.Copy(derived, 32, _hmacKey, 0, 32);
            }
        }

        static byte[] Decode(byte[] fragment, byte mask, bool reversed)
        {
            byte[] outBytes = new byte[fragment.Length];
            for (int i = 0; i < fragment.Length; i++)
            {
                int src = reversed ? fragment.Length - 1 - i : i;
                outBytes[i] = (byte)(fragment[src] ^ mask);
            }
            return outBytes;
        }

        static byte[] Combine(params byte[][] parts)
        {
            int len = 0;
            foreach (byte[] p in parts) len += p.Length;
            byte[] outBytes = new byte[len];
            int pos = 0;
            foreach (byte[] p in parts)
            {
                Array.Copy(p, 0, outBytes, pos, p.Length);
                pos += p.Length;
            }
            return outBytes;
        }
    }
}
