using System;
using System.IO;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Save System JSON lokal (Application.persistentDataPath → di Android: /data/data/&lt;package&gt;/files, privat app).
    ///
    /// Penulisan ATOMIK: tulis ke file .tmp lalu ganti file utama. Bila proses Android dibunuh di tengah penulisan,
    /// file utama lama tetap utuh (tidak ada save setengah jadi). File .bak lama disimpan sebagai cadangan
    /// yang dibaca bila file utama rusak.
    ///
    /// Trade-off: JsonUtility (bawaan Unity) cepat & tanpa dependensi, tapi tidak mendukung Dictionary/properti;
    /// karena itu semua data kampanye memakai List + field publik. Untuk save puluhan KB ini sudah sangat cukup.
    /// </summary>
    public static class SaveSystem
    {
        public const string DefaultSlot = "campaign";

        public static string GetPath(string slot) => Path.Combine(Application.persistentDataPath, slot + ".json");

        public static bool Exists(string slot = DefaultSlot) =>
            File.Exists(GetPath(slot)) || File.Exists(GetPath(slot) + ".bak");

        public static bool Save(GameSessionData data, string slot = DefaultSlot)
        {
            if (data == null)
            {
                return false;
            }

            string path = GetPath(slot);
            string tempPath = path + ".tmp";
            string backupPath = path + ".bak";
            try
            {
                data.version = GameSessionData.CurrentVersion;
                string json = JsonUtility.ToJson(data, false);
                File.WriteAllText(tempPath, json);

                if (File.Exists(path))
                {
                    // File.Replace = ganti atomik + simpan cadangan (didukung di Windows/Android/Mono).
                    File.Replace(tempPath, path, backupPath);
                }
                else
                {
                    File.Move(tempPath, path);
                }

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError($"[Save] Gagal menyimpan '{path}': {exception.Message}");
                return false;
            }
        }

        public static GameSessionData Load(string slot = DefaultSlot)
        {
            string path = GetPath(slot);
            GameSessionData data = TryRead(path);
            if (data == null)
            {
                data = TryRead(path + ".bak");
                if (data != null)
                {
                    Debug.LogWarning("[Save] File utama rusak/tidak ada, memakai cadangan .bak.");
                }
            }

            return data;
        }

        public static void Delete(string slot = DefaultSlot)
        {
            string path = GetPath(slot);
            TryDelete(path);
            TryDelete(path + ".bak");
            TryDelete(path + ".tmp");
        }

        private static GameSessionData TryRead(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                string json = File.ReadAllText(path);
                if (string.IsNullOrEmpty(json))
                {
                    return null;
                }

                GameSessionData data = JsonUtility.FromJson<GameSessionData>(json);
                return data != null && data.nodes != null && data.nodes.Count > 0 ? data : null;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Save] Gagal membaca '{path}': {exception.Message}");
                return null;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Save] Gagal menghapus '{path}': {exception.Message}");
            }
        }
    }
}
