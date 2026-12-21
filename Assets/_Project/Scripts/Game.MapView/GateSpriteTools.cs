#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Сборка анимаций врат из отдельных PNG.
    /// Имена: gate_left_00.png, gate_bottom_00.png, gate_right_00.png, gate_top_00.png.
    /// Сторону можно писать словом или цифрой: gate_0_00.png.
    /// </summary>
    public static class GateSpriteTools
    {
        private const string GatesFolder = "Assets/_Project/Sprites/Gates";
        private const string AssetName = "GateAnimations.asset";

        [MenuItem("GorodTD/Спрайты/Собрать анимации врат по папке")]
        public static void BuildGateAnimations()
        {
            if (!AssetDatabase.IsValidFolder(GatesFolder))
            {
                Debug.LogError("[Спрайты] Нет папки " + GatesFolder +
                               ". Ожидаются имена gate_left_00.png … gate_top_04.png.");
                return;
            }

            var builders = new Dictionary<int, SortedDictionary<int, Sprite>>();

            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { GatesFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                var t = file.Split('_');

                if (t.Length < 3 || t[0] != "gate") continue;

                int side = SideOf(t[1]);
                if (side < 0) continue;

                int frame;
                if (!int.TryParse(t[2], out frame)) continue;

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    Debug.LogWarning("[Спрайты] " + file + ": текстура не импортирована как Sprite.");
                    continue;
                }

                SortedDictionary<int, Sprite> map;
                if (!builders.TryGetValue(side, out map))
                {
                    map = new SortedDictionary<int, Sprite>();
                    builders[side] = map;
                }

                if (map.ContainsKey(frame)) frame = map.Count;
                map[frame] = sprite;
            }

            if (builders.Count == 0)
            {
                Debug.LogWarning("[Спрайты] В " + GatesFolder + " не найдено gate_<сторона>_<NN>.png. " +
                                 "Статичные gate_0_left.png без номера кадра пропускаются намеренно.");
                return;
            }

            string assetPath = GatesFolder + "/" + AssetName;
            var lib = AssetDatabase.LoadAssetAtPath<GateAnimationLibrary>(assetPath);

            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<GateAnimationLibrary>();
                AssetDatabase.CreateAsset(lib, assetPath);
            }

            lib.sets.Clear();
            int frames = 0;

            foreach (var pair in builders)
            {
                var arr = new Sprite[pair.Value.Count];
                int i = 0;
                foreach (var p in pair.Value) arr[i++] = p.Value;

                frames += arr.Length;
                lib.sets.Add(new GateAnimationSet { side = pair.Key, frames = arr });
            }

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var view = FindView();
            if (view != null)
            {
                Undo.RecordObject(view, "Анимации врат");
                view.gateAnimations = lib;
                EditorUtility.SetDirty(view);
            }
            else
            {
                Debug.LogWarning("[Спрайты] На сцене нет MapViewSystem — ассет собран, но не назначен.");
            }

            Debug.Log("[Спрайты] Врата: " + lib.sets.Count + " сторон из 4, кадров " + frames +
                      ". Файл: " + assetPath);
        }

        [MenuItem("GorodTD/Спрайты/Проверить анимации врат")]
        public static void CheckGateAnimations()
        {
            var view = FindView();
            var lib = view != null ? view.gateAnimations : null;

            if (lib == null)
            {
                Debug.LogWarning("[Спрайты] Анимации врат не назначены: работают статичные gateSprites.");
                return;
            }

            for (int side = 0; side < 4; side++)
            {
                var set = lib.Find(side);
                string name = SideName(side);

                if (set == null)
                    Debug.LogWarning("[Спрайты] Сторона " + name + ": кадров нет.");
                else
                    Debug.Log("[Спрайты] Сторона " + name + ": " + set.frames.Length + " кадров.");
            }
        }

        private static string SideName(int side)
        {
            switch (side)
            {
                case 0: return "лево (0)";
                case 1: return "низ (1)";
                case 2: return "право (2)";
                default: return "верх (3)";
            }
        }

        /// <summary>«left» или 0 — лево, «bottom» или 1 — низ, «right» или 2 — право, «top» или 3 — верх.</summary>
        private static int SideOf(string token)
        {
            int parsed;
            if (int.TryParse(token, out parsed)) return parsed >= 0 && parsed <= 3 ? parsed : -1;

            switch (token)
            {
                case "left": return 0;
                case "bottom": return 1;
                case "right": return 2;
                case "top": return 3;
                default: return -1;
            }
        }

        private static MapViewSystem FindView()
        {
#if UNITY_2022_2_OR_NEWER
            return UnityEngine.Object.FindFirstObjectByType<MapViewSystem>();
#else
            return UnityEngine.Object.FindObjectOfType<MapViewSystem>();
#endif
        }
    }
}
#endif
