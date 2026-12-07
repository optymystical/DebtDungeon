using System.Collections.Generic;
using DebtDungeon.Core;
using DebtDungeon.FloorGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.EditorTools
{
    /// <summary>
    /// QoL pass (Chris/Claude, Dec 6). Menu: Debt Dungeon > Floor Gen > Generate Chunk Variants.
    ///
    /// Builds the generated chunks: 24 Neutral, then 12 Minor and 6 Major for each of Goblin, Spider and Undead
    /// (78 in all). ChunkVariantDesigner draws each layout; this tool copies one of Greg's handmade chunk prefabs
    /// as a template (same Grid, tilemaps, sorting and materials), repaints its Floor, Walls and Markers tilemaps,
    /// saves it as a new prefab, makes a ChunkDefinition for it, and runs Greg's own ChunkDefinition.Validate.
    /// Anything that fails validation is deleted and logged. Passing chunks are added to the ChunkLibrary.
    ///
    /// Safe to run again: it first removes every chunk under the Generated folders (files and library entries),
    /// and the seeds are fixed, so a re-run rebuilds exactly the same rooms. Greg's handmade chunks are untouched.
    /// </summary>
    public static class ChunkVariantGenerator
    {
        private const string LibraryPath = "Assets/_Project/Data/FloorGen/ChunkLibrary_Default.asset";
        private const string TemplateFolder = "Assets/_Project/Prefabs/FloorGen/Chunks/";
        private const string PrefabParent = "Assets/_Project/Prefabs/FloorGen/Chunks";
        private const string DataParent = "Assets/_Project/Data/Chunks";
        private const string GeneratedFolderName = "Generated";
        private const string UndeadFloorTilePath = "Assets/_Project/Art/Tiles/Placeholder/spr_tile_floor_undead_placeholder.asset";

        // One batch = one chunk type. Undead has no handmade chunks yet, so it borrows the goblin templates
        // and swaps in the undead floor tile.
        private struct Batch
        {
            public ChunkKind Kind;
            public ChunkTheme Theme;
            public Faction Owner;
            public ChunkIntensity Intensity;
            public int Count;
            public string Template;
            public string Prefix;
            public bool UseUndeadFloor;
        }

        private static readonly Batch[] Batches =
        {
            Make(ChunkKind.Neutral, ChunkTheme.Neutral, Faction.Neutral, ChunkIntensity.Neutral, 24, "Chunk_Neutral_01", "Neutral"),
            Make(ChunkKind.Minor, ChunkTheme.Goblin, Faction.Goblin, ChunkIntensity.Minor, 12, "Chunk_GoblinMinor_01", "GoblinMinor"),
            Make(ChunkKind.Major, ChunkTheme.Goblin, Faction.Goblin, ChunkIntensity.Major, 6, "Chunk_GoblinMajor_01", "GoblinMajor"),
            Make(ChunkKind.Minor, ChunkTheme.Spider, Faction.Spider, ChunkIntensity.Minor, 12, "Chunk_SpiderMinor_01", "SpiderMinor"),
            Make(ChunkKind.Major, ChunkTheme.Spider, Faction.Spider, ChunkIntensity.Major, 6, "Chunk_SpiderMajor_01", "SpiderMajor"),
            Make(ChunkKind.Minor, ChunkTheme.Undead, Faction.Undead, ChunkIntensity.Minor, 12, "Chunk_GoblinMinor_01", "UndeadMinor", true),
            Make(ChunkKind.Major, ChunkTheme.Undead, Faction.Undead, ChunkIntensity.Major, 6, "Chunk_GoblinMajor_01", "UndeadMajor", true),
        };

        private static Batch Make(ChunkKind kind, ChunkTheme theme, Faction owner, ChunkIntensity intensity, int count,
            string template, string prefix, bool undeadFloor = false)
        {
            return new Batch
            {
                Kind = kind, Theme = theme, Owner = owner, Intensity = intensity, Count = count,
                Template = template, Prefix = prefix, UseUndeadFloor = undeadFloor
            };
        }

        [MenuItem("Debt Dungeon/Floor Gen/Generate Chunk Variants")]
        public static void Generate()
        {
            ChunkLibrary library = AssetDatabase.LoadAssetAtPath<ChunkLibrary>(LibraryPath);
            if (library == null)
            {
                Debug.LogError("Chunk generator: no ChunkLibrary at " + LibraryPath);
                return;
            }

            SerializedObject librarySo = new SerializedObject(library);
            Dictionary<PlanMarker, TileBase> markerTiles = ReadMarkerTiles(librarySo);
            if (markerTiles == null)
            {
                return;
            }

            TileBase undeadFloor = AssetDatabase.LoadAssetAtPath<TileBase>(UndeadFloorTilePath);

            // Keep Greg's chunks; forget the old generated ones, then delete their files
            List<Object> keptChunks = ReadChunkList(librarySo, true);
            string prefabFolder = ResetFolder(PrefabParent);
            string dataFolder = ResetFolder(DataParent);

            List<Object> created = new List<Object>();
            int failed = 0;
            foreach (Batch batch in Batches)
            {
                string templatePath = TemplateFolder + batch.Template + ".prefab";
                ChunkLayout template = LoadLayout(templatePath);
                if (template == null)
                {
                    Debug.LogError("Chunk generator: template " + templatePath + " is missing or has no ChunkLayout.");
                    failed += batch.Count;
                    continue;
                }

                TileBase floorTile = batch.UseUndeadFloor && undeadFloor != null ? undeadFloor : MostCommonTile(template.Floor);
                TileBase wallTile = MostCommonTile(template.Walls);

                for (int i = 0; i < batch.Count; i++)
                {
                    ChunkPlan plan = ChunkVariantDesigner.Design(batch.Kind, batch.Theme, SeedFor(batch, i));
                    if (plan == null)
                    {
                        Debug.LogError("Chunk generator: couldn't design " + batch.Prefix + " #" + (i + 1));
                        failed++;
                        continue;
                    }

                    string name = "Chunk_" + batch.Prefix + "_G" + (i + 1).ToString("00");
                    string prefabPath = prefabFolder + "/" + name + ".prefab";
                    string dataPath = dataFolder + "/" + name + ".asset";

                    ChunkLayout layout = BuildPrefab(templatePath, prefabPath, name, plan, floorTile, wallTile, markerTiles);
                    ChunkDefinition definition = CreateDefinition(dataPath, batch, layout);

                    List<string> problems = definition.Validate();
                    if (problems.Count > 0)
                    {
                        Debug.LogError("Chunk generator: " + name + " failed Greg's chunk rules: " + string.Join(" | ", problems)
                                       + "\n" + ChunkVariantDesigner.Describe(plan));
                        AssetDatabase.DeleteAsset(dataPath);
                        AssetDatabase.DeleteAsset(prefabPath);
                        failed++;
                        continue;
                    }

                    created.Add(definition);
                }
            }

            keptChunks.AddRange(created);
            WriteChunkList(librarySo, keptChunks);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();

            // The library's own check: 4-way fallbacks per type and every marker's placement rules
            List<string> libraryProblems = library.Validate();
            foreach (string problem in libraryProblems)
            {
                Debug.LogError("Chunk library: " + problem);
            }

            Debug.Log("Chunk generator: added " + created.Count + " chunks (" + failed + " failed). The library now holds "
                      + keptChunks.Count + " chunks; library check found " + libraryProblems.Count + " problems.");
        }

        // Fixed seeds per type and index, so every run builds the same rooms
        private static int SeedFor(Batch batch, int index)
        {
            return 7919 * ((int)batch.Theme + 1) + 104729 * ((int)batch.Kind + 1) + index * 31;
        }

        private static ChunkLayout BuildPrefab(string templatePath, string prefabPath, string name, ChunkPlan plan,
            TileBase floorTile, TileBase wallTile, Dictionary<PlanMarker, TileBase> markerTiles)
        {
            // LoadPrefabContents opens a private copy of the template we can edit without touching Greg's prefab
            GameObject root = PrefabUtility.LoadPrefabContents(templatePath);
            try
            {
                root.name = name;
                ChunkLayout layout = root.GetComponent<ChunkLayout>();
                layout.Floor.ClearAllTiles();
                layout.Walls.ClearAllTiles();
                layout.Markers.ClearAllTiles();

                for (int x = 0; x < ChunkPlan.Size; x++)
                {
                    for (int y = 0; y < ChunkPlan.Size; y++)
                    {
                        Vector3Int cell = new Vector3Int(x, y, 0);
                        layout.Floor.SetTile(cell, floorTile); // floor under everything, like Greg's chunks
                        if (plan.Wall[x, y])
                        {
                            layout.Walls.SetTile(cell, wallTile);
                        }
                    }
                }

                foreach (KeyValuePair<(int x, int y), PlanMarker> marker in plan.Markers)
                {
                    layout.Markers.SetTile(new Vector3Int(marker.Key.x, marker.Key.y, 0), markerTiles[marker.Value]);
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return LoadLayout(prefabPath);
        }

        private static ChunkDefinition CreateDefinition(string path, Batch batch, ChunkLayout layout)
        {
            ChunkDefinition definition = ScriptableObject.CreateInstance<ChunkDefinition>();

            // Greg's fields are private, so set them the way the Inspector does: through a SerializedObject
            SerializedObject so = new SerializedObject(definition);
            so.FindProperty("_owner").intValue = (int)batch.Owner;
            so.FindProperty("_intensity").intValue = (int)batch.Intensity;
            so.FindProperty("_isSpawnChunk").boolValue = false;
            so.FindProperty("_openings").intValue = -1; // "Everything", same as Greg's chunks: all four doors
            so.FindProperty("_layout").objectReferenceValue = layout;
            so.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.CreateAsset(definition, path);
            return definition;
        }

        private static Dictionary<PlanMarker, TileBase> ReadMarkerTiles(SerializedObject librarySo)
        {
            Dictionary<PlanMarker, TileBase> tiles = new Dictionary<PlanMarker, TileBase>
            {
                { PlanMarker.Spawner, librarySo.FindProperty("_spawnerMarker").objectReferenceValue as TileBase },
                { PlanMarker.Chest, librarySo.FindProperty("_chestMarker").objectReferenceValue as TileBase },
                { PlanMarker.Enemy, librarySo.FindProperty("_enemyMarker").objectReferenceValue as TileBase },
                { PlanMarker.Water, librarySo.FindProperty("_waterMarker").objectReferenceValue as TileBase },
                { PlanMarker.SpikeTrap, librarySo.FindProperty("_spikeTrapMarker").objectReferenceValue as TileBase },
                { PlanMarker.WebTrap, librarySo.FindProperty("_webTrapMarker").objectReferenceValue as TileBase },
            };

            foreach (KeyValuePair<PlanMarker, TileBase> pair in tiles)
            {
                if (pair.Value == null)
                {
                    Debug.LogError("Chunk generator: the ChunkLibrary has no " + pair.Key + " marker tile assigned.");
                    return null;
                }
            }

            return tiles;
        }

        // The library's chunk list. With skipGenerated, drops entries from the Generated folders (and empty slots).
        private static List<Object> ReadChunkList(SerializedObject librarySo, bool skipGenerated)
        {
            List<Object> chunks = new List<Object>();
            SerializedProperty list = librarySo.FindProperty("_chunks");
            for (int i = 0; i < list.arraySize; i++)
            {
                Object chunk = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (chunk == null)
                {
                    continue;
                }

                string path = AssetDatabase.GetAssetPath(chunk);
                if (skipGenerated && path.Contains("/" + GeneratedFolderName + "/"))
                {
                    continue;
                }

                chunks.Add(chunk);
            }

            return chunks;
        }

        private static void WriteChunkList(SerializedObject librarySo, List<Object> chunks)
        {
            SerializedProperty list = librarySo.FindProperty("_chunks");
            list.arraySize = chunks.Count;
            for (int i = 0; i < chunks.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = chunks[i];
            }

            librarySo.ApplyModifiedPropertiesWithoutUndo();
        }

        // Deletes the Generated folder under parent (if any) and makes it again, empty. Returns its path.
        private static string ResetFolder(string parent)
        {
            string folder = parent + "/" + GeneratedFolderName;
            if (AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.DeleteAsset(folder);
            }

            AssetDatabase.CreateFolder(parent, GeneratedFolderName);
            return folder;
        }

        private static ChunkLayout LoadLayout(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            return prefab != null ? prefab.GetComponent<ChunkLayout>() : null;
        }

        // The tile used most on a tilemap (its floor or wall tile; markers and odd tiles are rarer)
        private static TileBase MostCommonTile(Tilemap tilemap)
        {
            Dictionary<TileBase, int> counts = new Dictionary<TileBase, int>();
            TileBase best = null;
            int bestCount = 0;

            foreach (Vector3Int cell in tilemap.cellBounds.allPositionsWithin)
            {
                TileBase tile = tilemap.GetTile(cell);
                if (tile == null)
                {
                    continue;
                }

                counts.TryGetValue(tile, out int count);
                counts[tile] = count + 1;
                if (count + 1 > bestCount)
                {
                    bestCount = count + 1;
                    best = tile;
                }
            }

            return best;
        }
    }
}
