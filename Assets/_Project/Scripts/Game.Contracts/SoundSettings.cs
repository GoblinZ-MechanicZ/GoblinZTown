using UnityEngine;

namespace Game.Contracts
{
    /// <summary>
    /// Общая громкость звука (ред. 36). Меняется в меню «Настройки», хранится в PlayerPrefs —
    /// одна и та же запись для сцены меню и для партии. Читается SoundRuntime на каждом звуке,
    /// поэтому работает и без перезапуска сцены.
    /// Ред. 55: добавлены отдельные каналы «Музыка» (GBS) и «Звуки» (всё остальное);
    /// итоговая громкость звука = Volume × канал.
    /// </summary>
    public static class SoundSettings
    {
        public const string PrefsKey = "GorodTD.SoundVolume";
        public const float DefaultVolume = 0.8f;
        public const string MusicPrefsKey = "GorodTD.MusicVolume";
        public const float DefaultMusicVolume = 0.7f;
        public const string SfxPrefsKey = "GorodTD.SfxVolume";
        public const float DefaultSfxVolume = 1f;

        public static float Volume
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsKey, DefaultVolume)); }
            set
            {
                float v = Mathf.Clamp01(value);
                if (Mathf.Approximately(PlayerPrefs.GetFloat(PrefsKey, DefaultVolume), v)) return;

                PlayerPrefs.SetFloat(PrefsKey, v);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Ред. 55: громкость музыки (GBS), доля 0…1.</summary>
        public static float MusicVolume
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(MusicPrefsKey, DefaultMusicVolume)); }
            set
            {
                float v = Mathf.Clamp01(value);
                if (Mathf.Approximately(PlayerPrefs.GetFloat(MusicPrefsKey, DefaultMusicVolume), v)) return;

                PlayerPrefs.SetFloat(MusicPrefsKey, v);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Ред. 55: громкость звуков (всё, кроме музыки), доля 0…1.</summary>
        public static float SfxVolume
        {
            get { return Mathf.Clamp01(PlayerPrefs.GetFloat(SfxPrefsKey, DefaultSfxVolume)); }
            set
            {
                float v = Mathf.Clamp01(value);
                if (Mathf.Approximately(PlayerPrefs.GetFloat(SfxPrefsKey, DefaultSfxVolume), v)) return;

                PlayerPrefs.SetFloat(SfxPrefsKey, v);
                PlayerPrefs.Save();
            }
        }
    }
}
