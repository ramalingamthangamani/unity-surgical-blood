# SurgicalBlood — manual setup in another project

Step-by-step instructions for lifting the incision blood out of *VR Knee Surgery* and wiring it by
hand in a different Unity project. Written 2026-10-13 against Unity 6000.0.66f2, URP 17, Quest
(Single Pass Instanced). Everything here was read off the working scene; where this file and the
code disagree, the code wins.

---

## 0. What you are installing

The incision bleeds in three places, each its own component. All three live in **`Assets/SurgicalBlood/`**
(namespace `SurgicalBlood`, no host dependency) and talk to your project only through four small
interfaces that YOU implement in an adapter.

| Blood | Component | Where it draws | What it needs from you |
|---|---|---|---|
| **In the opening** (the tissue the cut exposes) | `TissueBlood` | A 2nd material (`M_TissueBlood`) appended at runtime to the exposed-tissue renderers (the fascia). The blood IS that surface, so it cannot float. | A `WoundBedBlood` to read the cut from, and the renderers of the tissue under the skin. |
| **Running out over the skin** (trickles) | `BloodRivulets` | PAINTED into the skin's own blood texture (a RenderTexture your skin shader samples). Fallback: a projected ribbon mesh. | `IBloodCanvas` (the texture) and `IPaintableSurface` (a ray → skin UV). |
| **The wound measurement** (not drawn any more) | `WoundBedBlood` | Nothing — its `Draw` is OFF. It measures the cut: rows along the line, when each row was cut, how wide the gap is. The two above read it. | `IWoundLine` (where the cut runs, how far it has gone, how open it is) and `IWoundSurface` (a ray → the skin). |

A fourth, older piece — the flipbook decal drop (`BloodTrail` + `ModularBloodDecal` + the
`SG_BloodDecal` shader graph) — is **retired** in the knee project (its host object is switched
off). It is still in the package; §9 says what it needs if you want it.

### The interfaces (all in `Assets/SurgicalBlood/Scripts/`)

```csharp
// IWoundLine.cs — the cut as a line
bool  GetLine(List<Vector3> points, List<Vector3> outward); // world points in CUT ORDER + skin outward per point
float CutFraction { get; }                                   // 0..1 of the line cut so far
float OpeningAt(float arc, float front, float total);        // 0..1 how open the wound is `arc` m from the entry

// IWoundSurface.cs — the skin as something a ray can hit (ONLY the skin, never bone/tendon)
bool Probe(Ray ray, float maxDistance, out float distance, out Vector3 normal);

// IBloodCanvas.cs — the texture blood is painted INTO (alpha = coverage, rgb premultiplied)
RenderTexture Canvas { get; }
void Clear();

// IBloodCanvas.cs — IPaintableSurface: a ray → the skin UV its blood texture is sampled at
bool ProbePaint(Ray ray, float maxDistance, out float distance, out Vector3 normal, out Vector2 paintUV);
```

In the knee project these are answered by `Assets/Scripts/Systems/Blood/Adapters/IncisionWoundLine.cs`
(`IWoundLine` + `IWoundSurface` + `IPaintableSurface`) and `WoundPainterBloodCanvas.cs`
(`IBloodCanvas`). Those two files name knee-project types and **do not come across** — §4 has a
template to write your own.

---

## 1. Prerequisites in the target project

Check every one before you start. Each missing item fails SILENTLY (nothing drawn, often nothing
logged).

1. **Unity 6 + URP.** The shaders are hand-written URP shaders with the stereo macros; they are
   fine under Single Pass Instanced.
