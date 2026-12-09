using System;
using System.IO;
using UnityEngine;

namespace TurnBasedTactics.Persistence
{
    /// <summary>
    /// File auto-save pertempuran: persistentDataPath/battle_autosave.json, ditulis atomik (.tmp → File.Replace),
    /// sama seperti save kampanye, supaya proses Android yang dibunuh di tengah penulisan tidak merusak save.
    /// Satu slot saja: pertempuran yang sedang berjalan. Dihapus saat pertempuran berakhir / mundur.
    /// </summary>
    public static class BattleSaveSystem
    {
        private const string FileName = "battle_autosave.json";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static bool Save(BattleSaveData data)
        {
            string path = FilePath;
            string temp = path + ".tmp";
            try
            {
                data.version = BattleSaveData.CurrentVersion;
                data.savedAtUtc = DateTime.UtcNow.ToString("o");
                File.WriteAllText(temp, JsonUtility.ToJson(data, false));
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError($"[BattleSave] Gagal menyimpan: {exception.Message}");
                return false;
            }
        }

        public static bool TryLoad(out BattleSaveData data)
        {
            data = null;
            try
            {
                if (!File.Exists(FilePath))
                {
                    return false;
                }

                data = JsonUtility.FromJson<BattleSaveData>(File.ReadAllText(FilePath));
                return data != null && data.version == BattleSaveData.CurrentVersion && data.units.Count > 0;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[BattleSave] Save rusak, diabaikan: {exception.Message}");
                data = null;
                return false;
            }
        }

        /// <summary>Ada save untuk misi dengan seed ini?</summary>
        public static bool HasSaveFor(int missionSeed) => TryLoad(out BattleSaveData data) && data.missionSeed == missionSeed;

        public static void Delete()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Delete(FilePath);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[BattleSave] Gagal menghapus: {exception.Message}");
            }
        }
    }
}
