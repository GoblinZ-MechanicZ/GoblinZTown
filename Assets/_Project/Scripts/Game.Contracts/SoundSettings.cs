using UnityEngine;

namespace Game.Contracts
{
    /// <summary>
    /// Общая громкость звука (ред. 36). Меняется в меню «Настройки», хранится в PlayerPrefs —
    /// одна и та же запись для сцены меню и для партии. Читается SoundRuntime на каждом звуке,
    /// поэтому работает и без перезапуска сцены.
    /// </summary>
    public static class SoundSettings
    {
        public const string PrefsKey = "GorodTD.SoundVolume";
        public const float DefaultVolume = 0.8f;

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
    }
}
