using System.Collections.Generic;
using System.Linq;
using System.Text;
using DebtDungeon.Core;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.EditorTools
{
    /// <summary>
    /// Art pass (Dec 5): one menu item that puts the top-down art on every prefab that has some.
    /// Debt Dungeon > Art Pass > Apply Top-Down Art. Safe to run again: it updates what's there instead of adding twice.
    ///
    /// For each prefab in the table below it:
    /// 1. finds the renderer other scripts already tint and flash (the "source"),
    /// 2. adds a child "TopDownArt" SpriteRenderer (the "visual") that rotates and animates,
    /// 3. adds or updates a SpriteRig2D (Core v1.15) and fills its frames from the sprite sheet,
    /// 4. applies a few per-prefab tweaks (boss health bar height, spike-trap colours, the mimic's disguise).
    /// Frames are found by name: a sheet "spr_enemy_goblin_grunt" holds spr_enemy_goblin_grunt_walk_0, _walk_1, ...
    /// Everything it changes or can't find is written to the Console.
    /// </summary>
    public static class ArtPassApplier
    {
        private const string ArtRoot = "Assets/_Project/Art/TopDown/";
        private const string VisualName = "TopDownArt";

        private enum Kind { Unit, Player, Structure }

        private class Entry
        {
            public string Prefab;     // path under Assets/_Project/Prefabs/
            public string Sheet;      // path under Art/TopDown/, without .png
            public Kind Kind;
            public string SourceChild; // name of the child holding the source renderer; null = the root's
            public bool Boss;
        }

        private static readonly Entry[] Entries =
        {
            Unit("AI/GoblinGrunt", "Enemies/spr_enemy_goblin_grunt"),
            Unit("AI/GoblinSlinger", "Enemies/spr_enemy_goblin_slinger"),
            Unit("AI/OrcBrute", "Enemies/spr_enemy_goblin_orcbrute"),
            Boss("AI/GoblinKing", "Enemies/spr_enemy_goblin_king"),
            Unit("AI/SpiderSkitterling", "Enemies/spr_enemy_spider_skitterling"),
            Unit("AI/SpiderWebWeaver", "Enemies/spr_enemy_spider_webweaver"),
            Unit("AI/SpiderBroodguard", "Enemies/spr_enemy_spider_broodguard"),
            Boss("AI/SpiderQueen", "Enemies/spr_enemy_spider_queen"),
            Unit("AI/UndeadRisen", "Enemies/spr_enemy_undead_risen"),
            Unit("AI/UndeadBoneHead", "Enemies/spr_enemy_undead_bonehead"),
            Unit("AI/UndeadBloater", "Enemies/spr_enemy_undead_bloater"),
            Boss("AI/UndeadKing", "Enemies/spr_enemy_undead_king"),
            Unit("AI/ChestMimic", "Enemies/spr_enemy_mimic"),
            new Entry { Prefab = "Player/Player", Sheet = "Characters/spr_char_player_martial", Kind = Kind.Player },

            Structure("AI/GoblinSpawner", "Props/spr_prop_goblin_hut"),
            Structure("AI/SpiderSpawner", "Props/spr_prop_spider_nest"),
            Structure("AI/UndeadSpawner", "Props/spr_prop_undead_crypt"),
            Structure("AI/BroodSac", "Props/spr_prop_brood_sac"),
            Structure("AI/BonePile", "Props/spr_prop_bone_pile"),
            Structure("AI/GoldDrop", "Props/spr_prop_gold_coin"),
            Structure("AI/FloorCoinBait", "Props/spr_prop_gold_coin"),
            Structure("AI/SlowWebTile", "Props/spr_prop_web_trap"),
            Structure("AI/AcidPuddle", "FX/spr_fx_acid_puddle"),
            Structure("AI/RockProjectile", "FX/spr_fx_rock", "Visual"),
            Structure("AI/WebProjectile", "FX/spr_fx_web_glob", "Visual"),
            Structure("AI/FlyingSkullProjectile", "FX/spr_fx_flying_skull", "Visual"),
            Structure("AI/SpinningCoinProjectile", "Props/spr_prop_gold_coin", "Visual"),
            Structure("FloorGen/Chest", "Props/spr_prop_chest", "Sprite"),
            Structure("FloorGen/SpikeTrap", "Props/spr_prop_spike_trap", "Sprite"),
            Structure("FloorGen/WebTrap", "Props/spr_prop_web_trap", "Sprite"),
            Structure("FloorGen/TutorialSign", "Props/spr_prop_tutorial_sign", "Post"),
            Structure("Game/Exit", "Props/spr_prop_exit"),
            Structure("Game/Station", "Props/spr_prop_station"),
        };

        private static Entry Unit(string prefab, string sheet) => new Entry { Prefab = prefab, Sheet = sheet, Kind = Kind.Unit };
        private static Entry Boss(string prefab, string sheet) => new Entry { Prefab = prefab, Sheet = sheet, Kind = Kind.Unit, Boss = true };
        private static Entry Structure(string prefab, string sheet, string sourceChild = null) =>
            new Entry { Prefab = prefab, Sheet = sheet, Kind = Kind.Structure, SourceChild = sourceChild };

        [MenuItem("Debt Dungeon/Art Pass/Apply Top-Down Art")]
        public static void Apply()
        {
            var log = new StringBuilder("Art pass: applying top-down art\n");
            int done = 0;

            foreach (Entry entry in Entries)
            {
                if (ApplyTo(entry, log))
                {
                    done++;
                }
            }

            AssetDatabase.SaveAssets();
            log.Insert(0, $"[{done}/{Entries.Length} prefabs updated] ");
            Debug.Log(log.ToString());
        }

        private static bool ApplyTo(Entry entry, StringBuilder log)
        {
            string prefabPath = "Assets/_Project/Prefabs/" + entry.Prefab + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                log.AppendLine($"  SKIPPED {entry.Prefab}: prefab not found at {prefabPath}");
                return false;
            }

            SpriteFrameSet frames = LoadFrames(entry.Sheet, log);
            if (frames == null)
            {
                return false;
            }

            // LoadPrefabContents opens the prefab in an isolated scene; SaveAsPrefabAsset writes it back.
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                SpriteRenderer source = FindSource(root, entry.SourceChild);
                if (source == null)
                {
                    log.AppendLine($"  SKIPPED {entry.Prefab}: no SpriteRenderer found" +
                                   (entry.SourceChild != null ? $" on child '{entry.SourceChild}'" : ""));
                    return false;
                }

                SpriteRenderer visual = GetOrCreateVisual(root, source);
                // Not "??": in the Editor, GetComponent returns a fake-null object for a missing component.
                SpriteRig2D rig = root.GetComponent<SpriteRig2D>();
                if (rig == null)
                {
                    rig = root.AddComponent<SpriteRig2D>();
                }

                ConfigureRig(rig, entry, source, visual, frames, log);

                // The source keeps a sprite so its bounds are right; the first idle frame is the natural choice.
                source.sprite = frames.Idle[0];
                visual.sprite = frames.Idle[0];

                ApplyTweaks(root, entry, log);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                log.AppendLine($"  ok {entry.Prefab} <- {entry.Sheet} ({Count(frames)} frames)");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Sprites in a sheet are named <sheet>_<state>_<n>. They're grouped by state and sorted by n.
        private static SpriteFrameSet LoadFrames(string sheet, StringBuilder log)
        {
            string path = ArtRoot + sheet + ".png";
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
            if (sprites.Length == 0)
            {
                log.AppendLine($"  MISSING sheet {path} (no sprites). Was it imported?");
                return null;
            }

            string baseName = System.IO.Path.GetFileNameWithoutExtension(path);
            var set = new SpriteFrameSet
            {
                Idle = Pick(sprites, baseName, "idle"),
                Walk = Pick(sprites, baseName, "walk"),
                Windup = Pick(sprites, baseName, "windup"),
                Attack = Pick(sprites, baseName, "attack"),
                Hurt = Pick(sprites, baseName, "hurt"),
            };

            if (set.Idle.Length == 0)
            {
                log.AppendLine($"  MISSING idle frames in {path}");
                return null;
            }

            return set;
        }

        private static Sprite[] Pick(Sprite[] sprites, string baseName, string state)
        {
            string prefix = baseName + "_" + state + "_";
            return sprites
                .Where(s => s.name.StartsWith(prefix))
                .OrderBy(s => int.TryParse(s.name.Substring(prefix.Length), out int n) ? n : 0)
                .ToArray();
        }

        private static SpriteRenderer FindSource(GameObject root, string childName)
        {
            if (string.IsNullOrEmpty(childName))
            {
                return root.GetComponent<SpriteRenderer>();
            }

            Transform child = root.transform.Find(childName);
            return child != null ? child.GetComponent<SpriteRenderer>() : null;
        }

        // A child under the root, so it can rotate without turning colliders. Placeholder prefabs that were shrunk
        // (coins at 0.3) are counter-scaled, so the art always shows at its drawn size: 32 px = 1 tile.
        private static SpriteRenderer GetOrCreateVisual(GameObject root, SpriteRenderer source)
        {
            Transform existing = root.transform.Find(VisualName);
            GameObject go = existing != null ? existing.gameObject : new GameObject(VisualName);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            Vector3 s = root.transform.localScale;
            go.transform.localScale = new Vector3(s.x < 1f ? 1f / s.x : 1f, s.y < 1f ? 1f / s.y : 1f, 1f);
            go.layer = root.layer;

            SpriteRenderer visual = go.GetComponent<SpriteRenderer>();
            if (visual == null)
            {
                visual = go.AddComponent<SpriteRenderer>();
            }

            visual.sortingLayerID = source.sortingLayerID;
            visual.sortingOrder = source.sortingOrder;
            visual.sharedMaterial = source.sharedMaterial;
            visual.color = source.color;
            return visual;
        }

        private static void ConfigureRig(SpriteRig2D rig, Entry entry, SpriteRenderer source, SpriteRenderer visual,
            SpriteFrameSet frames, StringBuilder log)
        {
            var so = new SerializedObject(rig);
            so.FindProperty("_source").objectReferenceValue = source;
            so.FindProperty("_visual").objectReferenceValue = visual;
            WriteFrames(so.FindProperty("_frames"), frames);

            bool rotates = entry.Kind != Kind.Structure;
            so.FindProperty("_rotate").boolValue = rotates;
            so.FindProperty("_faceMovement").boolValue = entry.Kind == Kind.Unit;
            so.FindProperty("_idleFps").floatValue = entry.Kind == Kind.Structure ? 5f : 3f;

            SerializedProperty archetypes = so.FindProperty("_archetypeFrames");
            if (entry.Kind == Kind.Player)
            {
                SpriteFrameSet magic = LoadFrames("Characters/spr_char_player_magic", log);
                archetypes.arraySize = magic != null ? 2 : 1;
                SetArchetype(archetypes.GetArrayElementAtIndex(0), Archetype.Martial, frames);
                if (magic != null)
                {
                    SetArchetype(archetypes.GetArrayElementAtIndex(1), Archetype.Magic, magic);
                }
            }
            else
            {
                archetypes.arraySize = 0;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArchetype(SerializedProperty element, Archetype archetype, SpriteFrameSet frames)
        {
            element.FindPropertyRelative("Archetype").intValue = (int)archetype; // the enum's value, not its menu index
            WriteFrames(element.FindPropertyRelative("Frames"), frames);
        }

        private static void WriteFrames(SerializedProperty set, SpriteFrameSet frames)
        {
            WriteArray(set.FindPropertyRelative("Idle"), frames.Idle);
            WriteArray(set.FindPropertyRelative("Walk"), frames.Walk);
            WriteArray(set.FindPropertyRelative("Windup"), frames.Windup);
            WriteArray(set.FindPropertyRelative("Attack"), frames.Attack);
            WriteArray(set.FindPropertyRelative("Hurt"), frames.Hurt);
        }

        private static void WriteArray(SerializedProperty array, Sprite[] sprites)
        {
            array.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            }
        }

        // Per-prefab touches. Fields are set by name through SerializedObject, so this tool doesn't need references
        // to the AI, FloorGen or Game assemblies (EditorTools only references Core).
        private static void ApplyTweaks(GameObject root, Entry entry, StringBuilder log)
        {
            if (entry.Boss)
            {
                // Bosses are 48 px (1.5 tiles) tall: lift the health bar clear of the art.
                SetVector2(root.GetComponent("WorldHealthBar"), "_offset", new Vector2(0f, 1.05f), log, entry);
            }

            if (entry.Prefab == "FloorGen/SpikeTrap")
            {
                // The art shows the state now; keep the red warning blink, drop the grey tints.
                SetColor(root.GetComponent("SpikeTrap"), "_readyColor", Color.white, log, entry);
                SetColor(root.GetComponent("SpikeTrap"), "_cooldownColor", new Color(0.85f, 0.85f, 0.85f), log, entry);
            }

            if (entry.Prefab == "FloorGen/Chest")
            {
                SetColor(root.GetComponent("Chest"), "_openedColor", Color.white, log, entry);
            }

            if (entry.Prefab == "AI/ChestMimic")
            {
                Sprite chest = LoadFrames("Props/spr_prop_chest", log)?.Idle[0];
                SetObject(root.GetComponent("MimicAmbush2D"), "_closedChestSprite", chest, log, entry);
            }
        }

        private static void SetVector2(Component c, string field, Vector2 value, StringBuilder log, Entry entry)
        {
            SerializedProperty p = Find(c, field, log, entry, out SerializedObject so);
            if (p != null)
            {
                p.vector2Value = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetColor(Component c, string field, Color value, StringBuilder log, Entry entry)
        {
            SerializedProperty p = Find(c, field, log, entry, out SerializedObject so);
            if (p != null)
            {
                p.colorValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetObject(Component c, string field, Object value, StringBuilder log, Entry entry)
        {
            SerializedProperty p = Find(c, field, log, entry, out SerializedObject so);
            if (p != null)
            {
                p.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static SerializedProperty Find(Component c, string field, StringBuilder log, Entry entry, out SerializedObject so)
        {
            so = null;
            if (c == null)
            {
                log.AppendLine($"  note {entry.Prefab}: component for '{field}' not found, tweak skipped");
                return null;
            }

            so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(field);
            if (p == null)
            {
                log.AppendLine($"  note {entry.Prefab}: field '{field}' not found, tweak skipped");
            }

            return p;
        }

        private static int Count(SpriteFrameSet f)
        {
            return f.Idle.Length + f.Walk.Length + f.Windup.Length + f.Attack.Length + f.Hurt.Length;
        }
    }
}
