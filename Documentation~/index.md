# Surgical Blood

[![Unity 6](https://img.shields.io/badge/Unity-6000.0-000000?logo=unity&logoColor=white)](https://unity.com/releases/editor/archive)
[![UPM](https://img.shields.io/badge/UPM-com.ram.surgical--blood-2563eb)](package.json)
[![License: MIT](https://img.shields.io/badge/License-MIT-22c55e.svg)](LICENSE.md)
[![GitHub release](https://img.shields.io/github/v/release/ramalingamthangamani/unity-surgical-blood?label=release)](https://github.com/ramalingamthangamani/unity-surgical-blood/releases)

> **Surgical Blood** — real-time incision bleeding for medical VR simulation: tissue overlay, RenderTexture rivulets, wound-bed measurement and flipbook decals. Unity 6 / URP 17.

Incision bleeding system for **Unity 6 / URP 17**: exposed-tissue blood overlay (`TissueBlood`), skin-painted RenderTexture blood rivulets (`BloodRivulets`), wound-bed cut measurement (`WoundBedBlood`), and an optional flipbook decal trail (`BloodTrail` + `ModularBloodDecal`).

Zero host project dependencies (`namespace SurgicalBlood`). Talks to your project through four small interfaces: `IWoundLine`, `IWoundSurface`, `IBloodCanvas`, and `IPaintableSurface`.

## Install

Package Manager ▸ **Add package from git URL** (or **Add package from disk…** pointing at `package.json`), or add to `Packages/manifest.json`:

```json
"com.ram.surgical-blood": "https://github.com/ramalingamthangamani/unity-surgical-blood.git#v1.0.0"
```

## Setup

See [SETUP.md](SETUP.md) for the full component-by-component wiring guide and shader/RenderTexture contract.

---

## Requirements

- Unity **6000.0** (Unity 6) or newer
- Universal Render Pipeline (URP) 17
- No host project dependencies - connect through the package interfaces

## Documentation

- [Documentation~/index.md](Documentation~/index.md) - full package guide
- [SETUP.md](SETUP.md) - component-by-component wiring guide
- [CHANGELOG.md](CHANGELOG.md) - release history
- [LICENSE.md](LICENSE.md) - MIT license

## Contributing

Issues and pull requests are welcome. For larger changes, please open an issue first so the approach can be discussed.

## Contributors

Built and maintained with:

- [Charan B](https://github.com/Charanbtech)
- [Prabakaran R](https://github.com/praba-gits)
- [Surya](https://github.com/Surya507)

## License

MIT License — Copyright (c) 2026 VR Knee Surgery. See [LICENSE.md](LICENSE.md).
