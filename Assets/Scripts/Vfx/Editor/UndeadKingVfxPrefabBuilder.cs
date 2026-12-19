using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.Vfx.EditorTools
{
    /// <summary>
    /// Menu: Debt Dungeon > Build Undead King VFX Prefabs
    /// Sets pixel-art import settings on the textures and builds these prefabs in Assets/Prefabs/Vfx:
    ///   UndeadKingChannel          channel loop + summon pulse (parent it to the King)
    ///   UndeadRaiseBurst           one-shot burst for each raised undead
    ///   UndeadKingEruption         fire eruption (telegraph, blast, scorch)
    ///   UndeadKingEruptionSoulfire green recolor of the eruption
    /// Safe to run again: it rebuilds the prefabs.
    /// </summary>
    public static class UndeadKingVfxPrefabBuilder
    {
        const string Art = "Assets/Art/Vfx/UndeadKing";
        const string PrefabFolder = "Assets/Prefabs/Vfx";
        const int PixelsPerUnit = 32;

        // Change these to match your project's sorting setup.
        const string WantedSortingLayer = "Default";
        const int GroundOrder = -5;      // flat on the floor: scorch, telegraph, rune circle
        const int AboveGroundOrder = -4; // telegraph sits just over the scorch
        const int OverUnitsOrder = 5;    // blasts, aura, pulse, raise burst

        [MenuItem("Debt Dungeon/Build Undead King VFX Prefabs")]
        public static void BuildAll()
        {
            EnsureFolder(PrefabFolder);
            int built = 0;
            if (BuildChannel()) built++;
            if (BuildRaiseBurst()) built++;
            if (BuildEruption("UndeadKingEruption", Art + "/Eruption", "undead_king_eruption")) built++;
            if (BuildEruption("UndeadKingEruptionSoulfire", Art + "/EruptionSoulfire", "undead_king_eruption_soulfire",
                              Art + "/Eruption/Scorch")) built++;
            AssetDatabase.SaveAssets();
            Debug.Log("Undead King VFX: built " + built + " of 4 prefabs in " + PrefabFolder + ".");
        }

        // ------------------------------------------------------------------ prefabs

        static bool BuildChannel()
        {
            var ground = LoadFrames(Art + "/Channel/Ground", "king_channel_ground", 8);
            var aura = LoadFrames(Art + "/Channel/Aura", "king_channel_aura", 8);
            var pulse = LoadFrames(Art + "/Channel/Pulse", "king_summon_pulse", 6);
            if (ground == null || aura == null || pulse == null) return false;

            var root = new GameObject("UndeadKingChannel");
            var vfx = root.AddComponent<UndeadKingChannelVfx>();
            vfx.ground = AddLayer(root, "Ground", ground, 10f, true, false, GroundOrder);
            vfx.aura = AddLayer(root, "Aura", aura, 10f, true, false, OverUnitsOrder);
            vfx.pulse = AddLayer(root, "Pulse", pulse, 12f, false, false, OverUnitsOrder + 1);
            return SavePrefab(root, "UndeadKingChannel");
        }

        static bool BuildRaiseBurst()
        {
            var frames = LoadFrames(Art + "/Raise", "undead_raise_burst", 8);
            if (frames == null) return false;

            var root = new GameObject("UndeadRaiseBurst");
            var sr = root.AddComponent<SpriteRenderer>();
            ConfigureRenderer(sr, frames[0], OverUnitsOrder);
            var anim = root.AddComponent<SpriteFrameAnimator>();
            anim.frames = frames;
            anim.framesPerSecond = 12f;
            anim.loop = false;
            anim.playOnEnable = true;
            anim.whenFinished = SpriteFrameAnimator.FinishAction.Destroy;
            return SavePrefab(root, "UndeadRaiseBurst");
        }

        static bool BuildEruption(string prefabName, string folder, string prefix, string scorchFolder = null)
        {
            var telegraph = LoadFrames(folder + "/Telegraph", prefix + "_telegraph", 6);
            var blast = LoadFrames(folder + "/Blast", prefix + "_blast", 10);
            var scorch = new List<Sprite>();
            string sf = scorchFolder ?? folder + "/Scorch";
            foreach (var n in new[] { "a", "b" })
            {
                var s = ImportSprite(sf + "/undead_king_eruption_scorch_" + n + ".png");
                if (s == null) return false;
                scorch.Add(s);
            }
            if (telegraph == null || blast == null) return false;

            var root = new GameObject(prefabName);
            var vfx = root.AddComponent<UndeadKingEruptionVfx>();

            var scorchGo = new GameObject("Scorch");
            scorchGo.transform.SetParent(root.transform, false);
            var scorchSr = scorchGo.AddComponent<SpriteRenderer>();
            ConfigureRenderer(scorchSr, scorch[0], GroundOrder);

            vfx.telegraph = AddLayer(root, "Telegraph", telegraph, 10f, true, false, AboveGroundOrder);
            vfx.blast = AddLayer(root, "Blast", blast, 12f, false, false, OverUnitsOrder);
            vfx.scorch = scorchSr;
            vfx.scorchVariants = scorch.ToArray();
            return SavePrefab(root, prefabName);
        }

        // ------------------------------------------------------------------ helpers

        static SpriteFrameAnimator AddLayer(GameObject root, string name, Sprite[] frames, float fps,
                                            bool loop, bool playOnEnable, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            ConfigureRenderer(sr, frames[0], order);
            sr.enabled = false; // the parent script (or the animator) turns it on

            var anim = go.AddComponent<SpriteFrameAnimator>();
            anim.frames = frames;
            anim.framesPerSecond = fps;
            anim.loop = loop;
            anim.playOnEnable = playOnEnable;
            anim.whenFinished = SpriteFrameAnimator.FinishAction.Hide;
            return anim;
        }

        static void ConfigureRenderer(SpriteRenderer sr, Sprite sprite, int order)
        {
            sr.sprite = sprite;
            sr.sortingLayerName = ResolveSortingLayer();
            sr.sortingOrder = order;
        }

        static bool SavePrefab(GameObject root, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab != null;
        }

        static Sprite[] LoadFrames(string folder, string prefix, int count)
        {
            var list = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                list[i] = ImportSprite(folder + "/" + prefix + "_" + i.ToString("00") + ".png");
                if (list[i] == null) return null;
            }
            return list;
        }

        static Sprite ImportSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError("Undead King VFX: no texture at " + path +
                               ". Copy the Assets/Art folder from the zip into your project first.");
                return null;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static string ResolveSortingLayer()
        {
            foreach (var l in SortingLayer.layers)
                if (l.name == WantedSortingLayer) return WantedSortingLayer;
            return "Default";
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
