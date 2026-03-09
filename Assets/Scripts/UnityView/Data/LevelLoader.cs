// LevelLoader.cs
// Single point of control for all entities in the game.
//
// SETUP (edit mode):
//   Configure Objects and Word Tiles arrays to define the level.
//
// RUNTIME (play mode):
//   Live Entities list refreshes each frame.
//   Use context menus to add, remove, or move entities.

using System;
using System.Collections.Generic;
using UnityEngine;
using BabaRGS.Core.State;

namespace BabaRGS.UnityView.Data
{
    [Serializable]
    public struct ObjectPlacement
    {
        public ObjectType Type;
        public Vector2Int Position;
    }

    [Serializable]
    public struct WordPlacement
    {
        public WordType Type;
        public Vector2Int Position;
    }

    [Serializable]
    public struct LiveEntity
    {
        [HideInInspector] public int Id;
        public string Info;
    }

    public sealed class LevelLoader : MonoBehaviour
    {
        [Header("Grid")]
        [SerializeField] private int width = 20;
        [SerializeField] private int height = 20;

        [Header("Objects (Baba, Flag, Rock, etc.)")]
        [SerializeField] private ObjectPlacement[] objects = new[]
        {
            new ObjectPlacement { Type = ObjectType.Baba, Position = new Vector2Int(1, 1) },
            new ObjectPlacement { Type = ObjectType.Flag, Position = new Vector2Int(6, 4) },
        };

        [Header("Word Tiles (nouns, verbs, properties)")]
        [SerializeField] private WordPlacement[] words = new[]
        {
            new WordPlacement { Type = WordType.Baba, Position = new Vector2Int(1, 4) },
            new WordPlacement { Type = WordType.Is,   Position = new Vector2Int(2, 4) },
            new WordPlacement { Type = WordType.You,  Position = new Vector2Int(3, 4) },
            new WordPlacement { Type = WordType.Flag,  Position = new Vector2Int(5, 1) },
            new WordPlacement { Type = WordType.Is,    Position = new Vector2Int(1, 2) },
            new WordPlacement { Type = WordType.Win,   Position = new Vector2Int(6, 2) },
        };

        // ---- Runtime ----

        [Header("— Live Entities (play mode, read-only) —")]
        [SerializeField] private List<LiveEntity> liveEntities = new();

        [Header("Runtime: Target Entity")]
        [Tooltip("Entity ID from the list above")]
        [SerializeField] private int targetId;
        [SerializeField] private int moveToX;
        [SerializeField] private int moveToY;

        [Header("Runtime: Add Entity")]
        [SerializeField] private EntityKind addKind = EntityKind.WordTile;
        [SerializeField] private ObjectType addObjectType = ObjectType.Baba;
        [SerializeField] private WordType addWordType = WordType.Is;
        [SerializeField] private int addX;
        [SerializeField] private int addY;

        private WorldState _runtimeState;

        // ---- Setup ----

        public WorldState BuildInitialState()
        {
            var grid = new GridConfig(width, height);
            var s = new WorldState(grid);

            for (int i = 0; i < objects.Length; i++)
            {
                var o = objects[i];
                s.AddEntity(Entity.MakeObject(s.AllocateId(), o.Type, ToCell(o.Position)));
            }

            for (int i = 0; i < words.Length; i++)
            {
                var w = words[i];
                s.AddEntity(Entity.MakeWord(s.AllocateId(), w.Type, ToCell(w.Position)));
            }

            _runtimeState = s;
            return s;
        }

        /// <summary>Called by GameBootstrap to keep runtime state reference current.</summary>
        public void SetRuntimeState(WorldState state) => _runtimeState = state;

        // ---- Live refresh ----

        private void Update()
        {
            if (_runtimeState == null) return;

            liveEntities.Clear();
            foreach (var e in _runtimeState.Entities)
            {
                liveEntities.Add(new LiveEntity
                {
                    Id = e.Id.Value,
                    Info = $"[{e.Id.Value}] {e}"
                });
            }
        }

        // ---- Runtime actions ----

        [ContextMenu("Runtime/Add Entity")]
        public void RuntimeAdd()
        {
            if (_runtimeState == null) { Debug.LogWarning("LevelLoader: not in play mode"); return; }

            var pos = new CellCoord(addX, addY);
            if (!_runtimeState.Grid.InBounds(pos)) { Debug.LogWarning($"LevelLoader: ({addX},{addY}) out of bounds"); return; }

            var id = _runtimeState.AllocateId();
            Entity e = addKind == EntityKind.Object
                ? Entity.MakeObject(id, addObjectType, pos)
                : Entity.MakeWord(id, addWordType, pos);

            _runtimeState.AddEntity(e);
            Debug.Log($"LevelLoader: Added {e}");
        }

        [ContextMenu("Runtime/Remove Entity by ID")]
        public void RuntimeRemove()
        {
            if (_runtimeState == null) { Debug.LogWarning("LevelLoader: not in play mode"); return; }

            var id = new BabaRGS.Core.State.EntityId(targetId);
            if (!_runtimeState.TryGetEntity(id, out var e))
            {
                Debug.LogWarning($"LevelLoader: no entity with ID {targetId}");
                return;
            }

            Debug.Log($"LevelLoader: Removing {e}");
            _runtimeState.RemoveEntity(id);
        }

        [ContextMenu("Runtime/Move Entity by ID")]
        public void RuntimeMove()
        {
            if (_runtimeState == null) { Debug.LogWarning("LevelLoader: not in play mode"); return; }

            var id = new BabaRGS.Core.State.EntityId(targetId);
            if (!_runtimeState.TryGetEntity(id, out var e))
            {
                Debug.LogWarning($"LevelLoader: no entity with ID {targetId}");
                return;
            }

            var newPos = new CellCoord(moveToX, moveToY);
            if (!_runtimeState.Grid.InBounds(newPos))
            {
                Debug.LogWarning($"LevelLoader: ({moveToX},{moveToY}) out of bounds");
                return;
            }

            _runtimeState.MoveEntity(id, newPos);
            Debug.Log($"LevelLoader: Moved {e} → ({moveToX},{moveToY})");
        }

        private static CellCoord ToCell(Vector2Int v) => new CellCoord(v.x, v.y);
    }
}
