# Surgical Blood

Incision bleeding system for **Unity 6 / URP 17**: exposed-tissue blood overlay (`TissueBlood`), skin-painted RenderTexture blood rivulets (`BloodRivulets`), wound-bed cut measurement (`WoundBedBlood`), and an optional flipbook decal trail (`BloodTrail` + `ModularBloodDecal`).

Zero host project dependencies (`namespace SurgicalBlood`). Talks to your project through four small interfaces: `IWoundLine`, `IWoundSurface`, `IBloodCanvas`, and `IPaintableSurface`.

## Install

Package Manager ▸ **Add package from git URL** (or **Add package from disk…** pointing at `package.json`), or add to `Packages/manifest.json`:

```json
"com.ram.surgical-blood": "https://github.com/ramalingamthangamani/Surgical-Blood.git#v1.0.0"
```

## Setup

See [SETUP.md](SETUP.md) for the full component-by-component wiring guide and shader/RenderTexture contract.