2. **A skin mesh with a SECOND UV set (UV2).** The trickles are painted at the hit's
   `RaycastHit.textureCoord2`. If the skin's UV0 is tiled (the knee's is ±10) it cannot be used as a
   paint space. Generate UV2 (Unity's "Generate Lightmap UVs" on the model importer is enough) and
   make sure the **MeshCollider's mesh carries it too** — a collider baked from a mesh without UV2
   returns (0,0) for every hit and the package refuses out loud:
   `[IncisionWoundLine] … the skin collider's mesh has no UV2`.
3. **A MeshCollider on the skin that follows its pose.** If the skin is skinned, something must
   re-bake the collider from `SkinnedMeshRenderer.BakeMesh` as the flaps move (the knee project's
   `SkinnedColliderUpdater`, order 1000). Rays find the GAP by MISSING the skin, so a stale collider
   measures a closed wound.
4. **A skin shader that draws a blood texture.** The skin material must sample a RenderTexture
   (the knee calls it `_WoundMask`) at **UV2** and shade it as blood. The knee's
   `Assets/Shaders/SkinWithMarker.shader` does this (search `_WoundMask` in it): thin edge
   brighter, thick middle darker, a `_WoundSmoothness` wet gloss. The texture holds
   **premultiplied** colour in rgb and coverage in alpha.
5. **A canvas owner.** Something creates that RenderTexture once, binds it to every skin material
   instance (`material.SetTexture("_WoundMask", rt)`), and can clear it. The knee's
   `WoundPainter` (`Assets/Scripts/Systems/Surgical/WoundPainter.cs`) does it: 2048² ARGB32 on PC,
   1024² for a standalone headset.
6. **Tissue under the skin.** `TissueBlood` draws on the renderer(s) the cut exposes — the knee's
   fascia (`Fascia_Lateral_001.002`, `Fascia_Medial_001.002`, SkinnedMeshRenderers). Those meshes
   should have **one sub-mesh**; with several, the overlay lands on the LAST one only (warned once).
7. **A cut that reports progress** along a polyline: a list of waypoint transforms riding the
   anatomy, and a 0..1 progress. Anything works (a scalpel rail, a flap rig, a mesh cut) as long as
   your adapter can answer `IWoundLine`.
8. **Scene depth is NOT needed** for the current look (`TissueBlood` + painted trickles). It is
   needed only if you turn `WoundBedBlood.Draw` back on or run the trickles as ribbons (no canvas):
   both project through `_CameraDepthTexture`. Enable Depth Texture on the pipeline asset or add a
   screen-space Decal renderer feature (it requests depth) in that case.

---

## 2. Copy the package

Copy the whole folder **`Assets/SurgicalBlood/`** with its `.meta` files (GUIDs are what the
materials and scene wiring point at). Contents that matter:

```
Assets/SurgicalBlood/
  Scripts/
    TissueBlood.cs            blood ON the exposed tissue (order 105)
    WoundBedBlood.cs          measures the cut (order 100); Draw OFF
    WoundBedStrip.cs          pure geometry/fit statics (tested)
    WoundBedBloodProfile.cs   SO: widths, spacing, probing
    BloodRivulets.cs          trickles over the skin (order 110)
    BloodRivuletPath.cs       trace rules (pure)
    BloodRivuletMath.cs       head/width maths (pure)
    BloodRivuletProfile.cs    SO: spacing, timing, length, width
    BloodStampBatch.cs        one GL draw of stamp quads per frame
    IWoundLine.cs  IWoundSurface.cs  IBloodCanvas.cs   (the seams)
    BloodTrail.cs  BloodTrailProfile.cs  ModularBloodDecal.cs  BloodSequenceData.cs  BloodFlipbookMath.cs   (retired flipbook drop, §9)
    BloodIncisionReceiver.cs  ScalpelIncisionCutter.cs  IIncisionReceiver.cs   (unused legacy, safe to delete)
  Shaders/
    TissueBloodOverlay.shader   "SurgicalBlood/TissueBloodOverlay"
    WoundBedBlood.shader        "SurgicalBlood/WoundBedBlood"
    BloodRivulet.shader         "SurgicalBlood/BloodRivulet"
    SkinBloodStamp.shader       "Hidden/SurgicalBlood/SkinBloodStamp"
  Resources/SurgicalBlood/
    M_TissueBlood.mat         ⚠ MUST stay under Resources: TissueBlood loads it by path when its slot is empty
    M_SkinBloodStamp.mat      ⚠ MUST stay under Resources: BloodRivulets loads it by path
  Materials/
    M_WoundBedBlood.mat  M_BloodRivulet.mat  M_BloodDecal.mat
  Data/
    WoundBedBlood_Incision.asset  BloodRivulet_Incision.asset   (tuned profiles — copy them)
    BloodTrail_Incision.asset  SO_BloodIncision.asset           (flipbook, §9)
  Editor/BloodFlipbookBaker.cs   Tools ▸ Surgical Blood ▸ Apply Baked Flipbook (§9 only)
  Textures/T_BloodDrip_Flipbook.png (+ .json)                   (§9 only)
  Prefabs/PFX_BloodIncision_Decal.prefab                        (§9 only)
  SG_BloodDecal.shadergraph                                     (§9 only)
  Tools~/bake_flipbook.py                                       (§9 only)
```

Do **not** copy `Assets/Scripts/Systems/Blood/` — those are the knee project's adapters, builders
and tests, and they reference knee-only types (`IncisionFlapController`, `WoundPainter`, `KneeRig`).

After the import:

- Wait for the compile; there must be **no errors** from `SurgicalBlood`.
- Open each of the four shaders in the Inspector and confirm **no compile errors** (a shader error
  draws magenta, or nothing at all on the overlay).
- Confirm `Resources/SurgicalBlood/M_TissueBlood.mat` still points at
  `SurgicalBlood/TissueBloodOverlay` and `M_SkinBloodStamp.mat` at `Hidden/SurgicalBlood/SkinBloodStamp`.
  If a material shows "Hidden/InternalErrorShader", the shader `.meta` GUID was lost — re-pick the
  shader on the material.

---

## 3. Prepare the skin (canvas + shader)

1. Put the canvas owner (your `WoundPainter` equivalent) on the skin renderer's GameObject. Set its
   target renderer, add the other skin halves as additional renderers if the skin is split, and
   choose the resolution (1024 for Quest standalone, 2048 for PC VR).
2. Make sure the skin material's shader samples that texture property at **UV2** and that every
   skin half that shows blood gets the SAME texture bound (a cut across a seam must stay
   continuous).
3. If a scalpel or anything else also paints into that texture, remember that the trickles'
   `Clear()` wipes it entirely on an undo/reset. In the knee project the scalpel's own wound
   painting is OFF for that reason.
4. Give the skin halves MeshColliders fed from the posed mesh (prerequisite 3), on the same
   GameObject as the renderer, named so that you can list them.

---

## 4. Write the two host adapters

Create them anywhere in your project (not inside `Assets/SurgicalBlood/`, which must stay free of
host types). Minimal working template — replace the three `TODO`s with your own cut system:

```csharp
using System.Collections.Generic;
using SurgicalBlood;
using UnityEngine;

/// <summary>The cut as the blood package wants it. One per incision.</summary>
public class MyWoundLine : MonoBehaviour, IWoundLine, IWoundSurface, IPaintableSurface
{
    [Tooltip("Waypoints along the cut, in cut order, riding the anatomy (parented to bones).")]
    public List<Transform> waypoints = new List<Transform>();

    [Tooltip("The skin MeshColliders the gap is measured against — the SKIN only.")]
    public MeshCollider[] skinColliders;

    // TODO 1: how far the cut has gone, 0..1 of the whole line.
    float CutProgress => /* e.g. myIncision.Progress */ 0f;

    public float CutFraction => isActiveAndEnabled ? CutProgress : 0f;

    public bool GetLine(List<Vector3> points, List<Vector3> outward)
    {
        points.Clear(); outward.Clear();
        foreach (Transform wp in waypoints)
        {
            if (wp == null) continue;
            points.Add(wp.position);
            // TODO 2: the skin's OUTWARD direction here. ⚠ Not a wound-edge triangle normal (it
            // is often the cut's side wall). The knee measures it from the skin around the point:
            // SurgicalBlood.WoundBedStrip.OutwardAt(skinVertices, wp.position, 0.04f, 10, out var o).
            outward.Add(wp.up);
        }
        return points.Count >= 2;
    }

    // TODO 3: how open the wound is `arc` metres from the entry when `front` metres of `total`
    // are cut. A zipper is `arc < front ? 1 : 0`. Tensioned skin gapes as an ellipse:
    // sqrt((front - arc) / (total - arc)) for arc < front, else 0.
    public float OpeningAt(float arc, float front, float total)
    {
        if (arc >= front || total - arc <= 1e-5f) return front >= total ? 1f : 0f;
        return Mathf.Sqrt((front - arc) / (total - arc));
    }

    public bool Probe(Ray ray, float maxDistance, out float distance, out Vector3 normal)
        => ProbePaint(ray, maxDistance, out distance, out normal, out _);

    public bool ProbePaint(Ray ray, float maxDistance, out float distance, out Vector3 normal, out Vector2 paintUV)
    {
        distance = float.PositiveInfinity; normal = Vector3.up; paintUV = Vector2.zero;
        foreach (MeshCollider c in skinColliders)
        {
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy || c.sharedMesh == null) continue;
            if (c.Raycast(ray, out RaycastHit hit, maxDistance) && hit.distance < distance)
            { distance = hit.distance; normal = hit.normal; paintUV = hit.textureCoord2; }
        }
        return !float.IsPositiveInfinity(distance) && paintUV != Vector2.zero; // (0,0) = no UV2
    }
}

/// <summary>The skin's blood texture. Sits on the Rivulets object.</summary>
public class MyBloodCanvas : MonoBehaviour, IBloodCanvas
{
    public MyWoundPainter painter;                       // whatever owns the RenderTexture
    public RenderTexture Canvas => painter != null ? painter.Canvas : null;
    public void Clear() { if (painter != null) painter.ClearWound(); }
}
```

Rules the knee adapters follow that yours should too:

- **Cut order.** `GetLine` must list the points from the ENTRY to the EXIT of the cut. Row cut
  times and the "upper end" decision depend on it.
- **Skin only.** `Probe` must hit nothing but the skin. A ray that finds the bone or the fascia
  under the gap reads the row as CLOSED.
- **Survive a model swap.** If the skin the waypoints ride can be switched off, record each
  waypoint's local pose in its bone every live frame and re-apply it under the same-named bone of
  the replacement (see `IncisionWoundLine.TwinOf` in the knee project). Not needed if the skin
  stays active.

---

## 5. Build the scene objects

Create this hierarchy **beside** the patient model, NOT under its armature (the mesh is rebuilt in
world terms every frame; under a ~100× bone it is still right but its bounds and gizmos are not).
Keep both objects at position 0, rotation 0, scale 1.

```
IncisionBleeding/                      (empty)
  WoundBed_P1_Incision/                (identity transform)
    MeshFilter                         (empty)
    MeshRenderer                       DISABLED, material M_WoundBedBlood, no shadows, no probes
    MyWoundLine                        (§4) waypoints + skin colliders filled in
    WoundBedBlood
    TissueBlood
    Rivulets/                          (identity transform)
      MeshFilter                       (empty)
      MeshRenderer                     DISABLED, material M_BloodRivulet, no shadows, no probes
      BloodRivulets
      MyBloodCanvas                    (§4) painter assigned
```

Then set the fields:

**WoundBedBlood** (`Surgical VFX ▸ Wound Bed Blood`)

| Field | Value |
|---|---|
| Line Source | the `MyWoundLine` on this object |
| Surface Source | the same `MyWoundLine` |
| Profile | `Data/WoundBedBlood_Incision.asset` |
| Draw | **OFF** (it only measures; drawing it brought back floating sheets and gaps) |

**TissueBlood** (`Surgical VFX ▸ Tissue Blood`)

| Field | Value |
|---|---|
| Wound | leave empty → finds the `WoundBedBlood` on this object |
| Tissue | the renderer(s) the cut exposes (the knee: both fascia SkinnedMeshRenderers) |
| Overlay | leave empty → loads `Resources/SurgicalBlood/M_TissueBlood` |
| Gravity | (0, −1, 0) — decides which end of the cut is UPPER, where the flow starts |

**BloodRivulets** (`Surgical VFX ▸ Blood Rivulets`)

| Field | Value |
|---|---|
| Wound | the `WoundBedBlood` on the parent (auto-found if empty) |
| Profile | `Data/BloodRivulet_Incision.asset` |
| Gravity | (0, −1, 0) |
| Canvas Source | leave empty → finds the `IBloodCanvas` on this object (`MyBloodCanvas`) |
| Stamp Material | leave empty → loads `Resources/SurgicalBlood/M_SkinBloodStamp` |

Both MeshRenderers are left **disabled**; the components switch them on only if they have to draw
geometry (`WoundBedBlood` never does with Draw off; `BloodRivulets` only as the no-canvas fallback).

Execution order is baked into the scripts: `WoundBedBlood` 100 → `TissueBlood` 105 →
`BloodRivulets` 110. Whatever moves your cut, flaps and waypoints must run **before 100** in
`LateUpdate`, or the blood lags a frame.

---

## 6. Press Play and read the console

Cut the skin. In order, you should see:

| Line | Meaning |
|---|---|
| `[BloodRivulets] '<name>' paints its trickles INTO the skin (2048 px canvas).` | the canvas was found; trickles will be painted, not drawn |
| `[WoundBedBlood] '<name>' wound measured \| N rows cut, … \| measured / borrowed / BLANK …` | 4 s after the cut completes: how the gap was measured |
| `[TissueBlood] '<name>' blood runs down the cut over 2 tissue renderer(s) \| line 12.3 cm, 48 points, upper end = the line's ENTRY` | the overlay is live on the tissue and knows which end is uphill |
| `[BloodRivulets] First blood spills …` | the first trickle left the lip |

What you should SEE:

- Freshly cut tissue wets within ~2.5 s behind the blade.
- From the upper end a front runs DOWN the opening at 4 cm/s, never ahead of the blade, streaks
  drifting downstream, thicker toward the lower end.
- 1.5–3.5 s after the blade passes, trickles spill over the downhill lip (and 40 % over the
  other lip) and run 3–10 cm down the skin over ~5 s. On a vertical cut the main stream pours out
  of the LOWER END.
- Undo/reset of the cut takes the blood away; cutting again brings it back fresh.

---

## 7. Tuning (all live in Play mode on the material / profile)

**`Resources/SurgicalBlood/M_TissueBlood`** — blood in the opening

| Property | Default | What it does |
|---|---|---|
| `_FlowSpeed` | 0.04 | front speed down the cut, m/s |
| `_FlowDelay` | 0.5 | seconds after the upper end is cut before the flow starts |
| `_FillSeconds` | 2.5 | seconds a freshly cut stretch takes to wet |
| `_WellCover` | 0.55 | how much the wetting alone covers (the flow covers fully) |
| `_Reach` / `_ReachSoft` | 0.03 / 0.006 | how far from the cut line the blood spreads on the tissue, m |
| `_Streaks`, `_StreakAcross`, `_StreakAlong`, `_StreakDrift` | 0.35, 2.5 mm, 25 mm, 0.35 | the moving streaks |
| `_Pooling` | 0.5 | thicker toward the lower end |
| `_FrontSoft` / `_FrontLobes` | 6 mm / 8 mm | softness and unevenness of the running front |
| `_DeepColor` / `_ThinColor` / `_MaxAlpha` | (0.30,0.008,0.012) / (0.62,0.04,0.04) / 0.96 | colour |
| `_Bump`, `_Gloss`, `_Specular`, `_LampSpecular`, `_Rim`, `_MinLight` | 0.6, 400, 1.1, 0.7, 0.25, 0.4 | wet look |

**`Data/BloodRivulet_Incision.asset`** — trickles over the skin

| Field | Value | Meaning |
|---|---|---|
| spacing | 0.006 | average metres of wound between two trickles |
| onsetMin / onsetMax | 1.5 / 3.5 | seconds after the blade before a trickle spills |
| flowSeconds | 5 | seconds to cover ~⅔ of its run |
| lengthMin / lengthMax | 0.03 / 0.10 | run over the skin, m |
| halfWidthMin / halfWidthMax | 0.0015 / 0.0024 | width, m |
| otherLipShare | 0.4 | share spilling over the lip gravity does NOT fall away from |
| endStream | 1.4 | the main stream out of the lower end, × length/width |
| maxRivulets | 56 | budget; past it, refused with a warning |
| probeReach | 0.01 | rays start this far above the skin |

**`Data/WoundBedBlood_Incision.asset`** — the measurement

| Field | Value | Meaning |
|---|---|---|
| rowSpacing / maxRows | 0.002 / 160 | rows along the line |
| probeHalfSpan / probeStep / probeReach | 0.03 / 0.0015 / 0.02 | the ray fan across each row |
| maxHalfWidth / minOpenHalfWidth / minWidthEndFade | 0.012 / 0.012 / 0.03 | gap cap, floor for open rows (probes HIT pulled-open flaps and read them closed), fade of that floor at the ends |
| maxLipOffset | 0.005 | lips further than this from the line are refused |
| borrowReach | 0.25 | a refused row borrows the nearest measured gap within this |
| probeRowsPerFrame | 4 | cost control |

`WoundPainter.bloodColor` (the skin's painted blood tint) is (0.5, 0.035, 0.03) in the knee; the
stamp's own colour is on `M_SkinBloodStamp` (0.45, 0.03, 0.03), premultiplied by coverage.

---

## 8. Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| Nothing in the opening, no `[TissueBlood]` line | the overlay material was not found, or `Tissue` is empty, or `CutFraction` never rises | the Awake errors say which; keep `M_TissueBlood` under `Resources/SurgicalBlood/` |
| Blood in the opening shows on the whole fascia, outside the cut | `_Reach` too large, or the skin does not occlude (ZWrite/queue) | lower `_Reach`; the overlay is Transparent queue, ZTest LEqual — the skin must write depth |
| Blood in the opening is a flat tint, no flow | the line's upper end is never cut (`CutFraction` stuck) or `GetLine` order is reversed | `[TissueBlood]` says which end is upper; check cut order |
| `[IncisionWoundLine] … no UV2` | the skin collider's mesh lacks a second UV set | generate UV2 on the model and bake the collider from that mesh |
| `[BloodRivulets] … has a blood canvas but no stamp material` | `M_SkinBloodStamp` not under `Resources/SurgicalBlood/` | move it back |
| Trickles are drawn as red flakes standing off the skin | no `IBloodCanvas` found → ribbon fallback (needs depth texture) | put the canvas adapter on the `Rivulets` object |
| Trickles paint but nothing shows on the skin | skin shader does not sample the texture at UV2, or only one skin half has it bound | fix the shader / bind all halves |
| `wound measured … of them read CLOSED` is most rows | probes hit the pulled-open flaps | that is expected; `minOpenHalfWidth` floors them |
| `reached its budget of 56 trickles` | long cut | raise `maxRivulets` |
| Everything is one frame behind the flaps | your flap/collider update runs after order 100 | move it earlier, or accept it |
| Blood colour looks different in the headset | pressing Play swaps quality level / URP asset (HDR, tonemapping) | judge the look on the device's quality level |

---

## 9. Optional: the retired flipbook drop

`BloodTrail` + `ModularBloodDecal` play a baked 74-frame flipbook atlas
(`Textures/T_BloodDrip_Flipbook.png`, laid out by `Data/SO_BloodIncision.asset`) as a URP
`DecalProjector`. The knee project switched it off (user's call, 2026-10-09) once the wound bed
and trickles existed. If you want it:

1. Add a **Decal Renderer Feature** (Screen Space technique) to every renderer asset you use.
   Without it every decal draws nothing and logs nothing.
2. Make sure `SO_BloodIncision` is baked (`Tools ▸ Surgical Blood ▸ Apply Baked Flipbook` after
   `Tools~/bake_flipbook.py` if you re-bake).
3. `PFX_BloodIncision_Decal.prefab`: DecalProjector with `M_BloodDecal` (`SG_BloodDecal`),
   ScaleInvariant, size from `SO_BloodIncision.DecalSize()`, pivot from `DecalPivot()`, angle fade
   55–85°, plus `ModularBloodDecal` (loop off, retain final frame on).
4. A `BloodTrail` on an object with `Drop Prefab`, `Sequence` and `Data/BloodTrail_Incision.asset`.
   Your own adapter calls `trail.Bleed(point, surfaceNormal, downhill, boneToRide, driven: true)`
   when the cut reaches a point and `trail.SetFlow(0..1)` as it goes on; `trail.Clear()` on undo.
   `IncisionBleedAdapter.cs` in the knee project is the reference implementation.

---

## 10. Things that bit us (so you don't repeat them)

- **A ribbon over the opening cannot lie on a floor it cannot see.** Drawing a window over the
  cut and guessing from depth which surface is wound produced floating sheets, bent bands and
  gaps for four rounds. Drawing ON the exposed tissue (`TissueBlood`) ended it.
- **Blood on skin is painted, not drawn.** Projected ribbons came apart in stereo into flakes.
- **A waypoint's `up` is not the skin normal.** At a wound edge it is often a side-wall triangle
  (measured 96° off). Measure outward from the skin around the point.
- **Probes find the gap by missing.** A ray that hits a pulled-open flap reads the row as closed —
  hence the open-row width floor.
- **Animated shimmer, "stream lines" drawn in the shader, and randomly spawned drops were all
  rejected in the headset** as looking fake. The things that read as fluid: wetting behind the
  blade, a front that runs down the cut, streaks that drift with it, trickles that keep pace.
- **Material edits made through tooling are not always saved.** Read the `.mat` back.
