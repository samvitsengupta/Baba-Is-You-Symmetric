// WorldViewSync.cs
// Keeps Unity visuals in sync with the authoritative Core WorldState.
//
// Responsibilities:
// 1) For each Core entity, ensure there is a corresponding Unity GameObject.
// 2) Position the GameObject at the correct world coordinate.
// 3) Destroy Unity GameObjects for entities that no longer exist.
//
// Design note:
// - We do NOT drive gameplay from Unity transforms.
// - Unity is purely a view. Core/WorldState is the truth.
// - This makes planning/simulation deterministic and testable.

using System.Collections.Generic;
using UnityEngine;
using BabaRGS.AI.RGS;
using BabaRGS.Core.State;
using BabaRGS.UnityView.CharacterBuilder;
using BabaRGS.UnityView.Data;
using CoreEntityId = BabaRGS.Core.State.EntityId;


namespace BabaRGS.UnityView.Rendering
{
    public sealed class WorldViewSync : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RGSController rgs;         // Provides current WorldState
        [SerializeField] private DefinitionsDB defs;        // Prefab mappings
        [SerializeField] private GridRenderer grid;         // Cell->world conversion
        [SerializeField] private Transform entityRoot;      // Parent for spawned entities (optional)
        [SerializeField] private CustomCharacterRegistry characterRegistry; // Custom character sprites

        [Header("Scale")]
        [SerializeField] private float objectScale = 0.3f;
        [SerializeField] private float wordTileScale = 0.7f;

        [Header("Behavior")]
        [SerializeField] private bool snapImmediately = true;
        [SerializeField] private float moveLerpSpeed = 12f; // only used if snapImmediately == false

        // Maps Core EntityId -> spawned Unity GameObject
        private readonly Dictionary<CoreEntityId, GameObject> _views = new();

        // Tracks previous grid position for rotation (Objects only).
        private readonly Dictionary<CoreEntityId, CellCoord> _prevPos = new();

        // Cached unlit shader (Sprite-Lit-Default requires Light2D; unlit always works).
        private static Shader _unlitSpriteShader;
        private static Shader UnlitSpriteShader =>
            _unlitSpriteShader ??= Shader.Find("Sprites/Default");

        private void Start()
        {
            if (rgs == null) Debug.LogWarning($"{nameof(WorldViewSync)}: rgs not set");
            if (defs == null) Debug.LogWarning($"{nameof(WorldViewSync)}: defs not set");
            if (grid == null) Debug.LogWarning($"{nameof(WorldViewSync)}: grid not set");
            if (entityRoot == null) entityRoot = this.transform; // safe default
        }

        private void LateUpdate()
        {
            if (rgs == null || defs == null || grid == null) return;

            var state = rgs.State;
            if (state == null) return;

            // 1) Mark all existing views as "not seen this frame".
            // We'll remove any that weren't matched to a current entity.
            var seen = new HashSet<CoreEntityId>();

            // 2) Ensure every Core entity has a Unity view and update its position.
            foreach (var e in state.Entities)
            {
                seen.Add(e.Id);

                if (!_views.TryGetValue(e.Id, out var go) || go == null)
                {
                    go = SpawnViewForEntity(e);
                    _views[e.Id] = go;
                }

                // Update position from grid coordinate.
                var targetPos = grid.CellToWorldCenter(e.Pos.X, e.Pos.Y);

                if (snapImmediately)
                {
                    go.transform.position = targetPos;
                }
                else
                {
                    // Smooth movement for readability.
                    go.transform.position = Vector3.Lerp(go.transform.position, targetPos, Time.deltaTime * moveLerpSpeed);
                }

                // Rotate Objects toward their movement direction.
                if (e.Kind == EntityKind.Object)
                {
                    if (_prevPos.TryGetValue(e.Id, out var prev) && !prev.Equals(e.Pos))
                    {
                        int dx = e.Pos.X - prev.X;
                        int dy = e.Pos.Y - prev.Y;
                        // Only rotate on single-step cardinal moves; reset on scatters/teleports.
                        if (Mathf.Abs(dx) + Mathf.Abs(dy) == 1)
                        {
                            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg - 90f;
                            go.transform.rotation = Quaternion.Euler(0, 0, angle);
                        }
                        else
                        {
                            go.transform.rotation = Quaternion.identity;
                        }
                    }
                    _prevPos[e.Id] = e.Pos;
                }

                // Apply inspector scale.
                float scale = e.Kind == EntityKind.Object ? objectScale : wordTileScale;
                go.transform.localScale = Vector3.one * scale;
            }

            // 3) Destroy any views whose entities no longer exist.
            // (Not used in Level 1, but will matter once you add SINK/DEFEAT etc.)
            var toRemove = new List<CoreEntityId>();
            foreach (var kv in _views)
            {
                if (!seen.Contains(kv.Key))
                    toRemove.Add(kv.Key);
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                var id = toRemove[i];
                if (_views.TryGetValue(id, out var go) && go != null)
                    Destroy(go);

                _views.Remove(id);
                _prevPos.Remove(id);
            }
        }

        private GameObject SpawnViewForEntity(Entity e)
        {
            // Custom characters: use sprite from registry instead of prefab.
            if (e.Kind == EntityKind.Object && e.ObjectType == ObjectType.Custom
                && characterRegistry != null
                && characterRegistry.TryGet(e.Id, out var charData))
            {
                var customGo = new GameObject(charData.Name);
                customGo.transform.SetParent(entityRoot, worldPositionStays: true);
                customGo.transform.position = grid.CellToWorldCenter(e.Pos.X, e.Pos.Y);
                var sr = customGo.AddComponent<SpriteRenderer>();
                sr.sprite = charData.Sprite;
                sr.sortingOrder = 10;
                sr.material.shader = UnlitSpriteShader;
                customGo.AddComponent<EntityView>().Init(e.Id);
                return customGo;
            }

            // Pick prefab by entity kind/type.
            GameObject prefab = null;

            if (e.Kind == EntityKind.Object && e.ObjectType != null)
            {
                prefab = defs.GetObjectPrefab(e.ObjectType.Value);
            }
            else if (e.Kind == EntityKind.WordTile && e.WordType != null)
            {
                prefab = defs.GetWordPrefab(e.WordType.Value);
            }

            if (prefab == null)
            {
                // Fallback: create a placeholder cube so missing prefabs are obvious.
                var placeholder = GameObject.CreatePrimitive(PrimitiveType.Quad);
                placeholder.transform.SetParent(entityRoot, worldPositionStays: true);
                placeholder.name = $"MissingPrefab_{e.Kind}_{e.ObjectType}_{e.WordType}_{e.Id.Value}";
                placeholder.transform.position = grid.CellToWorldCenter(e.Pos.X, e.Pos.Y);
                placeholder.AddComponent<EntityView>().Init(e.Id);
                return placeholder;
            }

            var go = Instantiate(prefab, entityRoot);
            go.transform.position = grid.CellToWorldCenter(e.Pos.X, e.Pos.Y);

            // Ensure there is an EntityView component and set its id.
            var view = go.GetComponent<EntityView>();
            if (view == null) view = go.AddComponent<EntityView>();
            view.Init(e.Id);

            // Helpful naming for debugging.
            go.name = $"{e.Kind}_{(e.Kind == EntityKind.Object ? e.ObjectType.ToString() : e.WordType.ToString())}_{e.Id.Value}";

            // Use unlit shader so sprites render without Light2D dependency.
            var renderer = go.GetComponent<SpriteRenderer>();
            if (renderer != null) renderer.material.shader = UnlitSpriteShader;

            return go;
        }
    }
}
