// OSCFingerController.cs
// Receives index finger tip position from TouchDesigner (MediaPipe) via OSC
// and drives a cursor per hand that moves one cell per tick toward the finger.
// The cursor leaves a trail of fading Wall obstacles on the grid.
//
// Movement is tick-rate limited: cursor moves at most one cardinal cell per tick.
// A low-pass filter on raw OSC input reduces MediaPipe jitter.
//
// Toggle: enable/disable this GameObject to turn the feature on/off.
// On disable, all obstacles are cleaned up immediately.
//
// Setup:
//   1. Add OSCReceiver component to this GameObject, set LocalPort (e.g. 9001).
//   2. Wire references: receiver, bootstrap, gridRenderer.
//   3. In TouchDesigner: MediaPipe hand → Select index_finger_tip x,y → OSC Out to this port.

using System.Collections.Generic;
using UnityEngine;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.UnityView.Data;
using BabaRGS.UnityView.Rendering;
using extOSC;
using EntityId = BabaRGS.Core.State.EntityId;

namespace BabaRGS.UnityView.Input
{
    public sealed class OSCFingerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private OSCReceiver receiver;
        [SerializeField] private GameBootstrap bootstrap;
        [SerializeField] private GridRenderer gridRenderer;

        [Header("OSC — TouchDesigner channel addresses")]
        [SerializeField] private string h1x = "/h1:index_finger_tip:x";
        [SerializeField] private string h1y = "/h1:index_finger_tip:y";
        [SerializeField] private string h2x = "/h2:index_finger_tip:x";
        [SerializeField] private string h2y = "/h2:index_finger_tip:y";
        [SerializeField] private bool mirrorX = true;

        [Header("Smoothing")]
        [Tooltip("Low-pass filter strength (0 = no smoothing, 0.95 = very smooth)")]
        [Range(0f, 0.99f)]
        [SerializeField] private float smoothing = 0.7f;

        [Header("Weight")]
        [Tooltip("Ticks of consistent pull needed before cursor moves (higher = heavier)")]
        [SerializeField] private int effortThreshold = 3;

        [Header("Tick Rate")]
        [SerializeField] private float stepsPerSecond = 4f;

        [Header("Obstacle")]
        [SerializeField] private float fadeDuration = 2f;

        [Header("Raise Effect")]
        [SerializeField] private float raiseHeight = 0.15f;
        [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, 0.3f);
        [SerializeField] private Color highlightColor = new Color(1f, 0.4f, 0.2f, 0.25f);

        private struct ObstacleEntry
        {
            public EntityId EntityId;
            public GameObject Shadow;
            public GameObject Highlight;
            public float Timer;
            public bool FingerPresent;
        }

        private readonly Dictionary<CellCoord, ObstacleEntry> _obstacles = new();
        private readonly List<CellCoord> _removeList = new();

        // Raw OSC input per hand.
        private struct HandInput
        {
            public float X, Y;
            public bool HasX, HasY;
            public bool Valid => HasX && HasY;
        }

        // Per-hand cursor state.
        private struct CursorState
        {
            public float SmoothedX, SmoothedY; // low-pass filtered coords (0–1)
            public CellCoord CurrentCell;
            public bool Active;
            public int EffortAccum;            // ticks spent pulling in the same direction
            public int LastDx, LastDy;         // last pull direction
        }

        private HandInput _hand1, _hand2;
        private CursorState _cursor1, _cursor2;
        private float _accum;
        private OSCBind _bind1x, _bind1y, _bind2x, _bind2y;

        // Shared material for shadow/highlight quads.
        private Material _spriteMat;

        private void OnEnable()
        {
            if (receiver == null || bootstrap == null || gridRenderer == null)
            {
                Debug.LogWarning($"{nameof(OSCFingerController)}: missing references");
                enabled = false;
                return;
            }

            _bind1x = receiver.Bind(h1x, m => { if (m.ToFloat(out var v)) _hand1.X = v; _hand1.HasX = true; });
            _bind1y = receiver.Bind(h1y, m => { if (m.ToFloat(out var v)) _hand1.Y = v; _hand1.HasY = true; });
            _bind2x = receiver.Bind(h2x, m => { if (m.ToFloat(out var v)) _hand2.X = v; _hand2.HasX = true; });
            _bind2y = receiver.Bind(h2y, m => { if (m.ToFloat(out var v)) _hand2.Y = v; _hand2.HasY = true; });
            _spriteMat = new Material(Shader.Find("Sprites/Default"));
        }

