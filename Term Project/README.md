# SWE 585 Term Project

This Unity project measures the cost of activating and simulating brick fragments in a siege scene.

## Open the project

1. In Unity Hub, select **Add project from disk** and choose the **Term Project** directory.
2. Use Unity **6000.3.25f1**. Let Unity finish importing the project and resolving its packages.
3. If the city models are missing, use **Window → Package Manager → My Assets** to download and import [Polylised – Medieval Desert City](https://assetstore.unity.com/packages/3d/environments/historic/polylised-medieval-desert-city-94557) version **1.0** into its original asset folder.
4. Open **SWE 585 → Open Polylised City Benchmark** or double-click `Assets/Scenes/PolylisedSiegeBenchmark.unity` in the Project window.

## Run the benchmark

Press **Play**, then focus the **Game** tab. Press **Space** to fire and **R** to reset the wall. Set **Fragments Per Impact** on the **Siege Benchmark** object in the Inspector to change how many bricks activate on a hit.

To profile the scene, open **Window → Analysis → Profiler** and select **Play Mode**. In **CPU Usage**, `Siege.ActivateFragments` marks the impact and `FixedUpdate.PhysicsFixedUpdate` marks the physics steps. The Console displays a short frame timing summary after each completed shot.
