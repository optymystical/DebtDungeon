using System.Collections.Generic;
using DebtDungeon.Core;
using DebtDungeon.FloorGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DebtDungeon.EditorTools
{
    /// <summary>
    /// Beta (Greg). Menu: Debt Dungeon > Floor Gen > Build Multi-Cell Chunk Shells.
    /// Builds the bare 2x1, 2x2 and L chunk prefabs for Neutral rooms and each faction's Minor rooms: copies a handmade
    /// chunk as the template (same Grid, tilemaps and sorting), paints the shell with ChunkShellPainter, makes a
    /// ChunkDefinition, checks it with ChunkDefinition.Validate and adds it to the ChunkLibrary.
    /// Interiors and markers are painted by hand afterwards, so a re-run only builds shells that don't exist yet and
    /// never overwrites a painted prefab. The MultiCell folders sit apart from Chris's Generated ones, which his
    /// generator clears and rebuilds.
    /// </summary>
    public static class MultiCellChunkBuilder
    {
        private const string LibraryPath = "Assets/_Project/Data/FloorGen/ChunkLibrary_Default.asset";
        private const string TemplateFolder = "Assets/_Project/Prefabs/FloorGen/Chunks/";
        private const string PrefabParent = "Assets/_Project/Prefabs/FloorGen/Chunks";
        private const string DataParent = "Assets/_Project/Data/Chunks";
        private const string FolderName = "MultiCell";
        private const string UndeadFloorTilePath = "Assets/_Project/Art/Tiles/Placeholder/spr_tile_floor_undead_placeholder.asset";

        private static readonly RoomFootprint[] Footprints = { RoomFootprint.Wide, RoomFootprint.Square, RoomFootprint.Corner };

        // One entry per room owner. Majors keep single chunks, so only Neutral and the factions' Minor rooms.
        private struct RoomOwner
        {
            public RoomOwner(string prefix, Faction faction, ChunkIntensity intensity, string template, bool useUndeadFloor)
            {
                Prefix = prefix;
                Faction = faction;
                Intensity = intensity;
                Template = template;
                UseUndeadFloor = useUndeadFloor;
            }

            public string Prefix { get; }
            public Faction Faction { get; }
            public ChunkIntensity Intensity { get; }
            public string Template { get; }
            public bool UseUndeadFloor { get; }
        }

        // Undead has no handmade chunks, so it borrows the goblin template and swaps in the undead floor tile (as Chris's generator does)
        private static readonly RoomOwner[] Owners =
        {
            new RoomOwner("Neutral", Faction.Neutral, ChunkIntensity.Neutral, "Chunk_Neutral_01", false),
            new RoomOwner("GoblinMinor", Faction.Goblin, ChunkIntensity.Minor, "Chunk_GoblinMinor_01", false),
            new RoomOwner("SpiderMinor", Faction.Spider, ChunkIntensity.Minor, "Chunk_SpiderMinor_01", false),
            new RoomOwner("UndeadMinor", Faction.Undead, ChunkIntensity.Minor, "Chunk_GoblinMinor_01", true),
        };

        [MenuItem("Debt Dungeon/Floor Gen/Build Multi-Cell Chunk Shells")]
        public static void Build()
        {
            ChunkLibrary library = AssetDatabase.LoadAssetAtPath<ChunkLibrary>(LibraryPath);
            if (library == null)
            {
                Debug.LogError("Multi-cell builder: no ChunkLibrary at " + LibraryPath);
                return;
            }

            string prefabFolder = EnsureFolder(PrefabParent);
            string dataFolder = EnsureFolder(DataParent);
            TileBase undeadFloor = AssetDatabase.LoadAssetAtPath<TileBase>(UndeadFloorTilePath);

            List<ChunkDefinition> built = new List<ChunkDefinition>();
            int skipped = 0;
            foreach (RoomOwner owner in Owners)
            {
                string templatePath = TemplateFolder + owner.Template + ".prefab";
                ChunkLayout template = LoadLayout(templatePath);
                if (template == null)
                {
                    Debug.LogError("Multi-cell builder: template " + templatePath + " is missing or has no ChunkLayout.");
                    continue;
                }

                TileBase floorTile = owner.UseUndeadFloor && undeadFloor != null ? undeadFloor : MostCommonTile(template.Floor);
                TileBase wallTile = MostCommonTile(template.Walls);

                foreach (RoomFootprint footprint in Footprints)
                {
                    string name = "Chunk_" + owner.Prefix + "_" + footprint;
                    string prefabPath = prefabFolder + "/" + name + ".prefab";
                    string dataPath = dataFolder + "/" + name + ".asset";

                    if (AssetDatabase.LoadAssetAtPath<ChunkDefinition>(dataPath) != null)
                    {
                        skipped++; // already built, and maybe painted: never overwrite
                        continue;
                    }

                    ChunkLayout layout = BuildShell(templatePath, prefabPath, name, footprint, floorTile, wallTile);
                    ChunkDefinition definition = CreateDefinition(dataPath, owner, footprint, layout);

                    List<string> problems = definition.Validate();
                    if (problems.Count > 0)
                    {
                        Debug.LogError("Multi-cell builder: " + name + " failed the chunk rules: " + string.Join(" | ", problems));
                        AssetDatabase.DeleteAsset(dataPath);
                        AssetDatabase.DeleteAsset(prefabPath);
                        continue;
                    }

                    built.Add(definition);
                }
            }

            AddToLibrary(library, built);
            AssetDatabase.SaveAssets();
            Debug.Log("Multi-cell builder: built " + built.Count + " shells, skipped " + skipped + " that already exist.");
        }

        private static ChunkLayout BuildShell(string templatePath, string prefabPath, string name, RoomFootprint footprint,
            TileBase floorTile, TileBase wallTile)
        {
            // LoadPrefabContents opens a private copy of the template, so the handmade prefab is never touched
            GameObject root = PrefabUtility.LoadPrefabContents(templatePath);
            try
            {
                root.name = name;
                ChunkLayout layout = root.GetComponent<ChunkLayout>();
                layout.Floor.ClearAllTiles();
                layout.Walls.ClearAllTiles();
                if (layout.Markers != null)
                {
                    layout.Markers.ClearAllTiles();
                }

                ChunkShellPainter.Paint(layout.Floor, layout.Walls, footprint, floorTile, wallTile);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return LoadLayout(prefabPath);
        }

        private static ChunkDefinition CreateDefinition(string path, RoomOwner owner, RoomFootprint footprint, ChunkLayout layout)
        {
            ChunkDefinition definition = ScriptableObject.CreateInstance<ChunkDefinition>();

            // The fields are private, so set them the way the Inspector does: through a SerializedObject
            SerializedObject so = new SerializedObject(definition);
            so.FindProperty("_owner").intValue = (int)owner.Faction;
            so.FindProperty("_intensity").intValue = (int)owner.Intensity;
            so.FindProperty("_isSpawnChunk").boolValue = false;
            so.FindProperty("_openings").intValue = -1; // "Everything"; multi-cell chunks keep every outer door open
            so.FindProperty("_footprint").intValue = (int)footprint;
            so.FindProperty("_layout").objectReferenceValue = layout;
            so.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.CreateAsset(definition, path);
            return definition;
        }

        // Appends new chunks to the library's list, skipping any it already has
        private static void AddToLibrary(ChunkLibrary library, List<ChunkDefinition> chunks)
        {
            SerializedObject librarySo = new SerializedObject(library);
            SerializedProperty list = librarySo.FindProperty("_chunks");
            foreach (ChunkDefinition chunk in chunks)
            {
                if (library.Contains(chunk))
                {
                    continue;
                }

                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = chunk;
            }

            librarySo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(library);
        }

        // Makes parent/MultiCell if it's missing (never clears it). Returns its path.
        private static string EnsureFolder(string parent)
        {
            string folder = parent + "/" + FolderName;
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder(parent, FolderName);
            }

            return folder;
        }

        private static ChunkLayout LoadLayout(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            return prefab != null ? prefab.GetComponent<ChunkLayout>() : null;
        }

        // The tile used most on a tilemap: its floor or wall tile. Same approach as Chris's generator.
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

                int count;
                counts.TryGetValue(tile, out count);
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
