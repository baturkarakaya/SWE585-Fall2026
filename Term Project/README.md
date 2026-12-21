# SWE585: Game Programming — Term Project

Physics performance benchmark of a large-scale destructible siege wall in **Unity 6000.3.25f1**. The scene replaces scripted brick motion with fully dynamic rigid-body physics to measure how wall geometry, collider complexity, projectile parameters, and solver settings affect frame time, physics CPU cost, garbage collection, and sleeping behavior.

## Environment & Hardware

- **Engine:** Unity `6000.3.25f1`
- **Branch:** `term-project`
- **Test System:** 13th Gen Intel Core i7-13650HX (2.60 GHz), 16.0 GB RAM (15.7 GB usable), NVIDIA GeForce RTX 4070 Laptop GPU (8 GB) with Intel UHD Graphics (128 MB)
- **Unity Physics Defaults:** `Fixed Timestep = 0.02 s` (50 Hz), `Maximum Allowed Timestep = 0.333 s`, `Solver Iterations = 6`, `Solver Velocity Iterations = 1`, `Sleep Threshold = 0.005`, `Gravity = (0, -9.81, 0) m/s²`

## Opening the Project

1. In Unity Hub, choose **Add project from disk** and select the `Term Project` directory.
2. Open with **Unity 6000.3.25f1** and wait for package import to finish.
3. If the city models are missing, download and import [Polylised – Medieval Desert City](https://assetstore.unity.com/packages/3d/environments/historic/polylised-medieval-desert-city-94557) (version **1.0**) via **Window → Package Manager → My Assets**.
4. Open `Assets/Scenes/PolylisedSiegeBenchmark.unity`.

## Wall Architecture

The wall uses **Method 1 (Static Bottom Row + Vertical Buttresses)**:

- **Baseline size:** `72 × 20 × 6 = 8,640` bricks (`49.98 × 19.61 × 5.90 m`)
- **Dynamic bricks:** `7,752`
- **Static support bricks:** `888` (anchored bottom row + `2` static vertical buttresses dividing the wall into `3` independent panels of ~2,584 bricks each)
- **Default projectile:** Sphere cannonball (`Ø3.0 m`, `40 kg`, `250 m/s`, `ContinuousDynamic` collision detection)

This keeps collapse physics realistic in the struck section while preventing a single hit from waking up the entire wall.

## Running Benchmarks

### Manual Run
1. Select `SiegeBenchmark` in the scene Hierarchy and make sure **Start On Play** is disabled on `SiegeExperimentRunner`.
2. Press **Play**, focus the **Game** tab, press **Space** to fire, and **R** to reset the wall.
3. Each run logs frame timing (`Mean`, `P95`, `FPS`), physics CPU time, GC allocation, hit count, and sleeping/awake brick counts to the Console after the configured capture window (`20 s` default).

### Automated 153-Run Suite
- `Assets/SiegeBenchmark/SiegeExperimentRunner.cs` runs **18 experiment groups** (`51` configurations × `3` trials = `153` runs of `20 s` each), changing one parameter at a time while holding all other baseline values fixed.
- Output CSV: `Experiments/siege_experiment_results_20261221_095900.csv`
- Key Unity Profiler markers: `FixedUpdate.PhysicsFixedUpdate` → `Physics.Simulate` (in **Window → Analysis → Profiler** → **CPU Usage**).

## Key Results (8,640-Brick Baseline)

| Optimization / Factor | Comparison | Mean Frame Time | Speedup / Impact |
| :--- | :--- | :--- | :--- |
| **WallScale** | `1,920` vs `21,504` bricks | `6.95 ms` vs `765.87 ms` | **110.2×** frame (`977.1×` physics) |
| **BrickCollider** | `SingleBox` vs `CompoundBox_4` | `39.46 ms` vs `984.87 ms` | **24.96×** faster |
| **ButtressCount** | `4` vs `0` static buttresses | `21.28 ms` vs `178.21 ms` | **8.37×** faster (`4.2% → 68.0%` asleep) |
| **FixedTimestep** | `0.04 s` vs `0.02 s` | `24.62 ms` vs `59.09 ms` | **2.40×** faster |
| **BrickInterpolation** | `None` vs `Interpolate` | `46.28 ms` vs `101.94 ms` | **2.20×** slower when enabled |
| **StaggerRows** | `On` vs `Off` | `67.71 ms` vs `121.74 ms` | **1.80×** faster |
| **PreventSleeping** | `False` vs `True` | `51.25 ms` vs `74.20 ms` | **+44.8%** cost when disabled |

## Repository Structure

```text
Term Project/
├── Assets/Scenes/PolylisedSiegeBenchmark.unity   # Main benchmark scene
├── Assets/SiegeBenchmark/                        # Benchmark & experiment runner scripts
├── Experiments/
│   └── siege_experiment_results_20261221_095900.csv
├── Docs/                                         # Report, presentation & report images
└── README.md
```

- **Course:** SWE585: Game Programming
- **Author:** Batur Karakaya