        private void OnDisable()
        {
            if (receiver != null)
            {
                if (_bind1x != null) receiver.Unbind(_bind1x);
                if (_bind1y != null) receiver.Unbind(_bind1y);
                if (_bind2x != null) receiver.Unbind(_bind2x);
                if (_bind2y != null) receiver.Unbind(_bind2y);
                _bind1x = _bind1y = _bind2x = _bind2y = null;
            }

            CleanupAll();

            if (_spriteMat != null)
            {
                Destroy(_spriteMat);
                _spriteMat = null;
            }
        }

        // Convert smoothed normalized coords (0–1) to a grid cell.
        private CellCoord SmoothedToCell(float sx, float sy)
        {
            float fx = mirrorX ? 1f - sx : sx;
            float fy = sy;
            int cx = Mathf.Clamp(Mathf.FloorToInt(fx * gridRenderer.Width), 0, gridRenderer.Width - 1);
            int cy = Mathf.Clamp(Mathf.FloorToInt(fy * gridRenderer.Height), 0, gridRenderer.Height - 1);
            return new CellCoord(cx, cy);
        }

        private void Update()
        {
            if (bootstrap.Rgs == null) return;
            var state = bootstrap.Rgs.State;
            if (state == null) return;

            // Low-pass filter runs every frame to smooth raw OSC input.
            SmoothHand(ref _hand1, ref _cursor1);
            SmoothHand(ref _hand2, ref _cursor2);

            // Tick-rate gate: cursor moves one cell per tick.
            bool doTick = false;
            if (stepsPerSecond > 0f)
            {
                _accum += Time.deltaTime;
                float dt = 1f / stepsPerSecond;
                if (_accum >= dt)
                {
                    _accum -= dt;
                    doTick = true;
                }
            }

            if (doTick)
            {
                ProcessCursorTick(state, ref _hand1, ref _cursor1);
                ProcessCursorTick(state, ref _hand2, ref _cursor2);
            }

            // Fade timers run every frame (smooth visual decay).
            FadeObstacles(state);
        }

        private void SmoothHand(ref HandInput hand, ref CursorState cursor)
        {
            if (!hand.Valid) return;

            if (!cursor.Active)
            {
                // First detection — snap smoothed values to raw.
                cursor.SmoothedX = hand.X;
                cursor.SmoothedY = hand.Y;
            }
            else
            {
                // Exponential low-pass filter.
                float a = smoothing;
                cursor.SmoothedX = a * cursor.SmoothedX + (1f - a) * hand.X;
                cursor.SmoothedY = a * cursor.SmoothedY + (1f - a) * hand.Y;
            }
        }

