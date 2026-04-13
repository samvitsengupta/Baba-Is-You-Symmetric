// OSCBallController.cs
// Receives accelerometer data from a phone via OSC (Sensor2OSC app)
// and controls a ball that rolls across the board, pushing entities on contact.
//
// Toggle: enable/disable this GameObject to turn the ball on/off.
//
// Setup:
//   1. Add OSCReceiver component to this GameObject, set LocalPort.
//   2. Wire references: receiver, bootstrap, gridRenderer.
//   3. On phone: Sensor2OSC → target this machine's IP + port.

using UnityEngine;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.UnityView.Data;
using BabaRGS.UnityView.Rendering;
using extOSC;

namespace BabaRGS.UnityView.Input
{
    public sealed class OSCBallController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private OSCReceiver receiver;
        [SerializeField] private GameBootstrap bootstrap;
        [SerializeField] private GridRenderer gridRenderer;

        [Header("OSC")]
        [SerializeField] private string oscAddress = "/acceleration";

        [Header("Ball Physics")]
        [SerializeField] private float sensitivity = 2f;
        [SerializeField] private float damping = 0.92f;
        [SerializeField] private float maxSpeed = 8f;

        [Header("Ball Visual")]
        [SerializeField] private GameObject ballPrefab;
        [SerializeField] private float ballRadius = 0.3f;
        [SerializeField] private Color ballColor = Color.cyan;
        [SerializeField] private int circleSegments = 32;

        private Vector2 _velocity;
        private Vector2 _worldPos;
        private CellCoord _lastCell;
        private Vector3 _latestAccel;
        private bool _hasAccel;

        private LineRenderer _line;
        private OSCBind _oscBind;

        private void Start()
        {
            if (receiver == null)
            {
                Debug.LogWarning($"{nameof(OSCBallController)}: receiver not set");
                enabled = false;
                return;
            }
            if (bootstrap == null)
            {
                Debug.LogWarning($"{nameof(OSCBallController)}: bootstrap not set");
                enabled = false;
                return;
            }
            if (gridRenderer == null)
            {
                Debug.LogWarning($"{nameof(OSCBallController)}: gridRenderer not set");
                enabled = false;
                return;
            }

            _oscBind = receiver.Bind(oscAddress, OnAccelMessage);

            // Start ball at grid center.
            int cx = gridRenderer.Width / 2;
            int cy = gridRenderer.Height / 2;
            _worldPos = gridRenderer.CellToWorldCenter(cx, cy);
            _lastCell = new CellCoord(cx, cy);

            CreateBallVisual();
        }

        private void OnDestroy()
        {
            if (receiver != null && _oscBind != null)
                receiver.Unbind(_oscBind);
        }

        private void OnAccelMessage(OSCMessage message)
        {
            if (message.ToVector3(out var accel))
            {
                _latestAccel = accel;
                _hasAccel = true;
            }
        }

        private void Update()
        {
            if (bootstrap.Rgs == null) return;

            // Apply accelerometer tilt to velocity.
            // Sensor2OSC: x = lateral tilt, y = forward/back tilt, z = gravity.
            // Map phone x → world X, phone y → world Y.
            if (_hasAccel)
            {
                _velocity.x += _latestAccel.x * sensitivity * Time.deltaTime;
                _velocity.y += _latestAccel.y * sensitivity * Time.deltaTime;
            }

            // Damping (rolling friction).
            _velocity *= damping;

            // Clamp speed.
            if (_velocity.sqrMagnitude > maxSpeed * maxSpeed)
                _velocity = _velocity.normalized * maxSpeed;

            // Move ball.
            _worldPos += _velocity * Time.deltaTime;

            // Clamp to grid bounds.
            ClampToGrid();

            // Update visual.
            transform.position = new Vector3(_worldPos.x, _worldPos.y, -0.5f);

            // Check cell transitions → push entities.
            var currentCell = WorldToCell(_worldPos);
            if (currentCell.X != _lastCell.X || currentCell.Y != _lastCell.Y)
            {
                if (PushOccupants(currentCell))
                {
                    // Rebound: reverse velocity along the dominant axis.
                    var dir = DominantDirection(_velocity);
                    if (dir == Core.Actions.Direction.Left || dir == Core.Actions.Direction.Right)
                        _velocity.x = -_velocity.x;
                    else
                        _velocity.y = -_velocity.y;

                    // Snap ball back to previous cell center.
                    _worldPos = gridRenderer.CellToWorldCenter(_lastCell.X, _lastCell.Y);
                    transform.position = new Vector3(_worldPos.x, _worldPos.y, -0.5f);
                }
                else
                {
                    _lastCell = currentCell;
                }
            }
        }

