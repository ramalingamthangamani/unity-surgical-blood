using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// A row of blood drops along a wound: a small pool of <see cref="ModularBloodDecal"/>
    /// instances, each placed where it is told and oriented so its flow runs downhill.
    ///
    /// It knows nothing about scalpels, incisions or steps — something else decides WHERE the
    /// skin has been opened and calls <see cref="Bleed"/>; this decides how a drop looks there.
    /// That caller is the host's adapter; nothing in this folder may name it.
    ///
    /// <b>⚠ DROPS LIVE UNDER THE PARENT THEY ARE GIVEN, NOT UNDER THIS OBJECT.</b> Blood must ride
    /// the anatomy as it moves, so each drop is parented to the transform passed to
    /// <see cref="Bleed"/> (a bone). The trail still owns them: <see cref="Clear"/> hides them all,
    /// <see cref="Rehome"/> moves them onto another skeleton, and destroying the trail destroys them.
    ///
    /// <b>⚠ The budget is refused out loud.</b> Past <see cref="BloodTrailProfile.maxDrops"/> a new
    /// drop is not drawn, with one warning per trail, rather than silently stealing an old one.
    /// </summary>
    [AddComponentMenu("Surgical VFX/Blood Trail")]
    public class BloodTrail : MonoBehaviour
    {
        [Tooltip("Decal prefab carrying a ModularBloodDecal + DecalProjector.")]
        [SerializeField] private ModularBloodDecal _dropPrefab;

        [Tooltip("The flipbook every drop plays.")]
        [SerializeField] private BloodSequenceData _sequence;

        [Tooltip("Spacing, size and jitter. Unassigned = a runtime default profile.")]
        [SerializeField] private BloodTrailProfile _profile;

        private readonly List<ModularBloodDecal> _drops = new List<ModularBloodDecal>();
        private int _live;
        private bool _warnedBudget;
        private BloodTrailProfile _runtimeProfile;

        /// <summary>The profile in force (assigned, else a runtime default).</summary>
        public BloodTrailProfile Profile
        {
            get
            {
                if (_profile != null) return _profile;
                if (_runtimeProfile == null)
                {
                    _runtimeProfile = ScriptableObject.CreateInstance<BloodTrailProfile>();
                    _runtimeProfile.hideFlags = HideFlags.HideAndDontSave;
                }
                return _runtimeProfile;
            }
        }

        /// <summary>Drops currently placed (playing or holding).</summary>
        public int LiveCount => _live;

        /// <summary>How long one drop takes to run its whole flow, in seconds (0 if unbaked).</summary>
        public float RunSeconds => _sequence != null && _sequence.frameRate > 0f ? _sequence.frameCount / _sequence.frameRate : 0f;

        /// <summary>Whether this trail can draw anything at all.</summary>
        public bool IsReady => _dropPrefab != null && _sequence != null && _sequence.IsBaked;

        private void Awake()
        {
            if (_dropPrefab == null)
                Debug.LogError($"[BloodTrail] '{name}' has no drop prefab — it will draw nothing.", this);
            else if (_sequence == null || !_sequence.IsBaked)
                Debug.LogError($"[BloodTrail] '{name}' has no baked sequence — run " +
                               "Tools ▸ Surgical Blood ▸ Apply Baked Flipbook.", this);
        }

        /// <summary>
        /// Place one drop. <paramref name="point"/> is ON the surface, <paramref name="surfaceNormal"/>
        /// points out of it, <paramref name="downhill"/> is the way the blood should run (it is
        /// flattened onto the surface here), and <paramref name="parent"/> is what it should ride.
        /// Returns false when the trail cannot or will not draw it.
        ///
        /// <paramref name="driven"/> false: the drop runs its flow by the clock (the profile's
        /// delay and rate jitter apply). True: it holds just-welling until <see cref="SetFlow"/>
        /// moves it, so the caller decides how far the blood has run, and the clock never does.
        /// </summary>
        public bool Bleed(Vector3 point, Vector3 surfaceNormal, Vector3 downhill, Transform parent, bool driven = false)
        {
            if (!IsReady) return false;
            BloodTrailProfile p = Profile;

            if (_live >= p.maxDrops)
            {
                if (!_warnedBudget)
                    Debug.LogWarning($"[BloodTrail] '{name}' reached its budget of {p.maxDrops} drops; " +
                                     "further drops are not drawn. Raise Max Drops or the spacing.", this);
                _warnedBudget = true;
                return false;
            }

            Vector3 n = surfaceNormal.sqrMagnitude > 1e-8f ? surfaceNormal.normalized : Vector3.up;
            Vector3 down = Vector3.ProjectOnPlane(downhill, n);
            if (down.sqrMagnitude < 1e-8f) down = Vector3.ProjectOnPlane(Vector3.forward, n);
            if (down.sqrMagnitude < 1e-8f) down = Vector3.ProjectOnPlane(Vector3.right, n);
            down.Normalize();
            if (p.angleJitter > 0f)
                down = Quaternion.AngleAxis(UnityEngine.Random.Range(-p.angleJitter, p.angleJitter), n) * down;

            // +Z into the skin, +Y uphill: the decal's top edge (its origin) is on the wound.
            Quaternion rot = Quaternion.LookRotation(-n, -down);
            Vector3 pos = point + n * p.surfaceLift;

            ModularBloodDecal drop = Take();
            Transform t = drop.transform;
            t.SetParent(parent != null ? parent : transform, false);
            t.SetPositionAndRotation(pos, rot);

            float size = p.sizeScale * (1f + UnityEngine.Random.Range(-p.sizeJitter, p.sizeJitter));
            if (driven)
            {
                drop.Show(_sequence, size, 0f);
                return true;
            }
            float rate = 1f + UnityEngine.Random.Range(-p.rateJitter, p.rateJitter);
            drop.Play(_sequence, UnityEngine.Random.Range(0f, p.maxStartDelay), rate, size);
            return true;
        }

        /// <summary>
        /// Move every DRIVEN live drop to <paramref name="flow"/> (0 = just welling, 1 = fully run).
        /// Clock-run drops are left alone.
        /// </summary>
        public void SetFlow(float flow)
        {
            for (int i = 0; i < _live && i < _drops.Count; i++)
                if (_drops[i] != null && _drops[i].IsDriven) _drops[i].SetFlow(flow);
        }

        /// <summary>Hide every drop at once (undo, reset). The instances are kept for reuse.</summary>
        public void Clear()
        {
            for (int i = 0; i < _drops.Count; i++)
            {
                if (_drops[i] == null) continue;
                _drops[i].Hide();
                _drops[i].transform.SetParent(transform, false);
            }
            _live = 0;
            _warnedBudget = false;
        }

        /// <summary>
        /// Move every live drop onto another parent, keeping its pose RELATIVE to its parent —
        /// for handing a wound from one skeleton to a twin one. <paramref name="map"/> returns
        /// the new parent for an old one, or null to leave that drop where it is. Returns how
        /// many drops moved.
        /// </summary>
        public int Rehome(Func<Transform, Transform> map)
        {
            if (map == null) return 0;
            int moved = 0;
            for (int i = 0; i < _live && i < _drops.Count; i++)
            {
                ModularBloodDecal d = _drops[i];
                if (d == null) continue;
                Transform oldParent = d.transform.parent;
                Transform next = oldParent != null ? map(oldParent) : null;
                if (next == null || next == oldParent) continue;
                d.transform.SetParent(next, false); // local pose kept: same spot on the twin bone
                moved++;
            }
            return moved;
        }

        private ModularBloodDecal Take()
        {
            ModularBloodDecal d;
            if (_live < _drops.Count && _drops[_live] != null)
            {
                d = _drops[_live];
            }
            else
            {
                d = Instantiate(_dropPrefab, transform);
                d.name = $"{_dropPrefab.name}_{_live:00}";
                if (_live < _drops.Count) _drops[_live] = d; else _drops.Add(d);
            }
            _live++;
            return d;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _drops.Count; i++)
                if (_drops[i] != null) Destroy(_drops[i].gameObject);
            _drops.Clear();
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
        }
    }
}
