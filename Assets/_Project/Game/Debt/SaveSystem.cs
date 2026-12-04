using System;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Reads and writes the save. The SaveData is turned into JSON text with Unity's JsonUtility and kept under
    /// one PlayerPrefs key. PlayerPrefs works on every platform we target, WebGL included (Beta), where a save
    /// file on disk isn't reliable; JSON keeps it one structured value that's easy to extend later.
    /// </summary>
    public static class SaveSystem
    {
        private const string SaveKey = "DebtDungeon.Save";

        /// <summary>True if a save exists on this computer.</summary>
        public static bool HasSave => PlayerPrefs.HasKey(SaveKey);

        /// <summary>The saved data, or null if there is no save or it can't be read.</summary>
        public static SaveData Load()
        {
            if (!HasSave)
            {
                return null;
            }

            SaveData save = FromJson(PlayerPrefs.GetString(SaveKey));
            if (save == null)
            {
                Debug.LogWarning("SaveSystem: the save couldn't be read, so it was ignored. New Game will replace it.");
            }

            return save;
        }

        /// <summary>Writes the save to disk now (PlayerPrefs.Save), so a crash right after doesn't lose it.</summary>
        public static void Write(SaveData save)
        {
            PlayerPrefs.SetString(SaveKey, ToJson(save));
            PlayerPrefs.Save();
        }

        /// <summary>Removes the save (after the ending), so the menu offers only New Game.</summary>
        public static void Delete()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
        }

        /// <summary>SaveData to JSON text, e.g. {"Version":1,"StartingDebt":1500,"Debt":1160,...}.</summary>
        public static string ToJson(SaveData save)
        {
            return JsonUtility.ToJson(save);
        }

        /// <summary>JSON text back to SaveData, or null for empty or broken text.</summary>
        public static SaveData FromJson(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            try
            {
                SaveData save = JsonUtility.FromJson<SaveData>(json);

                // Text that parses but isn't one of our saves (no version) counts as unreadable.
                return save != null && save.Version > 0 ? save : null;
            }
            catch (ArgumentException)
            {
                // JsonUtility throws ArgumentException on text that isn't valid JSON.
                return null;
            }
        }
    }
}