        private void ProcessCursorTick(WorldState state, ref HandInput hand, ref CursorState cursor)
        {
            if (!hand.Valid)
            {
                // Hand lost — mark current cell as fading.
                if (cursor.Active && _obstacles.ContainsKey(cursor.CurrentCell))
                {
                    var entry = _obstacles[cursor.CurrentCell];
                    entry.FingerPresent = false;
                    _obstacles[cursor.CurrentCell] = entry;
                }
                cursor.Active = false;
                cursor.EffortAccum = 0;
                return;
            }

            var targetCell = SmoothedToCell(cursor.SmoothedX, cursor.SmoothedY);

            if (!cursor.Active)
            {
                // First tick — place cursor at finger cell.
                cursor.CurrentCell = targetCell;
                cursor.Active = true;
                cursor.EffortAccum = 0;
                RefreshObstacle(state, cursor.CurrentCell);
                return;
            }

            // Already at the target — just refresh, reset effort.
            if (targetCell.X == cursor.CurrentCell.X && targetCell.Y == cursor.CurrentCell.Y)
            {
                cursor.EffortAccum = 0;
                RefreshObstacle(state, cursor.CurrentCell);
                return;
            }

            // Compute pull direction (one cardinal cell toward target).
            int dx = targetCell.X - cursor.CurrentCell.X;
            int dy = targetCell.Y - cursor.CurrentCell.Y;
            if (Mathf.Abs(dx) >= Mathf.Abs(dy)) { dy = 0; dx = dx > 0 ? 1 : -1; }
            else { dx = 0; dy = dy > 0 ? 1 : -1; }

            // Accumulate effort — must pull in the same direction consistently.
            if (dx == cursor.LastDx && dy == cursor.LastDy)
            {
                cursor.EffortAccum++;
            }
            else
            {
                cursor.LastDx = dx;
                cursor.LastDy = dy;
                cursor.EffortAccum = 1;
            }

            // Not enough effort yet — stay put.
            if (cursor.EffortAccum < effortThreshold)
            {
                RefreshObstacle(state, cursor.CurrentCell);
                return;
            }

            // Enough effort — try to move.
            cursor.EffortAccum = 0;

            var nextCell = new CellCoord(cursor.CurrentCell.X + dx, cursor.CurrentCell.Y + dy);

            if (TryPushOccupants(state, nextCell, dx, dy))
            {
                // Push blocked — stay at current cell.
                RefreshObstacle(state, cursor.CurrentCell);
                return;
            }

            // Move succeeded — old cell starts fading (trail), new cell becomes active.
            if (_obstacles.ContainsKey(cursor.CurrentCell))
            {
                var entry = _obstacles[cursor.CurrentCell];
                entry.FingerPresent = false; // Start fading = trail
                _obstacles[cursor.CurrentCell] = entry;
            }

            cursor.CurrentCell = nextCell;
            RefreshObstacle(state, nextCell);
        }

        private void RefreshObstacle(WorldState state, CellCoord cell)
        {
            if (!_obstacles.ContainsKey(cell))
            {
                var id = state.AllocateId();
                var entity = Entity.MakeObject(id, ObjectType.Wall, cell);
                state.AddEntity(entity);

                var worldPos = gridRenderer.CellToWorldCenter(cell.X, cell.Y);
                var shadow = CreateQuad("FingerShadow", worldPos, shadowColor, 0.5f);
                var highlight = CreateQuad("FingerHighlight", worldPos + Vector3.up * raiseHeight, highlightColor, -0.5f);

                _obstacles[cell] = new ObstacleEntry
                {
                    EntityId = id,
                    Shadow = shadow,
                    Highlight = highlight,
                    Timer = fadeDuration,
                    FingerPresent = true
                };
            }
            else
            {
                var entry = _obstacles[cell];
                entry.FingerPresent = true;
                entry.Timer = fadeDuration;

                SetQuadAlpha(entry.Shadow, shadowColor.a);
                SetQuadAlpha(entry.Highlight, highlightColor.a);
                var worldPos = gridRenderer.CellToWorldCenter(cell.X, cell.Y);
                entry.Highlight.transform.position = worldPos + Vector3.up * raiseHeight + Vector3.back * 0.5f;

                _obstacles[cell] = entry;
            }
        }

        /// Returns true if push is blocked (STOP or OOB).
        private bool TryPushOccupants(WorldState state, CellCoord cell, int ddx, int ddy)
        {
            var occ = state.GetOccupants(cell);
            if (occ.Count == 0) return false;

            var rs = bootstrap.RuleExtractor.Extract(state);
            var ri = RuleIndex.Build(rs);

            for (int i = 0; i < occ.Count; i++)
            {
                if (!state.TryGetEntity(occ[i], out var e)) continue;
                if (e.Kind == EntityKind.Object && e.ObjectType.HasValue &&
                    ri.HasProperty(e.ObjectType.Value, PropertyType.Stop))
                    return true;
            }

            int chainLength = 0;
            var scan = cell;
            while (state.Grid.InBounds(scan))
            {
                var scanOcc = state.GetOccupants(scan);
                if (scanOcc.Count == 0) break;

                if (scan.X != cell.X || scan.Y != cell.Y)
                {
                    for (int i = 0; i < scanOcc.Count; i++)
                    {
                        if (!state.TryGetEntity(scanOcc[i], out var e)) continue;
                        if (e.Kind == EntityKind.Object && e.ObjectType.HasValue &&
                            ri.HasProperty(e.ObjectType.Value, PropertyType.Stop))
                            return true;
                    }
                }

                chainLength++;
                scan = scan.Offset(ddx, ddy);
            }

            if (!state.Grid.InBounds(scan)) return true;

            var chainCells = new CellCoord[chainLength];
            var c = cell;
            for (int i = 0; i < chainLength; i++)
            {
                chainCells[i] = c;
                c = c.Offset(ddx, ddy);
            }

            for (int i = chainLength - 1; i >= 0; i--)
            {
                var pushTarget = chainCells[i].Offset(ddx, ddy);
                var cellOcc = state.GetOccupants(chainCells[i]);
                var ids = new EntityId[cellOcc.Count];
                for (int j = 0; j < cellOcc.Count; j++) ids[j] = cellOcc[j];

                for (int j = 0; j < ids.Length; j++)
                {
                    if (!state.TryGetEntity(ids[j], out _)) continue;
                    state.MoveEntity(ids[j], pushTarget);
                }
            }

            return false;
        }

