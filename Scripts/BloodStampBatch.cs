using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// Round, soft blood stamps collected over a frame and painted into an <see cref="IBloodCanvas"/>
    /// in ONE draw: a quad per stamp in texture space, composited "over" what is already there.
    ///
    /// <b>⚠ NEVER A FULL-TEXTURE PASS PER STAMP.</b> A blit per stamp touches every texel of a
    /// 2048² canvas twice to paint a few hundred — a trickle advancing a few stamps a frame, times
    /// dozens of trickles, would cost the headset its frame. A quad touches only its own texels.
    ///
    /// <b>⚠ The stamp material must be in the build.</b> It is loaded from
    /// <c>Resources/SurgicalBlood/M_SkinBloodStamp</c> unless one is assigned; a missing material is
    /// refused loudly, never painted with a default.
    /// </summary>
    public sealed class BloodStampBatch
    {
        /// <summary>Path of the default stamp material under a Resources folder.</summary>
        public const string DefaultMaterialPath = "SurgicalBlood/M_SkinBloodStamp";

        private readonly List<Vector4> _stamps = new List<Vector4>(); // (u, v, radius in uv, strength)

        /// <summary>Stamps waiting for <see cref="Flush"/>.</summary>
        public int Count => _stamps.Count;

        /// <summary>Queue one stamp at <paramref name="uv"/>, <paramref name="radius"/> in texture units.</summary>
        public void Add(Vector2 uv, float radius, float strength)
        {
            if (radius <= 0f || strength <= 0f || float.IsNaN(uv.x) || float.IsNaN(uv.y)) return;
            _stamps.Add(new Vector4(uv.x, uv.y, radius, Mathf.Clamp01(strength)));
        }

        /// <summary>Drop every queued stamp unpainted.</summary>
        public void Discard() => _stamps.Clear();

        /// <summary>Paint every queued stamp into <paramref name="target"/> and empty the queue.</summary>
        public void Flush(RenderTexture target, Material stamp)
        {
            if (_stamps.Count == 0) return;
            if (target == null || stamp == null) { _stamps.Clear(); return; }

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            GL.PushMatrix();
            GL.LoadOrtho(); // (0,0)-(1,1) is the whole texture, whichever way the platform flips it
            stamp.SetPass(0);
            GL.Begin(GL.QUADS);
            foreach (Vector4 s in _stamps)
            {
                float r = s.z;
                GL.Color(new Color(1f, 1f, 1f, s.w));
                GL.TexCoord2(-1f, -1f); GL.Vertex3(s.x - r, s.y - r, 0f);
                GL.TexCoord2(-1f, 1f); GL.Vertex3(s.x - r, s.y + r, 0f);
                GL.TexCoord2(1f, 1f); GL.Vertex3(s.x + r, s.y + r, 0f);
                GL.TexCoord2(1f, -1f); GL.Vertex3(s.x + r, s.y - r, 0f);
            }
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = previous;
            _stamps.Clear();
        }
    }
}
