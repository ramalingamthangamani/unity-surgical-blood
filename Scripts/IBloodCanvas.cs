using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// A texture the blood is painted INTO — the layer a body's own material samples to draw
    /// blood on its surface (alpha = how much blood; rgb = its colour, premultiplied).
    ///
    /// <b>Why paint, and not draw.</b> Blood on skin drawn as its own geometry, even projected
    /// onto the depth, came apart in the headset: flat red flakes and fins standing off the knee
    /// wherever the window met a wound edge or a silhouette (2026-10-12). Painted into the skin's
    /// texture it IS the skin: it bends with it, is lit with it, and cannot float.
    /// </summary>
    public interface IBloodCanvas
    {
        /// <summary>The texture to paint into; null while it does not exist yet.</summary>
        RenderTexture Canvas { get; }

        /// <summary>Wipe every drop of blood off it.</summary>
        void Clear();
    }

    /// <summary>
    /// A surface that can say WHERE on its blood texture a ray landed — the extension of
    /// <see cref="IWoundSurface"/> that painting needs.
    /// </summary>
    public interface IPaintableSurface
    {
        /// <summary>
        /// Cast <paramref name="ray"/> at the surface. True with the nearest hit's
        /// <paramref name="distance"/>, <paramref name="normal"/> and the texture coordinate its
        /// blood layer is sampled at (<paramref name="paintUV"/>), else false.
        /// </summary>
        bool ProbePaint(Ray ray, float maxDistance, out float distance, out Vector3 normal, out Vector2 paintUV);
    }
}