        private void FadeObstacles(WorldState state)
        {
            _removeList.Clear();
            var keys = new List<CellCoord>(_obstacles.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                var cell = keys[i];
                var entry = _obstacles[cell];

                if (entry.FingerPresent)
                {
                    entry.FingerPresent = false;
                    _obstacles[cell] = entry;
                    continue;
                }

                entry.Timer -= Time.deltaTime;

                if (entry.Timer <= 0f)
                {
                    state.RemoveEntity(entry.EntityId);
                    if (entry.Shadow != null) Destroy(entry.Shadow);
                    if (entry.Highlight != null) Destroy(entry.Highlight);
                    _removeList.Add(cell);
                }
                else
                {
                    float t = entry.Timer / fadeDuration;
                    SetQuadAlpha(entry.Shadow, shadowColor.a * t);
                    SetQuadAlpha(entry.Highlight, highlightColor.a * t);

                    var worldPos = gridRenderer.CellToWorldCenter(cell.X, cell.Y);
                    float currentRaise = raiseHeight * t;
                    entry.Highlight.transform.position = worldPos + Vector3.up * currentRaise + Vector3.back * 0.5f;

                    _obstacles[cell] = entry;
                }
            }

            for (int i = 0; i < _removeList.Count; i++)
                _obstacles.Remove(_removeList[i]);
        }

        private void CleanupAll()
        {
            if (bootstrap != null && bootstrap.Rgs != null && bootstrap.Rgs.State != null)
            {
                var state = bootstrap.Rgs.State;
                foreach (var entry in _obstacles.Values)
                    state.RemoveEntity(entry.EntityId);
            }

            foreach (var entry in _obstacles.Values)
            {
                if (entry.Shadow != null) Destroy(entry.Shadow);
                if (entry.Highlight != null) Destroy(entry.Highlight);
            }
            _obstacles.Clear();
            _hand1 = default;
            _hand2 = default;
            _cursor1 = default;
            _cursor2 = default;
            _accum = 0f;
        }

        private GameObject CreateQuad(string name, Vector3 worldPos, Color color, float zOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = MakeWhiteSquare();
            sr.color = color;
            sr.sortingOrder = zOffset < 0 ? 99 : -1;
            sr.material = _spriteMat;

            float cs = gridRenderer.CellSize;
            go.transform.localScale = new Vector3(cs, cs, 1f);
            go.transform.position = worldPos + Vector3.forward * zOffset;

            return go;
        }

        private static void SetQuadAlpha(GameObject quad, float alpha)
        {
            if (quad == null) return;
            var sr = quad.GetComponent<SpriteRenderer>();
            if (sr == null) return;
            var c = sr.color;
            c.a = alpha;
            sr.color = c;
        }

        private static Sprite _whiteSquare;
        private static Sprite MakeWhiteSquare()
        {
            if (_whiteSquare != null) return _whiteSquare;
            var tex = new Texture2D(4, 4);
            var pixels = new Color[16];
            for (int i = 0; i < 16; i++) pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            _whiteSquare = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            return _whiteSquare;
        }
    }
}
