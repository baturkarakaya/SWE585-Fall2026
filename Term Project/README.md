# SWE 585 Term Project

This Unity project measures the cost of activating and simulating brick fragments in a siege scene.

## Open the project

1. In Unity Hub, select **Add project from disk** and choose the **Term Project** directory.
2. Use Unity **6000.3.25f1**. Let Unity finish importing the project and resolving its packages.
3. If the city models are missing, use **Window → Package Manager → My Assets** to download and import [Polylised – Medieval Desert City](https://assetstore.unity.com/packages/3d/environments/historic/polylised-medieval-desert-city-94557) version **1.0** into its original asset folder.
4. Open **SWE 585 → Open Polylised City Benchmark** or double-click `Assets/Scenes/PolylisedSiegeBenchmark.unity` in the Project window.

## Run the benchmark

Press **Play**, then focus the **Game** tab. Press **Space** to fire and **R** to reset the wall. Set **Fragments Per Impact** on the **Siege Benchmark** object in the Inspector to change how many bricks activate on a hit.

The wall is pre-fractured: on each projectile's first collision with a wall block, the script activates up to the configured number of previously inactive fragments near the impact and gives them a fixed initial velocity. The fragment count is a controlled workload, not a physical estimate of masonry damage.

Set the following fields on **Siege Benchmark** before entering Play mode:

- **Columns**, **Rows**, and **Depth Layers** control the total number of blocks; the wall's overall dimensions remain fixed.
- **Projectile Collision Mode**, **Projectiles Per Volley**, and **Projectile Spacing** control the projectile setup.
- **Volley Count** and **Volley Interval** control how many volleys are fired automatically and the interval between them in game time. The default count is one.
- **Capture Seconds** sets the duration of the frame timing summary, which starts after the first wall impact. The impact frame itself is excluded.
- **Prevent Fragment Sleeping** sets activated fragments' sleep threshold to zero for a comparison run. **Report Sleeping Fragments** reports how many activated fragments are sleeping when the capture ends.
- **Disable Debris Self Collision** filters collisions between activated debris pieces using the `SiegeDebris` layer. Debris can still collide with the ground, intact wall, and projectiles. Pieces may overlap instead of forming a physically stacked pile.

The Console summary includes the number of activated blocks, mean and 95th-percentile frame times, mean FPS, projectile collision mode, volley information, debris collision mode, and the number of projectiles that hit the wall. A shot that misses all wall blocks does not start a capture or produce a timing summary.

To profile the scene, open **Window → Analysis → Profiler** and select **Play Mode**. In **CPU Usage**, `Siege.Fire` marks each volley, `Siege.ActivateFragments` marks fragment activation at each impact, and `FixedUpdate.PhysicsFixedUpdate` marks physics updates. Compare captures using the same scene, resolution, quality, capture period, and Profiler settings; the total frame time also includes non-physics work.
