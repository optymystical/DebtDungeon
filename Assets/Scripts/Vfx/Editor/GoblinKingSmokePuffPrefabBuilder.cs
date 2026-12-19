using System.IO;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.Vfx.EditorTools
{
    /// <summary>
    /// Menu: Debt Dungeon > Build Goblin King Smoke Puff Prefabs
    /// Sets pixel-art import settings on the textures and builds, in Assets/Prefabs/Vfx:
    ///   GoblinKingSmokePuff       64x64 puff sized for the King
    ///   GoblinKingSmokePuffSmall  32x32 puff for footsteps, dashes, spawned goblins
    /// Safe to run again: it rebuilds the prefabs.
    /// </summary>
    public static class GoblinKingSmokePuffPrefabBuilder
    {
        const string Art = "Assets/Art/Vfx/GoblinKing/SmokePuff";
        const string PrefabFolder = "Assets/Prefabs/Vfx";
        const int PixelsPerUnit = 32;

        // Change these to match your project's sorting setup.
        const string WantedSortingLayer = "Default";
        const int SortingOrder = 6; // above units, so the smoke can hide them

        [MenuItem("Debt Dungeon/Build Goblin King Smoke Puff Prefabs")]
        public static void BuildAll()
        {
            EnsureFolder(PrefabFolder);
            int built = 0;
            if (BuildPuff("GoblinKingSmokePuff", Art + "/Big", "goblin_king_smoke_puff", 8, 12f, 3)) built++;
            if (BuildPuff("GoblinKingSmokePuffSmall", Art + "/Small", "goblin_king_smoke_puff_small", 6, 12f, 2)) built++;
            AssetDatabase.SaveAssets();
            Debug.Log("Goblin King smoke puff: built " + built + " of 2 prefabs in " + PrefabFolder + ".");
        }

        static bool BuildPuff(string prefabName, string folder, string prefix, int count, float fps, int coverFrame)
        {
            var frames = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                frames[i] = ImportSprite(folder + "/" + prefix + "_" + i.ToString("00") + ".png");
                if (frames[i] == null) return false;
            }

            var root = new GameObject(prefabName);

            var sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = frames[0];
            sr.sortingLayerName = ResolveSortingLayer();
            sr.sortingOrder = SortingOrder;

            var anim = root.AddComponent<SpriteFrameAnimator>();
            anim.frames = frames;
            anim.framesPerSecond = fps;
            anim.loop = false;
            anim.playOnEnable = true;
            anim.whenFinished = SpriteFrameAnimator.FinishAction.Destroy;

            var puff = root.AddComponent<GoblinKingSmokePuffVfx>();
            puff.coverFrame = coverFrame;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + prefabName + ".prefab");
            Object.DestroyImmediate(root);
            return prefab != null;
        }

        static Sprite ImportSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError("Goblin King smoke puff: no texture at " + path +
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
