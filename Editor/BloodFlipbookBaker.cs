using System.IO;
using UnityEditor;
using UnityEngine;

namespace SurgicalBlood.EditorTools
{
    /// <summary>
    /// <c>Tools ▸ Surgical Blood ▸ Apply Baked Flipbook</c> — takes an atlas written by
    /// <c>Tools~/bake_flipbook.py</c> (the PNG + its layout JSON beside it), sets the atlas's
    /// import settings and writes the layout into a <see cref="BloodSequenceData"/>.
    ///
    /// <b>⚠ WHY THE BAKE ITSELF IS NOT HERE.</b> The delivered frames are B44A-compressed EXRs,
    /// and Unity's importer decodes those as 8-bit RGBA with BLACK colour and alpha ≈ 0.03 over the
    /// whole frame — measured, not assumed. Anything that read them through Unity would bake a
    /// grey rectangle and report success, so the bake reads them with OpenCV instead and this
    /// side only applies its output. The sources live outside <c>Assets/</c>
    /// (<c>SourceArt/SurgicalBlood/</c>); re-bake with:
    /// <code>python Assets/SurgicalBlood/Tools~/bake_flipbook.py SourceArt/SurgicalBlood/BloodBody-001_EXR Assets/SurgicalBlood/Textures/T_BloodDrip_Flipbook.png</code>
    /// </summary>
    public static class BloodFlipbookBaker
    {
        public const string DefaultAtlas = "Assets/SurgicalBlood/Textures/T_BloodDrip_Flipbook.png";
        public const int MaxAtlas = 2048;

        [System.Serializable]
        private class Layout { public int columns, rows, frameCount, cellWidth, cellHeight; public float cellAspect; }

        [MenuItem("Tools/Surgical Blood/Apply Baked Flipbook")]
        private static void ApplyMenu()
        {
            var data = Selection.activeObject as BloodSequenceData;
            if (data == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:BloodSequenceData");
                if (guids.Length == 1)
                    data = AssetDatabase.LoadAssetAtPath<BloodSequenceData>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }
            if (data == null)
            {
                Debug.LogError("[BloodBake] Select the BloodSequenceData to apply to (none selected, and the " +
                               "project does not hold exactly one).");
                return;
            }
            string atlasPath = DefaultAtlas;
            if (!File.Exists(atlasPath))
            {
                string[] atlasGuids = AssetDatabase.FindAssets("T_BloodDrip_Flipbook t:Texture2D");
                if (atlasGuids.Length == 1)
                    atlasPath = AssetDatabase.GUIDToAssetPath(atlasGuids[0]);
            }
            string report = Apply(data, atlasPath);
            if (report.Contains("REFUSED")) Debug.LogError(report); else Debug.Log(report);
        }

        /// <summary>Apply the atlas at <paramref name="atlasPath"/> to <paramref name="data"/>; one-line report.</summary>
        public static string Apply(BloodSequenceData data, string atlasPath)
        {
            string jsonPath = Path.ChangeExtension(atlasPath, ".json");
            if (!File.Exists(atlasPath) || !File.Exists(jsonPath))
                return $"[BloodBake] REFUSED — need both {atlasPath} and {jsonPath}; run Tools~/bake_flipbook.py first.";

            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(jsonPath));
            if (layout == null || layout.frameCount <= 0 || layout.columns * layout.rows < layout.frameCount)
                return $"[BloodBake] REFUSED — {jsonPath} does not describe a usable grid.";

            AssetDatabase.ImportAsset(atlasPath, ImportAssetOptions.ForceUpdate);
            ConfigureImporter(atlasPath);
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
            if (atlas == null) return $"[BloodBake] REFUSED — {atlasPath} did not import as a texture.";
            if (atlas.width != layout.columns * layout.cellWidth || atlas.height != layout.rows * layout.cellHeight)
                return $"[BloodBake] REFUSED — atlas is {atlas.width}×{atlas.height} but the layout says " +
                       $"{layout.columns * layout.cellWidth}×{layout.rows * layout.cellHeight}; the PNG and JSON are from different bakes.";

            Undo.RecordObject(data, "Apply blood flipbook");
            data.atlas = atlas;
            data.columns = layout.columns;
            data.rows = layout.rows;
            data.frameCount = layout.frameCount;
            data.cellAspect = layout.cellAspect;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            return $"[BloodBake] '{data.name}' ← {atlasPath} | {layout.frameCount} frames, {layout.columns}×{layout.rows} " +
                   $"cells of {layout.cellWidth}×{layout.cellHeight}, atlas {atlas.width}×{atlas.height}, aspect {layout.cellAspect:0.000} | " +
                   $"{data.frameCount / data.frameRate:0.0} s at {data.frameRate} fps";
        }

        private static void ConfigureImporter(string path)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = true; // dilates colour into clear texels: no dark fringes
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = MaxAtlas;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = MaxAtlas,
                format = TextureImporterFormat.ASTC_5x5,
                textureCompression = TextureImporterCompression.CompressedHQ,
            });
            imp.SaveAndReimport();
        }
    }
}
