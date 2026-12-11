using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// Blood lying ON the tissue a cut exposes, flowing DOWN the opening from its upper end: the
    /// tissue's own renderers draw it, as a second material over their first
    /// (<c>SurgicalBlood/TissueBloodOverlay</c>), fed each frame with the cut line - where it runs,
    /// which end is uphill, and when the blade passed each stretch - from a <see cref="WoundBedBlood"/>.
    ///
    /// <b>⚠ WHY THE TISSUE, NOT A WINDOW.</b> A ribbon laid over the opening sees several surfaces
    /// through it and must guess from depth which one is wound; its guesses floated sheets over a
    /// raised flap, bent bands at the tips and left bare gaps between rows (2026-10-12/13). Drawn by
    /// the tissue itself the blood IS that surface - same vertices, same skinning, same depth - and
    /// the skin over it hides every part the cut does not open. Nothing to guess, nothing to float.
    /// Switch the wound's own window off (<c>WoundBedBlood</c> "Draw") when this is in use.
    ///
    /// <b>⚠ IT NEVER RUNS AHEAD OF THE BLADE.</b> The flow starts when the upper end is cut and runs
    /// down at the material's speed, but a stretch the blade has not reached carries no blood at all.
    ///
    /// The overlay material is added to each renderer at start and taken off again on destroy; the
    /// assets are never touched. A renderer with several sub-meshes takes it on its LAST one only
    /// (Unity draws an extra material on the last sub-mesh) - that is said once, loudly.
    /// </summary>
    [AddComponentMenu("Surgical VFX/Tissue Blood")]
    [DefaultExecutionOrder(105)] // after WoundBedBlood (100) has laid out this frame's rows
    public class TissueBlood : MonoBehaviour
    {
        /// <summary>Points of the cut line sent to the shader (its array size).</summary>
        public const int MaxPoints = 48;

        /// <summary>Resources path of the default overlay material.</summary>
        public const string DefaultMaterialPath = "SurgicalBlood/M_TissueBlood";

        [Tooltip("The wound whose rows and cut times drive the blood. Empty = the first WoundBedBlood on " +
                 "this GameObject or a parent.")]
        [SerializeField] private WoundBedBlood _wound;

        [Tooltip("The tissue the cut exposes (e.g. the layer under the skin). Each draws the blood over " +
                 "itself; only what the opening reveals is ever seen.")]
        [SerializeField] private List<Renderer> _tissue = new List<Renderer>();

        [Tooltip("Overlay material (SurgicalBlood/TissueBloodOverlay). Empty = Resources/" + DefaultMaterialPath + ".")]
        [SerializeField] private Material _overlay;

        [Tooltip("World direction blood runs: decides which end of the cut is UPPER, where the flow starts.")]
        [SerializeField] private Vector3 _gravity = Vector3.down;

        private static readonly int LineId = Shader.PropertyToID("_BloodLine");
        private static readonly int AgeId = Shader.PropertyToID("_BloodLineAge");
        private static readonly int StateId = Shader.PropertyToID("_BloodState");

        private readonly Vector4[] _line = new Vector4[MaxPoints];
        private readonly Vector4[] _age = new Vector4[MaxPoints];
        private readonly List<Renderer> _dressed = new List<Renderer>();
        private MaterialPropertyBlock _block;
        private bool _loggedFirst;

        /// <summary>Renderers currently carrying the blood.</summary>
        public int DressedCount => _dressed.Count;

        private void Awake()
        {
            if (_wound == null) _wound = GetComponentInParent<WoundBedBlood>();
            if (_overlay == null) _overlay = Resources.Load<Material>(DefaultMaterialPath);
            if (_wound == null)
                Debug.LogError($"[TissueBlood] '{name}' has no WoundBedBlood to read the cut from — no blood will show.", this);
            if (_overlay == null)
                Debug.LogError($"[TissueBlood] '{name}' has no overlay material (looked for Resources/{DefaultMaterialPath}) — " +
                               "no blood will show.", this);
            if (_tissue.Count == 0)
                Debug.LogError($"[TissueBlood] '{name}' has no tissue renderers to lay blood on — assign the layer the cut exposes.", this);
            _block = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (_overlay == null) return;
            foreach (Renderer r in _tissue)
            {
                if (r == null || _dressed.Contains(r)) continue;
                Material[] mats = r.sharedMaterials;
                if (System.Array.IndexOf(mats, _overlay) >= 0) { _dressed.Add(r); continue; }
                var more = new Material[mats.Length + 1];
                mats.CopyTo(more, 0);
                more[mats.Length] = _overlay;
                r.sharedMaterials = more;
                _dressed.Add(r);

                Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh
                          : r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null;
                if (mesh != null && mesh.subMeshCount > 1)
                    Debug.LogWarning($"[TissueBlood] '{r.name}' has {mesh.subMeshCount} sub-meshes: the blood is drawn on the LAST " +
                                     "one only.", r);
            }
        }

        private void OnDisable()
        {
            foreach (Renderer r in _dressed)
            {
                if (r == null) continue;
                var keep = new List<Material>(r.sharedMaterials);
                keep.Remove(_overlay);
                r.sharedMaterials = keep.ToArray();
                r.SetPropertyBlock(null);
            }
            _dressed.Clear();
        }

        private void LateUpdate()
        {
            if (_wound == null || _dressed.Count == 0) return;
            int count = Fill(out float length, out float flowAge);
            foreach (Renderer r in _dressed)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetVectorArray(LineId, _line);
                _block.SetVectorArray(AgeId, _age);
                _block.SetVector(StateId, new Vector4(count, length, flowAge, 0f));
                r.SetPropertyBlock(_block);
            }
            if (!_loggedFirst && count >= 2 && flowAge >= 0f)
            {
                _loggedFirst = true;
                Debug.Log($"[TissueBlood] '{name}' blood runs down the cut over {_dressed.Count} tissue renderer(s) | " +
                          $"line {length * 100f:0.0} cm, {count} points, upper end = the line's {(UpperIsEntry() ? "ENTRY" : "EXIT")}", this);
            }
        }

        /// <summary>
        /// Sample the wound's rows from its UPPER end to its lower end into the arrays. Returns the
        /// points written; <paramref name="length"/> = metres along them, <paramref name="flowAge"/>
        /// = seconds since the upper end was cut (negative = not yet).
        /// </summary>
        private int Fill(out float length, out float flowAge)
        {
            length = 0f;
            flowAge = -1f;
            int rows = _wound.RowCount;
            float spacing = _wound.RowSpacing;
            if (rows < 2 || spacing <= 1e-6f) return 0;
            int last = Mathf.Clamp(Mathf.CeilToInt(_wound.LineLength / spacing) - 1, 1, rows - 1);
            int n = Mathf.Min(MaxPoints, last + 1);
            bool entryUpper = UpperIsEntry();
            float now = Time.time;
            Vector3 prev = Vector3.zero;
            for (int j = 0; j < n; j++)
            {
                int step = Mathf.RoundToInt(j * last / (float)(n - 1));
                int k = entryUpper ? step : last - step;
                _wound.TryGetRow(k, out Vector3 pos, out _, out _, out _, out float cutTime, out _, out _);
                if (j > 0) length += Vector3.Distance(prev, pos);
                prev = pos;
                float age = cutTime >= 0f ? now - cutTime : -1f;
                _line[j] = new Vector4(pos.x, pos.y, pos.z, length);
                _age[j] = new Vector4(age, 0f, 0f, 0f);
                if (j == 0) flowAge = age;
            }
            return n;
        }

        private bool UpperIsEntry()
        {
            if (!_wound.TryGetLineEnds(out Vector3 entry, out Vector3 exit)) return true;
            Vector3 g = _gravity.sqrMagnitude > 1e-8f ? _gravity.normalized : Vector3.down;
            return Vector3.Dot(exit - entry, g) > 0f; // the exit lies downhill: blood starts at the entry
        }
    }
}
