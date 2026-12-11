using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// Blood lying IN an open wound, along its whole length — the layer between a wound's entry
    /// and exit drops. A ribbon mesh follows an <see cref="IWoundLine"/> and spans the wound's
    /// OPENING, just under its lips; the blood is not drawn on the ribbon but PROJECTED through it
    /// onto whatever the eye sees inside the wound — the floor, the walls — so it lies on tissue.
    ///
    /// <b>⚠ A RIBBON CANNOT LIE ON A WOUND FLOOR IT CANNOT SEE.</b> An open incision is a trench:
    /// lips, walls, and a floor (fascia) centimetres below with no collider to measure. A ribbon
    /// fitted to the lips hung in mid-air above that floor, and in a headset STEREO shows the
    /// height, whatever its colour (2026-10-09). So the shader reads the scene depth under each
    /// pixel, rebuilds the surface point the eye actually sees, and anchors the pattern there —
    /// a screen-space decal shaped like the wound. It needs the camera depth texture. Its shader (<c>SurgicalBlood/WoundBedBlood</c>) wells each part
    /// up from nothing over a few seconds after the blade passes, and keeps it patchy, glossy and
    /// slowly moving: a wet wound, not a painted stripe.
    ///
    /// <b>⚠ NOT A FLUID SOLVER, ON PURPOSE.</b> A real-time fluid sim does not fit a mobile VR
    /// frame in single-pass stereo. Everything that reads as fluid here is cheap: per-row cut
    /// time (welling), noise thresholded against it (pools that grow and merge), the wound's own
    /// opening (width), a gradient-derived normal (sheen).
    ///
    /// <b>⚠ THE MESH IS REBUILT EVERY FRAME, IN THIS OBJECT'S SPACE.</b> The line rides moving
    /// anatomy, so its points are read in world space and written through this transform's
    /// inverse. Keep this object OUT of a scaled armature: under a ~100× bone the mesh is still
    /// right, but its bounds and any gizmos are not where you would look for them.
    ///
    /// <b>⚠ THE LINE IS NOT THE WOUND — THE GAP IS MEASURED.</b> A wound line anchored to the skin
    /// rides ONE lip once the flaps part, so blood laid on it floats on that lip (seen 2026-10-09).
    /// With an <see cref="IWoundSurface"/>, a few rows per frame are probed with a fan of rays
    /// across the cut; each row's gap (middle, width, lip height) is kept RELATIVE to the line, so
    /// it rides the anatomy between probes and survives a model whose skin cannot be probed.
    ///
    /// <b>⚠ IT FOLLOWS THE CUT BOTH WAYS.</b> A cut fraction of 0 (a reset) hides it and forgets
    /// every cut time; a retreating front (an undo) forgets the rows it uncovers.
    /// </summary>
    [AddComponentMenu("Surgical VFX/Wound Bed Blood")]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [DefaultExecutionOrder(100)] // after the line's anchors and the cut have moved this frame
    public class WoundBedBlood : MonoBehaviour
    {
        [Tooltip("Component implementing IWoundLine. Empty = the first one on this GameObject.")]
        [SerializeField] private MonoBehaviour _lineSource;

        [Tooltip("Component implementing IWoundSurface: the skin, to measure the real gap against. " +
                 "Empty = the first one on this GameObject; none = blood laid on the line itself.")]
        [SerializeField] private MonoBehaviour _surfaceSource;

        [Tooltip("Width, depth and resolution. Unassigned = a runtime default profile.")]
        [SerializeField] private WoundBedBloodProfile _profile;

        [Tooltip("Draw the blood window over the opening. Off = this only MEASURES the wound (rows, cut " +
                 "times, gaps) for what bleeds out of it and over it — use that when a TissueBlood paints " +
                 "the tissue under the cut: a window seen through can only guess which surface is wound, " +
                 "and its guesses drew floating, bent sheets of blood (2026-10-13).")]
        [SerializeField] private bool _draw = true;

        private IWoundLine _line;
        private IWoundSurface _surface;
        private MeshRenderer _renderer;
        private Mesh _mesh;
        private WoundBedBloodProfile _runtimeProfile;

        private readonly List<Vector3> _rawPoints = new List<Vector3>();
        private readonly List<Vector3> _rawOutward = new List<Vector3>();
        private readonly List<Vector3> _points = new List<Vector3>();
        private readonly List<Vector3> _outward = new List<Vector3>();
        private readonly List<float> _cumulative = new List<float>();
        private Vector3[] _vertices, _normals;
        private Vector4[] _tangents;
        private Vector2[] _uv0;
        private Vector4[] _uv1;
        private float[] _cutTimes;
        private WoundBedStrip.GapFit[] _fits;
        private bool[] _fitted;
        private float[] _probeHeights;
        private int _probeCursor;
        private int _rows;
        private bool _shown;
        private float _fullCutAt = -1f;
        private bool _reported;

        /// <summary>The profile in force (assigned, else a runtime default).</summary>
        public WoundBedBloodProfile Profile
        {
            get
            {
                if (_profile != null) return _profile;
                if (_runtimeProfile == null)
                {
                    _runtimeProfile = ScriptableObject.CreateInstance<WoundBedBloodProfile>();
                    _runtimeProfile.hideFlags = HideFlags.HideAndDontSave;
                }
                return _runtimeProfile;
            }
        }

        /// <summary>Whether any blood is on show.</summary>
        public bool IsShown => _shown;

        // ── Read-only view of the wound, for what bleeds OUT of it (BloodRivulets) ─────────────
        private Vector3[] _rowPos, _rowNormal, _rowAlong, _rowLateral;

        private float _spacing;

        /// <summary>Metres between rows along the wound this frame.</summary>
        public float RowSpacing => _spacing;

        private float _lineLength;

        /// <summary>The whole wound line's length this frame, metres (cut or not).</summary>
        public float LineLength => _shown ? _lineLength : 0f;

        /// <summary>The wound line's two ends in world space this frame (entry first).</summary>
        public bool TryGetLineEnds(out Vector3 entry, out Vector3 exit)
        {
            entry = exit = Vector3.zero;
            if (!_shown || _points.Count < 2) return false;
            entry = _points[0];
            exit = _points[_points.Count - 1];
            return true;
        }

        /// <summary>The skin this wound measures itself against (null if none).</summary>
        public IWoundSurface Surface => _surface;

        /// <summary>Rows laid out this frame (0 while nothing is shown).</summary>
        public int RowCount => _shown ? _rows : 0;

        /// <summary>
        /// Row <paramref name="k"/> as it stands THIS frame: its frame on the body (point on the
        /// line, outward, along the wound, across it), when it was cut (negative = not cut), and
        /// the measured gap there, if any. Read after this component's LateUpdate (order 100).
        /// </summary>
        public bool TryGetRow(int k, out Vector3 position, out Vector3 outward, out Vector3 along, out Vector3 lateral,
                              out float cutTime, out bool fitted, out WoundBedStrip.GapFit gap)
        {
            position = outward = along = lateral = Vector3.zero;
            cutTime = WoundBedStrip.Unreached;
            fitted = false;
            gap = default;
            if (!_shown || k < 0 || k >= _rows || _rowPos == null) return false;
            position = _rowPos[k]; outward = _rowNormal[k]; along = _rowAlong[k]; lateral = _rowLateral[k];
            cutTime = _cutTimes[k];
            fitted = _fitted[k];
            gap = _fits[k];
            return true;
        }

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            _line = _lineSource as IWoundLine;
            if (_line == null) _line = GetComponent<IWoundLine>();
            if (_line == null)
            {
                Debug.LogError($"[WoundBedBlood] '{name}' has no IWoundLine to follow — it will draw nothing.", this);
                enabled = false;
                return;
            }
            _surface = _surfaceSource as IWoundSurface;
            if (_surface == null) _surface = GetComponent<IWoundSurface>();
            if (_surface == null)
                Debug.LogWarning($"[WoundBedBlood] '{name}' has no IWoundSurface — the blood is laid on the wound " +
                                 "LINE, which can ride one lip of an open wound and float on it.", this);
            if (_renderer.sharedMaterial == null)
                Debug.LogError($"[WoundBedBlood] '{name}' has no material — it will draw nothing.", this);

            _mesh = new Mesh { name = "WoundBedBlood (runtime)" };
            _mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        private void LateUpdate()
        {
            float cut = Mathf.Clamp01(_line.CutFraction);
            if (cut <= 0f || !_line.GetLine(_rawPoints, _rawOutward) || _rawPoints.Count < 2 || _rawOutward.Count != _rawPoints.Count)
            {
                Hide();
                return;
            }

            WoundBedBloodProfile p = Profile;
            WoundBedStrip.Smooth(_rawPoints, _rawOutward, p.smoothing, _points, _outward);
            float total = WoundBedStrip.Measure(_points, _cumulative);
            if (total <= 1e-5f) { Hide(); return; }
            if (_rows == 0) Allocate(WoundBedStrip.RowsFor(total, p.rowSpacing, p.maxRows));

            float front = cut * total;
            float spacing = WoundBedStrip.RowSpacing(total, p.rowSpacing, _rows);
            _spacing = spacing;
            _lineLength = total;
            float now = Time.time;
            WoundBedStrip.TrackCutTimes(_cutTimes, _rows, spacing, front, now);
            for (int k = 0; k < _rows; k++) if (_cutTimes[k] < 0f) _fitted[k] = false; // uncut again: forget
            if (_surface != null) Probe(p, spacing, front);
            WoundBedStrip.Write(_points, _outward, _cumulative, total, front, _line, _cutTimes, now, p,
                                _rows, spacing, transform.worldToLocalMatrix, _surface != null ? _fits : null, _surface != null ? _fitted : null,
                                _vertices, _normals, _tangents, _uv0, _uv1);

            int seg = 0;
            for (int k = 0; k < _rows; k++)
                WoundBedStrip.Frame(_points, _outward, _cumulative, Mathf.Min(k * spacing, front), ref seg,
                                    out _rowPos[k], out _rowNormal[k], out _rowAlong[k], out _rowLateral[k]);

            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.uv = _uv0;
            _mesh.SetUVs(1, _uv1);
            _mesh.RecalculateBounds();
            _renderer.enabled = _draw;
            _shown = true;

            if (cut >= 0.999f)
            {
                if (_fullCutAt < 0f) _fullCutAt = now;
                else if (!_reported && now - _fullCutAt >= 4f) { _reported = true; Report(p, spacing); }
            }
        }

        /// <summary>
        /// One line, 4 s after the cut is complete: how much of the wound the blood could actually
        /// find. A row nobody near it measured draws NOTHING, so "blank" is the bare tissue in the
        /// headset — this is what to read before tuning anything that looks empty.
        /// </summary>
        private void Report(WoundBedBloodProfile p, float spacing)
        {
            int borrow = spacing > 1e-6f ? Mathf.CeilToInt(p.borrowReach / spacing) : 0;
            int cutRows = 0, own = 0, borrowed = 0, blank = 0, closedRows = 0;
            float widest = 0f, sumHalf = 0f;
            for (int k = 0; k < _rows; k++)
            {
                if (_cutTimes[k] < 0f) continue;
                cutRows++;
                if (_fitted[k])
                {
                    own++;
                    if (_fits[k].HalfWidth <= 0f) closedRows++;
                    sumHalf += _fits[k].HalfWidth;
                    widest = Mathf.Max(widest, _fits[k].HalfWidth);
                }
                else if (_surface != null && WoundBedStrip.TryGapFor(_fits, _fitted, k, _rows, borrow, out _)) borrowed++;
                else blank++;
            }
            string probe = _surface != null ? "probed" : "NOT probed (no IWoundSurface: opening law)";
            Debug.Log($"[WoundBedBlood] '{name}' wound measured | {cutRows} rows cut, {probe} | {own} measured ({closedRows} of them read CLOSED, floored to {p.minOpenHalfWidth * 1000f:0.0} mm x opening), {borrowed} borrowed, " +
                      $"{blank} BLANK | gap half-width mean {(own > 0 ? sumHalf / own * 1000f : 0f):0.0} mm, widest {widest * 1000f:0.0} mm " +
                      $"(cap {p.maxHalfWidth * 1000f:0.0}) | lip tolerance {p.maxLipOffset * 1000f:0.0} mm", this);
        }

        /// <summary>
        /// Measure the gap on up to <see cref="WoundBedBloodProfile.probeRowsPerFrame"/> cut rows:
        /// rows never measured first (the blade has just reached them), then the rest in turn,
        /// so a widening wound is followed. A row whose rays find no skin keeps what it had.
        /// </summary>
        private void Probe(WoundBedBloodProfile p, float spacing, float front)
        {
            int samples = WoundBedStrip.ProbeSamples(p.probeHalfSpan, p.probeStep);
            if (_probeHeights == null || _probeHeights.Length != samples) _probeHeights = new float[samples];
            float step = p.probeHalfSpan / ((samples - 1) / 2);
            int cutRows = 0;
            while (cutRows < _rows && cutRows * spacing < front) cutRows++;
            if (cutRows == 0) return;

            int budget = p.probeRowsPerFrame;
            for (int k = 0; k < cutRows && budget > 0; k++)
                if (!_fitted[k]) { ProbeRow(k, samples, step, spacing, p); budget--; }
            for (int i = 0; i < cutRows && budget > 0; i++, budget--)
            {
                _probeCursor = (_probeCursor + 1) % cutRows;
                ProbeRow(_probeCursor, samples, step, spacing, p);
            }
        }

        private void ProbeRow(int k, int samples, float step, float spacing, WoundBedBloodProfile p)
        {
            int segment = 0;
            WoundBedStrip.Frame(_points, _outward, _cumulative, k * spacing, ref segment,
                                out Vector3 pos, out Vector3 n, out _, out Vector3 lateral);
            float reach = p.probeReach;
            for (int j = 0; j < samples; j++)
            {
                var ray = new Ray(pos + lateral * WoundBedStrip.ProbeOffset(j, samples, step) + n * reach, -n);
                _probeHeights[j] = _surface.Probe(ray, reach * 2f, out float d, out _) ? reach - d : float.NaN;
            }
            if (WoundBedStrip.FitGap(_probeHeights, samples, step, p.gapDrop, p.maxLipOffset, out WoundBedStrip.GapFit fit))
            {
                _fits[k] = fit;
                _fitted[k] = true;
            }
        }

        private void Allocate(int rows)
        {
            _rows = rows;
            int count = rows * WoundBedStrip.Columns;
            _vertices = new Vector3[count];
            _normals = new Vector3[count];
            _tangents = new Vector4[count];
            _uv0 = new Vector2[count];
            _uv1 = new Vector4[count];
            _cutTimes = new float[rows];
            _fits = new WoundBedStrip.GapFit[rows];
            _fitted = new bool[rows];
            _rowPos = new Vector3[rows];
            _rowNormal = new Vector3[rows];
            _rowAlong = new Vector3[rows];
            _rowLateral = new Vector3[rows];
            for (int i = 0; i < rows; i++) _cutTimes[i] = WoundBedStrip.Unreached;

            _mesh.Clear();
            _mesh.vertices = _vertices;
            _mesh.SetTriangles(WoundBedStrip.Indices(rows), 0);
        }

        private void Hide()
        {
            if (!_shown) return;
            _shown = false;
            _fullCutAt = -1f;
            _reported = false;
            _renderer.enabled = false;
            if (_cutTimes != null)
                for (int i = 0; i < _cutTimes.Length; i++) { _cutTimes[i] = WoundBedStrip.Unreached; _fitted[i] = false; }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
        }
    }
}