        /// Returns true if the ball is blocked and should rebound.
        private bool PushOccupants(CellCoord cell)
        {
            var state = bootstrap.Rgs.State;
            if (state.GetOccupants(cell).Count == 0) return false;

            // Extract current rules to check STOP.
            var rs = bootstrap.RuleExtractor.Extract(state);
            var ri = RuleIndex.Build(rs);

            // If the cell itself contains a STOP entity, rebound immediately.
            var firstOcc = state.GetOccupants(cell);
            for (int i = 0; i < firstOcc.Count; i++)
            {
                if (!state.TryGetEntity(firstOcc[i], out var e)) continue;
                if (e.Kind == EntityKind.Object && e.ObjectType.HasValue &&
                    ri.HasProperty(e.ObjectType.Value, PropertyType.Stop))
                    return true;
            }

            // Determine push direction from ball velocity.
            var pushDir = DominantDirection(_velocity);
            int ddx = pushDir == Core.Actions.Direction.Right ? 1
                    : pushDir == Core.Actions.Direction.Left ? -1 : 0;
            int ddy = pushDir == Core.Actions.Direction.Up ? 1
                    : pushDir == Core.Actions.Direction.Down ? -1 : 0;

            // Walk the push chain forward from the ball's cell.
            // Each occupied cell extends the chain; STOP or OOB blocks it entirely.
            int chainLength = 0;
            var scan = cell;
            while (state.Grid.InBounds(scan))
            {
                var occ = state.GetOccupants(scan);
                if (occ.Count == 0) break; // Empty cell → chain can resolve here.

                // Beyond the ball's cell, any STOP entity blocks the whole chain.
                if (scan.X != cell.X || scan.Y != cell.Y)
                {
                    for (int i = 0; i < occ.Count; i++)
                    {
                        if (!state.TryGetEntity(occ[i], out var e)) continue;
                        if (e.Kind == EntityKind.Object && e.ObjectType.HasValue &&
                            ri.HasProperty(e.ObjectType.Value, PropertyType.Stop))
                            return true; // Chain blocked → rebound.
                    }
                }

                chainLength++;
                scan = scan.Offset(ddx, ddy);
            }

            // If the chain ran into the grid edge, there's nowhere to push → rebound.
            if (!state.Grid.InBounds(scan)) return true;

            // Build the chain cell list.
            var chainCells = new CellCoord[chainLength];
            var c = cell;
            for (int i = 0; i < chainLength; i++)
            {
                chainCells[i] = c;
                c = c.Offset(ddx, ddy);
            }

            // Push from the END of the chain backwards so each cell vacates
            // before the one behind it pushes into it.
            for (int i = chainLength - 1; i >= 0; i--)
            {
                var target = chainCells[i].Offset(ddx, ddy);
                var occ = state.GetOccupants(chainCells[i]);
                var ids = new Core.State.EntityId[occ.Count];
                for (int j = 0; j < occ.Count; j++) ids[j] = occ[j];

                for (int j = 0; j < ids.Length; j++)
                {
                    if (!state.TryGetEntity(ids[j], out var e)) continue;
                    state.MoveEntity(ids[j], target);
                }
            }

            return false; // Push succeeded, no rebound.
        }

        private static Core.Actions.Direction DominantDirection(Vector2 v)
        {
            if (Mathf.Abs(v.x) >= Mathf.Abs(v.y))
                return v.x >= 0 ? Core.Actions.Direction.Right : Core.Actions.Direction.Left;
            return v.y >= 0 ? Core.Actions.Direction.Up : Core.Actions.Direction.Down;
        }

        private CellCoord WorldToCell(Vector2 worldPos)
        {
            var origin = gridRenderer.Origin;
            float cs = gridRenderer.CellSize;
            int x = Mathf.FloorToInt((worldPos.x - origin.x) / cs);
            int y = Mathf.FloorToInt((worldPos.y - origin.y) / cs);
            x = Mathf.Clamp(x, 0, gridRenderer.Width - 1);
            y = Mathf.Clamp(y, 0, gridRenderer.Height - 1);
            return new CellCoord(x, y);
        }

        private void ClampToGrid()
        {
            var origin = gridRenderer.Origin;
            float cs = gridRenderer.CellSize;
            float minX = origin.x + ballRadius * cs;
            float maxX = origin.x + gridRenderer.Width * cs - ballRadius * cs;
            float minY = origin.y + ballRadius * cs;
            float maxY = origin.y + gridRenderer.Height * cs - ballRadius * cs;

            if (_worldPos.x < minX) { _worldPos.x = minX; _velocity.x = 0; }
            if (_worldPos.x > maxX) { _worldPos.x = maxX; _velocity.x = 0; }
            if (_worldPos.y < minY) { _worldPos.y = minY; _velocity.y = 0; }
            if (_worldPos.y > maxY) { _worldPos.y = maxY; _velocity.y = 0; }
        }

        private void CreateBallVisual()
        {
            if (ballPrefab != null)
            {
                Instantiate(ballPrefab, transform);
            }
            else
            {
                // Fallback: draw a circle with LineRenderer.
                _line = gameObject.AddComponent<LineRenderer>();
                _line.useWorldSpace = false;
                _line.loop = true;
                _line.positionCount = circleSegments;
                _line.startWidth = 0.05f;
                _line.endWidth = 0.05f;
                _line.startColor = ballColor;
                _line.endColor = ballColor;
                _line.sortingOrder = 100;

                _line.material = new Material(Shader.Find("Sprites/Default"));
                _line.material.color = ballColor;

                float r = ballRadius * gridRenderer.CellSize;
                for (int i = 0; i < circleSegments; i++)
                {
                    float angle = i * (2f * Mathf.PI / circleSegments);
                    _line.SetPosition(i, new Vector3(
                        Mathf.Cos(angle) * r,
                        Mathf.Sin(angle) * r,
                        0f));
                }
            }
        }
    }
}
