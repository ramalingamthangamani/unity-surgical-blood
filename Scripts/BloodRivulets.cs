using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// Blood spilling OUT of a wound and running down the skin — the half of bleeding a wound
    /// bed cannot show. Reads a <see cref="WoundBedBlood"/>: where the wound is cut, when, and
    /// where its lips are; and walks the skin through its <see cref="IWoundSurface"/>.
    ///
    /// <b>How a trickle is born.</b> A few rows of the wound (one every
    /// <see cref="BloodRivuletProfile.spacing"/> on average, chosen by a stable hash) are sources.
    /// A source waits after the blade passes (the cut fills first), then spills over the lip
    /// gravity falls away from. Its path is TRACED over the real skin, step by step downhill with
    /// a little wander, each step landed on the skin by a ray, until it reaches its length, meets
    /// a wall, leaves the skin, or the skin levels out. Where the skin is flat at the lip it pools.
    /// The rules live in <see cref="BloodRivuletPath"/>, shared with the editor preview.
    ///
    /// <b>⚠ ON A BENT KNEE GRAVITY RUNS ALONG THE CUT, NOT ACROSS IT.</b> Then most blood runs
    /// down INSIDE the wound and pours out of its LOWER END: that end always releases the main
    /// stream (<see cref="BloodRivuletProfile.endStream"/>), and a share of the sources
    /// (<see cref="BloodRivuletProfile.alongSpill"/>) still seep over a lip and run down beside
    /// the cut. Without both, a vertical incision would bleed only inside itself.
    ///
    /// <b>How it runs.</b> The head advances fast as it spills and slows as it thins
    /// (<see cref="BloodRivuletMath.Head"/>), leading with a swollen drop; behind it the trickle
    /// narrows and wavers. The material projects the ribbon ONTO the skin through the scene depth,
    /// as the wound bed does, so it lies on the surface it was traced over and cannot float.
    ///
    /// <b>⚠ PATHS ARE KEPT IN THE WOUND'S OWN FRAME.</b> Each is stored relative to the wound row
    /// it spilled from (point, outward, along, across) and rebuilt from that row every frame, so
    /// it rides the limb and survives a model swap the way the wound does — not in world space,
    /// where a bent knee would leave it behind in mid-air.
    ///
    /// <b>⚠ PAINTED INTO THE SKIN WHEN IT CAN BE.</b> With an <see cref="IBloodCanvas"/> (the skin's
    /// own blood texture) and a wound surface that is an <see cref="IPaintableSurface"/>, a trickle is
    /// not drawn at all: its path is painted into the skin, a little further each frame as its head
    /// runs, from the lip outward. Drawn as ribbons over the skin, trickles came apart in the
    /// headset into flat red flakes standing off the knee (2026-10-12); painted, they are the skin.
    ///
    /// <b>⚠ IT FOLLOWS THE CUT BOTH WAYS.</b> A row the wound no longer has cut (undo, reset) loses
    /// its trickle; cut again, it spills again, freshly.
    /// </summary>
    [AddComponentMenu("Surgical VFX/Blood Rivulets")]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [DefaultExecutionOrder(110)] // after WoundBedBlood (100) has laid out this frame's rows
    public class BloodRivulets : MonoBehaviour
    {
        [Tooltip("The wound the blood spills out of. Empty = the first WoundBedBlood on a parent.")]
        [SerializeField] private WoundBedBlood _wound;

        [Tooltip("Spacing, timing, length, width and tracing. Unassigned = a runtime default profile.")]
        [SerializeField] private BloodRivuletProfile _profile;

        [Tooltip("World direction blood runs.")]
        [SerializeField] private Vector3 _gravity = Vector3.down;

        [Tooltip("Component implementing IBloodCanvas: the skin's own blood texture. Empty = the first " +
                 "one on this GameObject. With one (and a wound surface that is an IPaintableSurface), " +
                 "trickles are PAINTED into the skin as they run; without, they are drawn as ribbons.")]
        [SerializeField] private MonoBehaviour _canvasSource;

        [Tooltip("Stamp material (Hidden/SurgicalBlood/SkinBloodStamp). Empty = " +
                 "Resources/" + BloodStampBatch.DefaultMaterialPath + ".")]
        [SerializeField] private Material _stampMaterial;

        private sealed class Rivulet
        {
            public int Row;
            public float Onset, Length, HalfWidth, Phase;
            public bool Traced, Dead, End;
            public readonly List<Vector3> Local = new List<Vector3>();   // (along, out, across) in the row's frame
            public readonly List<Vector3> LocalN = new List<Vector3>();
            public readonly List<float> Cumulative = new List<float>();
            public readonly List<Vector2> UV = new List<Vector2>();       // paint coordinate per point (NaN = unknown)
            public float Painted;                                          // metres from the lip already painted
            public bool Dropped;                                           // its resting drop painted
        }

        private IBloodCanvas _canvas;
        private IPaintableSurface _paintSurface;
        private bool _paintResolved, _painting, _repaint;
        private readonly BloodStampBatch _batch = new BloodStampBatch();

        private BloodRivuletProfile _runtimeProfile;
        private MeshRenderer _renderer;
        private Mesh _mesh;
        private Rivulet[] _byRow = new Rivulet[0];
        private bool[] _considered = new bool[0];
        private readonly List<Rivulet> _active = new List<Rivulet>();
        private readonly List<Vector3> _worldP = new List<Vector3>();
        private readonly List<Vector3> _worldN = new List<Vector3>();
        private Vector3[] _vertices, _normals;
        private Vector4[] _tangents, _uv1;
        private Vector2[] _uv0;
        private int _slots, _points;
        private bool _warnedBudget, _warnedSurface, _shown, _loggedFirst;

        /// <summary>The profile in force (assigned, else a runtime default).</summary>
        public BloodRivuletProfile Profile
        {
            get
            {
                if (_profile != null) return _profile;
                if (_runtimeProfile == null)
                {
                    _runtimeProfile = ScriptableObject.CreateInstance<BloodRivuletProfile>();
                    _runtimeProfile.hideFlags = HideFlags.HideAndDontSave;
                }
                return _runtimeProfile;
            }
        }

        /// <summary>Trickles currently spilling or spilled.</summary>
        public int ActiveCount => _active.Count;

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            _canvas = _canvasSource as IBloodCanvas;
            if (_canvas == null) _canvas = GetComponent<IBloodCanvas>();
            if (_stampMaterial == null) _stampMaterial = Resources.Load<Material>(BloodStampBatch.DefaultMaterialPath);

            if (_wound == null) _wound = GetComponentInParent<WoundBedBlood>();
            if (_wound == null)
            {
                Debug.LogError($"[BloodRivulets] '{name}' has no WoundBedBlood to bleed out of — nothing will run.", this);
                enabled = false;
                return;
            }
            if (_canvas == null && _renderer.sharedMaterial == null)
                Debug.LogError($"[BloodRivulets] '{name}' has no material — it will draw nothing.", this);

            BloodRivuletProfile p = Profile;
            _slots = p.maxRivulets;
            _points = p.maxPoints;
            int count = _slots * _points * BloodRivuletPath.Columns;
            _vertices = new Vector3[count];
            _normals = new Vector3[count];
            _tangents = new Vector4[count];
            _uv0 = new Vector2[count];
            _uv1 = new Vector4[count];

            _mesh = new Mesh { name = "BloodRivulets (runtime)" };
            _mesh.MarkDynamic();
            if (count > 65000) _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            _mesh.vertices = _vertices;
            _mesh.SetTriangles(BloodRivuletPath.Indices(_slots, _points), 0);
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        private void LateUpdate()
        {
            int rows = _wound.RowCount;
            if (rows == 0) { ClearAll(); return; }
            if (_wound.Surface == null)
            {
                if (!_warnedSurface)
                    Debug.LogWarning($"[BloodRivulets] '{name}': the wound has no IWoundSurface — blood cannot be traced over the skin.", this);
                _warnedSurface = true;
                return;
            }
            if (!_paintResolved) ResolvePaint();
            if (_byRow.Length != rows)
            {
                ClearAll();
                _byRow = new Rivulet[rows];
                _considered = new bool[rows];
            }

            BloodRivuletProfile p = Profile;
            float now = Time.time;
            float probability = Mathf.Clamp01(_wound.RowSpacing / Mathf.Max(1e-4f, p.spacing));
            int endRow = LowerEndRow();

            for (int k = 0; k < rows; k++)
            {
                if (!_wound.TryGetRow(k, out Vector3 pos, out Vector3 n, out Vector3 along, out Vector3 lat,
                                      out float cutTime, out bool fitted, out WoundBedStrip.GapFit gap)) continue;
                if (cutTime < 0f)
                {
                    if (_byRow[k] != null) { _active.Remove(_byRow[k]); _byRow[k] = null; _repaint = true; }
                    _considered[k] = false;
                    continue;
                }
                if (!_considered[k])
                {
                    _considered[k] = true;
                    if (k == endRow && p.endStream > 0f) Spawn(k, cutTime, p, true);
                    else if (BloodRivuletMath.IsSource(k, p.seed, probability)) Spawn(k, cutTime, p, false);
                }
                Rivulet r = _byRow[k];
                if (r != null && !r.Traced && !r.Dead && now >= r.Onset)
                    Trace(r, pos, n, along, lat, fitted, gap, p);
            }

            if (_painting) Paint(now, p);
            else Build(now, p);
        }

        /// <summary>
        /// Paint or draw? Decided once the wound has woken (its surface is resolved in its own Awake).
        /// Says which, so a trickle drawn the old way is never a silent fallback.
        /// </summary>
        private void ResolvePaint()
        {
            _paintResolved = true;
            _paintSurface = _wound.Surface as IPaintableSurface;
            if (_canvas == null) return;
            if (_stampMaterial == null)
            {
                Debug.LogError($"[BloodRivulets] '{name}' has a blood canvas but no stamp material (looked for Resources/" +
                               $"{BloodStampBatch.DefaultMaterialPath}) — trickles are drawn as ribbons instead.", this);
                return;
            }
            if (_paintSurface == null)
            {
                Debug.LogError($"[BloodRivulets] '{name}' has a blood canvas, but the wound's surface cannot say where a ray " +
                               "lands on the skin's texture (IPaintableSurface) — trickles are drawn as ribbons instead.", this);
                return;
            }
            _painting = true;
            _renderer.enabled = false;
            int size = _canvas.Canvas != null ? _canvas.Canvas.width : 0;
            Debug.Log($"[BloodRivulets] '{name}' paints its trickles INTO the skin ({size} px canvas).", this);
        }

        // ── Painting into the skin ────────────────────────────────────────────────────────────

        /// <summary>
        /// Advance every trickle's paint to where its head has run this frame — from the lip
        /// outward, so blood visibly leaves the cut and runs — and lay its resting drop once it
        /// stops. An undo or reset wipes the canvas and repaints what is still bleeding.
        /// </summary>
        private void Paint(float now, BloodRivuletProfile p)
        {
            RenderTexture target = _canvas.Canvas;
            if (target == null) return;
            if (_repaint)
            {
                _canvas.Clear();
                foreach (Rivulet r in _active) { r.Painted = 0f; r.Dropped = false; }
                _repaint = false;
            }
            foreach (Rivulet r in _active)
            {
                if (!r.Traced || r.Dead || r.UV.Count < 2) continue;
                float head = Mathf.Min(r.Length, BloodRivuletMath.Head(r.Length, now - r.Onset, p.flowSeconds));
                if (head > r.Painted)
                {
                    StampAlong(r, r.Painted, head, p);
                    r.Painted = head;
                }
                if (!r.Dropped && head >= r.Length * 0.97f)
                {
                    StampDrop(r, p);
                    r.Dropped = true;
                }
            }
            _batch.Flush(target, _stampMaterial);
        }

        /// <summary>Stamps along the trickle from <paramref name="from"/> to <paramref name="to"/> metres.</summary>
        private void StampAlong(Rivulet r, float from, float to, BloodRivuletProfile p)
        {
            for (int i = 0; i + 1 < r.Cumulative.Count; i++)
            {
                float c0 = r.Cumulative[i], c1 = r.Cumulative[i + 1];
                if (c1 <= from) continue;
                if (c0 >= to) break;
                if (!TryScale(r, i, out float scale)) continue;

                float s = Mathf.Max(from, c0);
                float end = Mathf.Min(to, c1);
                while (s <= end)
                {
                    float half = BloodRivuletMath.HalfWidth(s, r.Length, r.Length, r.HalfWidth, 0f, p.bulbLength, r.Phase);
                    float t = (s - c0) / (c1 - c0);
                    _batch.Add(Vector2.Lerp(r.UV[i], r.UV[i + 1], t), half * scale, p.paintStrength);
                    s += Mathf.Max(half * 0.35f, 0.0002f);
                }
            }
        }

        /// <summary>
        /// The bead a trickle ends in once it has stopped: surface tension gathers the last of the
        /// blood into a rounded, slightly elongated drop, wider than the trail behind it.
        /// </summary>
        private void StampDrop(Rivulet r, BloodRivuletProfile p)
        {
            int last = r.Cumulative.Count - 1;
            while (last > 0 && !TryScale(r, last - 1, out _)) last--;
            if (last <= 0 || !TryScale(r, last - 1, out float scale)) return;
            float radius = r.HalfWidth * (1f + p.headBulb) * 0.85f * scale;
            Vector2 tip = r.UV[last], back = r.UV[last - 1];
            Vector2 dir = (tip - back).sqrMagnitude > 1e-12f ? (tip - back).normalized : Vector2.zero;
            for (int k = 0; k < 4; k++)
                _batch.Add(tip - dir * (radius * 0.45f * k), radius * (1f - 0.12f * k), p.paintStrength);
        }

        /// <summary>
        /// Texture units per metre over segment <paramref name="i"/>; false where either end missed
        /// the skin or the coordinates jump (a seam in the texture layout — painted across, it
        /// would smear blood over the whole texture between the islands).
        /// </summary>
        private static bool TryScale(Rivulet r, int i, out float scale)
        {
            scale = 0f;
            Vector2 a = r.UV[i], b = r.UV[i + 1];
            if (float.IsNaN(a.x) || float.IsNaN(b.x)) return false;
            float metres = r.Cumulative[i + 1] - r.Cumulative[i];
            if (metres < 1e-6f) return false;
            float uv = Vector2.Distance(a, b);
            scale = uv / metres;
            return uv < 0.05f && scale > 1e-4f;
        }

        /// <summary>Where each traced point of <paramref name="r"/> lies on the skin's blood texture.</summary>
        private void MeasureUV(Rivulet r, BloodRivuletProfile p)
        {
            r.UV.Clear();
            float reach = p.probeReach;
            for (int i = 0; i < _worldP.Count; i++)
            {
                Vector3 nrm = _worldN[i];
                var ray = new Ray(_worldP[i] + nrm * reach, -nrm);
                r.UV.Add(_paintSurface.ProbePaint(ray, reach * 2f, out _, out _, out Vector2 uv) ? uv : new Vector2(float.NaN, float.NaN));
            }
        }

        /// <summary>The cut row at the wound's lower end (where blood running inside it pours out).</summary>
        private int LowerEndRow()
        {
            if (!_wound.TryGetLineEnds(out Vector3 entry, out Vector3 exit)) return -1;
            Vector3 g = _gravity.sqrMagnitude > 1e-8f ? _gravity.normalized : Vector3.down;
            if (Vector3.Dot(exit - entry, g) <= 0f) return 0;
            // The last row whose arc lies inside the line: the one the blade reaches last.
            float spacing = Mathf.Max(1e-4f, _wound.RowSpacing);
            return Mathf.Clamp(Mathf.CeilToInt(_wound.LineLength / spacing) - 1, 0, _wound.RowCount - 1);
        }

        private void Spawn(int k, float cutTime, BloodRivuletProfile p, bool end)
        {
            if (_active.Count >= _slots)
            {
                if (!_warnedBudget)
                    Debug.LogWarning($"[BloodRivulets] '{name}' reached its budget of {_slots} trickles; further ones are not drawn. " +
                                     "Raise Max Rivulets or the spacing.", this);
                _warnedBudget = true;
                return;
            }
            var r = new Rivulet
            {
                Row = k,
                End = end,
                Onset = cutTime + (end ? p.onsetMin : Mathf.Lerp(p.onsetMin, p.onsetMax, BloodRivuletMath.Hash(k, p.seed + 1))),
                Length = end ? p.lengthMax * p.endStream : Mathf.Lerp(p.lengthMin, p.lengthMax, BloodRivuletMath.Hash(k, p.seed + 2)),
                HalfWidth = end ? p.halfWidthMax * Mathf.Max(1f, Mathf.Sqrt(p.endStream))
                                : Mathf.Lerp(p.halfWidthMin, p.halfWidthMax, BloodRivuletMath.Hash(k, p.seed + 3)),
                Phase = BloodRivuletMath.Hash(k, p.seed + 4) * 6.2832f,
            };
            _byRow[k] = r;
            _active.Add(r);
        }

        private void Trace(Rivulet r, Vector3 pos, Vector3 n, Vector3 along, Vector3 lat,
                           bool fitted, WoundBedStrip.GapFit gap, BloodRivuletProfile p)
        {
            r.Traced = true;
            if (!BloodRivuletPath.Plan(r.Row, r.End, pos, n, along, lat, fitted, gap, _gravity, p,
                                       out Vector3 lip, out Vector3 start, out int side, out bool pool))
            { r.Dead = true; return; } // its blood stays inside the cut

            float maxLength = pool ? p.poolLength : r.Length;
            float length = BloodRivuletPath.Trace(_wound.Surface, lip, start, n, lat, side, pool, r.End, _gravity,
                                                  maxLength, r.Phase, _points, p, _worldP, _worldN);
            if (length < Mathf.Max(0.001f, p.minLength) || _worldP.Count < 2) { r.Dead = true; return; } // a stub reads as a shard
            r.Length = Mathf.Min(maxLength, length);

            // Keep it in the row's own frame, so it rides the limb.
            for (int i = 0; i < _worldP.Count; i++)
            {
                Vector3 d = _worldP[i] - pos, wn = _worldN[i];
                r.Local.Add(new Vector3(Vector3.Dot(d, along), Vector3.Dot(d, n), Vector3.Dot(d, lat)));
                r.LocalN.Add(new Vector3(Vector3.Dot(wn, along), Vector3.Dot(wn, n), Vector3.Dot(wn, lat)));
            }
            BloodRivuletPath.Measure(_worldP, r.Cumulative);
            if (_painting) MeasureUV(r, p);

            if (!_loggedFirst)
            {
                _loggedFirst = true;
                Debug.Log($"[BloodRivulets] First blood spills {(r.End ? "out of the wound's lower end" : pool ? "into a pool at the lip" : "over a lip")} " +
                          $"and runs {r.Length * 100f:0.0} cm over the skin ({_worldP.Count} traced points).", this);
            }
        }

        private void Build(float now, BloodRivuletProfile p)
        {
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            bool any = false;
            int slot = 0;
            for (int i = 0; i < _active.Count && slot < _slots; i++)
            {
                Rivulet r = _active[i];
                if (!r.Traced || r.Dead) continue;
                if (!_wound.TryGetRow(r.Row, out Vector3 pos, out Vector3 n, out Vector3 along, out Vector3 lat,
                                      out _, out _, out _)) continue;
                float age = now - r.Onset;
                float head = BloodRivuletMath.Head(r.Length, age, p.flowSeconds);
                if (head <= 0f) continue;

                _worldP.Clear();
                _worldN.Clear();
                for (int j = 0; j < r.Local.Count; j++)
                {
                    Vector3 lp = r.Local[j], ln = r.LocalN[j];
                    _worldP.Add(pos + along * lp.x + n * lp.y + lat * lp.z);
                    _worldN.Add((along * ln.x + n * ln.y + lat * ln.z).normalized);
                }
                BloodRivuletPath.WriteRibbon(_worldP, _worldN, r.Cumulative, r.Length, head, age, r.HalfWidth, r.Phase, p,
                                             toLocal, slot * _points * BloodRivuletPath.Columns, _points,
                                             _vertices, _normals, _tangents, _uv0, _uv1);
                slot++;
                any = true;
            }
            for (; slot < _slots; slot++) Collapse(slot);

            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.uv = _uv0;
            _mesh.SetUVs(1, _uv1);
            _mesh.RecalculateBounds();
            _renderer.enabled = any;
            _shown = any;
        }

        private void Collapse(int slot)
        {
            int baseVertex = slot * _points * BloodRivuletPath.Columns;
            for (int v = baseVertex; v < baseVertex + _points * BloodRivuletPath.Columns; v++)
            {
                _vertices[v] = Vector3.zero;
                _uv1[v] = new Vector4(1e-5f, 0f, 0f, 0f);
            }
        }

        private void ClearAll()
        {
            if (_painting && _active.Count > 0) _canvas.Clear();
            _active.Clear();
            for (int k = 0; k < _byRow.Length; k++) { _byRow[k] = null; _considered[k] = false; }
            if (_shown) { _renderer.enabled = false; _shown = false; }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
        }
    }
}
