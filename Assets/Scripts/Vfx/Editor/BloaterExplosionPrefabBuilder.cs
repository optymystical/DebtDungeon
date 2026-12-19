using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DebtDungeon.Vfx.EditorTools
{
    /// <summary>
    /// Menu: Debt Dungeon > Build Bloater Explosion Prefab
    /// Sets the correct pixel-art import settings on the explosion textures and builds
    /// Assets/Prefabs/Vfx/BloaterExplosion.prefab. Safe to run again: it rebuilds the prefab.
    /// </summary>
    public static class BloaterExplosionPrefabBuilder
    {
        const string ArtFolder = "Assets/Art/Vfx/Bloater";
        const string FramesFolder = ArtFolder + "/Frames";
        const string PrefabFolder = "Assets/Prefabs/Vfx";
        const string PrefabPath = PrefabFolder + "/BloaterExplosion.prefab";

        const int FrameCount = 10;
        const int PixelsPerUnit = 32;

        // Change these to match your project's sorting setup.
        const string WantedSortingLayer = "Default";
        const int SplatSortingOrder = -5;   // flat on the floor
        const int BurstSortingOrder = 5;    // above units

        [MenuItem("Debt Dungeon/Build Bloater Explosion Prefab")]
        public static void Build()
        {
            var frames = new List<Sprite>();
            for (int i = 0; i < FrameCount; i++)
                frames.Add(ImportSprite(FramesFolder + "/bloater_explosion_" + i.ToString("00") + ".png"));

            var splats = new List<Sprite>
            {
                ImportSprite(ArtFolder + "/bloater_splat_a.png"),
                ImportSprite(ArtFolder + "/bloater_splat_b.png"),
            };

            foreach (var s in frames) if (s == null) return;
            foreach (var s in splats) if (s == null) return;

            EnsureFolder(PrefabFolder);
            string layer = ResolveSortingLayer();

            var root = new GameObject("BloaterExplosion");
            var vfx = root.AddComponent<BloaterExplosionVfx>();

            var splatGo = new GameObject("Splat");
            splatGo.transform.SetParent(root.transform, false);
            var splatSr = splatGo.AddComponent<SpriteRenderer>();
            splatSr.sprite = splats[0];
            splatSr.sortingLayerName = layer;
            splatSr.sortingOrder = SplatSortingOrder;

            var burstGo = new GameObject("Burst");
            burstGo.transform.SetParent(root.transform, false);
            var burstSr = burstGo.AddComponent<SpriteRenderer>();
            burstSr.sprite = frames[0];
            burstSr.sortingLayerName = layer;
            burstSr.sortingOrder = BurstSortingOrder;

            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;

            vfx.burst = burstSr;
            vfx.burstFrames = frames.ToArray();
            vfx.splat = splatSr;
            vfx.splatVariants = splats.ToArray();
            vfx.audioSource = audio;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();

            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log("Built " + PrefabPath + " (" + frames.Count + " burst frames, " + splats.Count + " splats).");
        }

        static Sprite ImportSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError("Bloater explosion: no texture at " + path +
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
