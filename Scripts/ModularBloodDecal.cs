using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SurgicalBlood
{
    /// <summary>
    /// Plays one drop of a <see cref="BloodSequenceData"/> flipbook on a URP
    /// <see cref="DecalProjector"/>, cross-fading each frame into the next so a slow ooze still
    /// moves smoothly.
    ///
    /// <b>⚠ THE FRAME IS PICKED IN THE SHADER, NOT BY THE PROJECTOR'S UV.</b> URP 17's Shader Graph
    /// decal pass ignores <c>uvScale</c>/<c>uvBias</c> (its texCoord is <c>positionDS.xz + 0.5</c>
    /// and nothing more), so a projector told to show one atlas cell draws ALL of them, tiled — a
    /// grid of 75 tiny drips that read as "the blood is small and dark". <c>SG_BloodDecal</c>'s
    /// Blood Flipbook node picks the cell from <c>_Frame</c> and the grid properties, and blends to
    /// the next cell by <c>_Frame</c>'s fraction.
    ///
    /// <b>⚠ ONE MATERIAL COPY PER DROP.</b> <c>_Frame</c> is per drop and a DecalProjector takes no
    /// property block, so each drop plays on its own copy of the prefab's material, made on first
    /// play and destroyed with the drop. That gives up batching — the right trade for the handful
    /// of drops a wound shows.
    ///
    /// <b>⚠ THE TOP EDGE IS THE WOUND.</b> The blood wells out of the atlas's top edge, so the
    /// projector's pivot is moved so its own position IS that edge; place the transform on the
    /// cut with +Y pointing uphill and +Z into the skin, and the flow runs downhill from it.
    ///
    /// <b>⚠ SCALE-INVARIANT.</b> Drops are parented to the leg's bones, which carry a ~100× world
    /// scale in this kind of rig; the projector is forced to <see cref="DecalScaleMode.ScaleInvariant"/>
    /// so a 10 cm drop stays 10 cm under any parent.
    ///
    /// <b>⚠ TWO WAYS TO RUN: BY THE CLOCK OR BY A DRIVER.</b> <see cref="Play"/> runs the flow on
    /// its own at the data's frame rate. <see cref="Show"/> runs it on NOTHING: the drop holds
    /// whatever <see cref="SetFlow"/> last said (0 = just welling, 1 = fully run), so a caller that
    /// knows how far a wound has opened can make the blood keep pace with the blade — and stop when
    /// the blade stops. A clock-driven flow cannot do that; it plays out however the cut goes.
    ///
    /// Hidden (fade 0, projector off) until <see cref="Play"/> or <see cref="Show"/>, and again
    /// after <see cref="Hide"/>.
    /// </summary>
    [RequireComponent(typeof(DecalProjector))]
    public class ModularBloodDecal : MonoBehaviour
    {
        private static readonly int FrameId = Shader.PropertyToID("_Frame");
        private static readonly int ColumnsId = Shader.PropertyToID("_FlipColumns");
        private static readonly int RowsId = Shader.PropertyToID("_FlipRows");
        private static readonly int CountId = Shader.PropertyToID("_FlipFrameCount");

        [Header("Data & Playback")]
        [Tooltip("The flipbook to play. A trail passes its own; this is the fallback.")]
        [SerializeField] private BloodSequenceData sequenceData;

        [Tooltip("Restart from frame 0 at the end. OFF for wounds: blood that has run stays put.")]
        [SerializeField] private bool loop = false;

        [Tooltip("Keep the last frame on show when the run ends (OFF hides the drop).")]
        [SerializeField] private bool retainFinalFrame = true;

        [Header("Debug Info")]
        [SerializeField] private float currentFrame = -1f;
        [SerializeField] private bool isPlaying;

        private DecalProjector _projector;
        private Material _material;
        private float _elapsed;
        private float _rate = 1f;
        private bool _driven;

        /// <summary>Whether this drop is showing (playing or holding its last frame).</summary>
        public bool IsVisible => _projector != null && _projector.enabled;

        /// <summary>Whether this drop is run by <see cref="SetFlow"/> rather than by the clock.</summary>
        public bool IsDriven => _driven && IsVisible;

        private DecalProjector Projector
        {
            get
            {
                if (_projector == null)
                {
                    _projector = GetComponent<DecalProjector>();
                    _projector.scaleMode = DecalScaleMode.ScaleInvariant;
                }
                return _projector;
            }
        }

        private void Awake()
        {
            // A drop dropped into a scene by hand with data plays on its own; a pooled one waits.
            if (sequenceData == null || !isPlaying) Hide();
        }

        private void Start()
        {
            if (sequenceData == null)
                Debug.LogError($"[ModularBloodDecal] '{name}' has no Sequence Data — it cannot play.", this);
            else if (!sequenceData.IsBaked)
                Debug.LogError($"[ModularBloodDecal] '{sequenceData.name}' is not baked — run " +
                               "Tools ▸ Surgical Blood ▸ Apply Baked Flipbook.", this);
        }

        /// <summary>
        /// Start the drop from frame 0. <paramref name="delay"/> seconds of nothing first, and
        /// <paramref name="rateScale"/> × the data's frame rate, so several drops ooze out at
        /// their own pace instead of in lockstep.
        /// </summary>
        public void Play(BloodSequenceData data = null, float delay = 0f, float rateScale = 1f, float sizeScale = 1f)
        {
            if (!Prepare(data, sizeScale)) return;
            _driven = false;
            _elapsed = -Mathf.Max(0f, delay);
            _rate = Mathf.Max(0.05f, rateScale);
            currentFrame = -1f;
            isPlaying = true;
        }

        /// <summary>
        /// Place the drop and hold it at <paramref name="flow"/> (0–1 through the run) until
        /// <see cref="SetFlow"/> moves it. Nothing advances on its own.
        /// </summary>
        public void Show(BloodSequenceData data = null, float sizeScale = 1f, float flow = 0f)
        {
            if (!Prepare(data, sizeScale)) return;
            isPlaying = false;
            _driven = true;
            SetFlow(flow);
        }

        /// <summary>
        /// How far through its run a <see cref="Show"/>n drop is: 0 = just welling out of the wound,
        /// 1 = fully run. Fractions cross-fade between frames, so a slowly advancing driver still
        /// moves the blood smoothly. Ignored by a drop the clock is running.
        /// </summary>
        public void SetFlow(float flow)
        {
            if (!_driven || _material == null || sequenceData == null) return;
            float frame = Mathf.Clamp01(flow) * Mathf.Max(0, sequenceData.frameCount - 1);
            currentFrame = frame;
            _material.SetFloat(FrameId, frame);
            Projector.fadeFactor = 1f;
        }

        /// <summary>Material, grid and projector box for a new run. False when it cannot draw.</summary>
        private bool Prepare(BloodSequenceData data, float sizeScale)
        {
            if (data != null) sequenceData = data;
            if (sequenceData == null || !sequenceData.IsBaked)
            {
                Debug.LogError($"[ModularBloodDecal] '{name}' asked to play unbaked or missing data.", this);
                return false;
            }

            DecalProjector p = Projector;
            if (_material == null)
            {
                if (p.material == null || !p.material.HasProperty(FrameId))
                {
                    Debug.LogError($"[ModularBloodDecal] '{name}': the projector's material has no _Frame — " +
                                   "it is not SG_BloodDecal's Blood Flipbook shader, so it would draw the whole atlas.", this);
                    return false;
                }
                _material = new Material(p.material) { name = p.material.name + " (drop)" };
                p.material = _material;
            }
            _material.SetTexture("_BaseMap", sequenceData.atlas);
            _material.SetFloat(ColumnsId, sequenceData.columns);
            _material.SetFloat(RowsId, sequenceData.rows);
            _material.SetFloat(CountId, sequenceData.frameCount);
            _material.SetFloat(FrameId, 0f);

            Vector3 size = sequenceData.DecalSize(sizeScale);
            p.size = size;
            p.pivot = sequenceData.DecalPivot(size); // origin = top edge = the wound; depth into the limb
            p.uvScale = Vector2.one;
            p.uvBias = Vector2.zero;
            p.fadeFactor = 0f;
            p.enabled = true;
            return true;
        }

        /// <summary>Put the drop away at once (undo, reset, pool return).</summary>
        public void Hide()
        {
            isPlaying = false;
            _driven = false;
            currentFrame = -1f;
            DecalProjector p = Projector;
            p.fadeFactor = 0f;
            p.enabled = false;
        }

        private void Update()
        {
            if (!isPlaying || sequenceData == null || _material == null) return;

            _elapsed += Time.deltaTime * _rate;
            int count = sequenceData.frameCount;
            float frame = BloodFlipbookMath.FramePosition(_elapsed, sequenceData.frameRate, count);

            if (frame >= count - 1)
            {
                if (loop) { _elapsed = 0f; frame = 0f; }
                else
                {
                    isPlaying = false;
                    if (!retainFinalFrame) { Hide(); return; }
                }
            }

            currentFrame = frame;
            if (frame < 0f) { Projector.fadeFactor = 0f; return; }

            _material.SetFloat(FrameId, frame);
            Projector.fadeFactor = 1f;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
