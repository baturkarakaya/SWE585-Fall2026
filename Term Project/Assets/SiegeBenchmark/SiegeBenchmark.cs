using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Swe585.Siege
{
    public enum BrickColliderMode
    {
        SingleBox,
        CompoundBox
    }

    public enum ProjectileColliderMode
    {
        Sphere,
        ConvexMesh
    }

    [Serializable]
    public struct SiegeRunConfig
    {
        public int columns;
        public int rows;
        public int depthLayers;
        public bool staggerBrickRows;
        public bool anchorBottomRow;
        public int buttressCount;
        public float brickMass;
        public float brickDynamicFriction;
        public float brickStaticFriction;
        public float brickBounciness;
        public BrickColliderMode brickColliderMode;
        public int compoundColliderParts;
        public RigidbodyInterpolation brickInterpolation;
        public float brickSleepThreshold;
        public CollisionDetectionMode projectileCollisionMode;
        public ProjectileColliderMode projectileColliderMode;
        public float cannonballDiameter;
        public float cannonballMass;
        public float cannonballSpeed;
        public int projectilesPerVolley;
        public float projectileSpacing;
        public int volleyCount;
        public float volleyInterval;
        public float captureSeconds;
        public bool preventSleepingAfterImpact;
        public bool reportSleepingFragments;
    }

    public struct SiegeRunResult
    {
        public SiegeRunConfig config;
        public int totalBlocks;
        public int sampleCount;
        public float capturedSeconds;
        public float meanFrameMs;
        public float p95FrameMs;
        public float meanFps;
        public float avgPhysicsMs;
        public float p95PhysicsMs;
        public float avgMainThreadMs;
        public double avgGcBytes;
        public float fixedTimestep;
        public int solverIterations;
        public int solverVelocityIterations;
        public int wallHits;
        public int totalShots;
        public int sleepingBricks;
        public int dynamicBricks;
        public int awakeBricks;
    }

    public sealed class SiegeBenchmark : MonoBehaviour
    {
        private static readonly ProfilerMarker FireMarker = new("Siege.Fire");
        private static readonly ProfilerMarker ImpactMarker = new("Siege.Impact");
        private static readonly ProfilerMarker ResetMarker = new("Siege.Reset");
        private static readonly ProfilerMarker SummaryMarker = new("Siege.CaptureSummary");

        [Header("Wall")]
        [SerializeField, Min(1)] private int columns = 24;
        [SerializeField, Min(1)] private int rows = 12;
        [SerializeField, Min(0.1f)] private float wallWidth = 12f;
        [SerializeField, Min(0.1f)] private float wallHeight = 6f;
        [SerializeField, Min(0.1f)] private float wallDepth = 0.6f;
        [SerializeField, Min(1)] private int depthLayers = 1;
        [SerializeField] private bool staggerBrickRows;
        [SerializeField] private bool anchorBottomRow = true;
        [Tooltip("Number of static vertical divider columns between wall edges (even values keep the center open).")]
        [SerializeField, Range(0, 8)] private int buttressCount = 2;
        [SerializeField, Min(0.01f)] private float brickMass = 5f;
        [SerializeField, Range(0f, 1f)] private float brickDynamicFriction = 0.45f;
        [SerializeField, Range(0f, 1f)] private float brickStaticFriction = 0.50f;
        [SerializeField, Range(0f, 1f)] private float brickBounciness = 0.02f;
        [SerializeField] private BrickColliderMode brickColliderMode = BrickColliderMode.SingleBox;
        [Tooltip("Number of BoxCollider parts along X when Brick Collider Mode is CompoundBox.")]
        [SerializeField, Range(2, 8)] private int compoundColliderParts = 2;
        [SerializeField] private RigidbodyInterpolation brickInterpolation = RigidbodyInterpolation.None;
        [SerializeField, Min(0f)] private float brickSleepThreshold = 0.005f;
        [SerializeField] private Material wallMaterial = null;

        [Header("Projectile")]
        [SerializeField] private CollisionDetectionMode projectileCollisionMode = CollisionDetectionMode.ContinuousDynamic;
        [SerializeField] private ProjectileColliderMode projectileColliderMode = ProjectileColliderMode.Sphere;
        [SerializeField, Min(0.1f)] private float cannonballDiameter = 3f;
        [SerializeField, Min(0.01f)] private float cannonballMass = 40f;
        [SerializeField, Min(1f)] private float cannonballSpeed = 250f;
        [SerializeField, Range(1, 21)] private int projectilesPerVolley = 1;
        [SerializeField, Min(0.5f)] private float projectileSpacing = 0.8f;
        [SerializeField, Range(1, 5)] private int volleyCount = 1;
        [Tooltip("Time between automatic volleys, in game seconds.")]
        [SerializeField, Min(0.02f)] private float volleyInterval = 1f;

        [Header("Capture")]
        [SerializeField, Min(0.1f)] private float captureSeconds = 3f;

        [Header("Sleeping experiment")]
        [Tooltip("Keep bricks that wake up after impact from going back to sleep.")]
        [SerializeField] private bool preventSleepingAfterImpact;
        [Tooltip("Count sleeping and awake dynamic bricks once, after the timed capture finishes.")]
        [SerializeField] private bool reportSleepingFragments;

        public event Action<SiegeRunResult> RunCompleted;

        private readonly List<float> frameTimesMs = new(4096);
        private readonly List<float> physicsTimesMs = new(4096);
        private readonly HashSet<Rigidbody> projectilesThatHitWall = new();
        private ProfilerRecorder mainThreadRecorder;
        private ProfilerRecorder physicsRecorder;
        private ProfilerRecorder gcRecorder;
        private double mainThreadMsSum;
        private double gcBytesSum;
        private Rigidbody[] blocks;
        private Vector3[] initialPositions;
        private PhysicsMaterial brickPhysicsMaterial;
        private Transform wallRoot;
        private Rigidbody[] cannonballs;
        private Vector3 launchPosition;
        private bool fireRequested;
        private bool resetRequested;
        private bool shotFired;
        private bool wallHit;
        private bool capturing;
        private int impactFrame;
        private float capturedSeconds;
        private int volleySize;
        private int plannedVolleys;
        private int volleysFired;
        private float scheduledVolleyInterval;
        private double nextVolleyTime;

        public bool IsCapturing => capturing;

        public SiegeRunConfig GetCurrentConfig()
        {
            return new SiegeRunConfig
            {
                columns = columns,
                rows = rows,
                depthLayers = depthLayers,
                staggerBrickRows = staggerBrickRows,
                anchorBottomRow = anchorBottomRow,
                buttressCount = buttressCount,
                brickMass = brickMass,
                brickDynamicFriction = brickDynamicFriction,
                brickStaticFriction = brickStaticFriction,
                brickBounciness = brickBounciness,
                brickColliderMode = brickColliderMode,
                compoundColliderParts = compoundColliderParts,
                brickInterpolation = brickInterpolation,
                brickSleepThreshold = brickSleepThreshold,
                projectileCollisionMode = projectileCollisionMode,
                projectileColliderMode = projectileColliderMode,
                cannonballDiameter = cannonballDiameter,
                cannonballMass = cannonballMass,
                cannonballSpeed = cannonballSpeed,
                projectilesPerVolley = projectilesPerVolley,
                projectileSpacing = projectileSpacing,
                volleyCount = volleyCount,
                volleyInterval = volleyInterval,
                captureSeconds = captureSeconds,
                preventSleepingAfterImpact = preventSleepingAfterImpact,
                reportSleepingFragments = reportSleepingFragments
            };
        }

        public void ApplyConfigAndRebuild(SiegeRunConfig config)
        {
            columns = Mathf.Max(1, config.columns);
            rows = Mathf.Max(1, config.rows);
            depthLayers = Mathf.Max(1, config.depthLayers);
            staggerBrickRows = config.staggerBrickRows;
            anchorBottomRow = config.anchorBottomRow;
            buttressCount = Mathf.Clamp(config.buttressCount, 0, 8);
            brickMass = Mathf.Max(0.01f, config.brickMass);
            brickDynamicFriction = Mathf.Clamp01(config.brickDynamicFriction);
            brickStaticFriction = Mathf.Clamp01(config.brickStaticFriction);
            brickBounciness = Mathf.Clamp01(config.brickBounciness);
            brickColliderMode = config.brickColliderMode;
            compoundColliderParts = Mathf.Clamp(config.compoundColliderParts, 2, 8);
            brickInterpolation = config.brickInterpolation;
            brickSleepThreshold = Mathf.Max(0f, config.brickSleepThreshold);
            projectileCollisionMode = config.projectileCollisionMode;
            projectileColliderMode = config.projectileColliderMode;
            cannonballDiameter = Mathf.Max(0.1f, config.cannonballDiameter);
            cannonballMass = Mathf.Max(0.01f, config.cannonballMass);
            cannonballSpeed = Mathf.Max(1f, config.cannonballSpeed);
            projectilesPerVolley = Mathf.Clamp(config.projectilesPerVolley, 1, 21);
            projectileSpacing = Mathf.Max(0.5f, config.projectileSpacing);
            volleyCount = Mathf.Clamp(config.volleyCount, 1, 5);
            volleyInterval = Mathf.Max(0.02f, config.volleyInterval);
            captureSeconds = Mathf.Max(0.1f, config.captureSeconds);
            preventSleepingAfterImpact = config.preventSleepingAfterImpact;
            reportSleepingFragments = config.reportSleepingFragments;

            ClearSceneObjects();
            EnsurePhysicsMaterial();
            brickPhysicsMaterial.dynamicFriction = brickDynamicFriction;
            brickPhysicsMaterial.staticFriction = brickStaticFriction;
            brickPhysicsMaterial.bounciness = brickBounciness;

            BuildWall();
            BuildCannonballs();

            volleysFired = 0;
            shotFired = false;
            wallHit = false;
            capturing = false;
            fireRequested = false;
            resetRequested = false;
            projectilesThatHitWall.Clear();
        }

        public void TriggerFire()
        {
            if (!shotFired)
            {
                fireRequested = true;
            }
        }

        private void OnEnable()
        {
            StartProfilerRecorders();
        }

        private void OnDisable()
        {
            DisposeProfilerRecorders();
        }

        private void Awake()
        {
            EnsurePhysicsMaterial();
            BuildWall();
            BuildCannonballs();
        }

        private void OnDestroy()
        {
            DisposeProfilerRecorders();
            if (brickPhysicsMaterial != null)
            {
                Destroy(brickPhysicsMaterial);
            }
        }

        private void StartProfilerRecorders()
        {
            DisposeProfilerRecorders();
            mainThreadRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            physicsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate", 1);
            if (!physicsRecorder.Valid)
            {
                physicsRecorder.Dispose();
                physicsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FixedUpdate.PhysicsFixedUpdate", 1);
            }
            gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
        }

        private void DisposeProfilerRecorders()
        {
            if (mainThreadRecorder.Valid) mainThreadRecorder.Dispose();
            if (physicsRecorder.Valid) physicsRecorder.Dispose();
            if (gcRecorder.Valid) gcRecorder.Dispose();
        }

        private void EnsurePhysicsMaterial()
        {
            if (brickPhysicsMaterial == null)
            {
                brickPhysicsMaterial = new PhysicsMaterial("SiegeBrick")
                {
                    dynamicFriction = brickDynamicFriction,
                    staticFriction = brickStaticFriction,
                    bounciness = brickBounciness
                };
            }
        }

        private void ClearSceneObjects()
        {
            if (wallRoot != null)
            {
                Destroy(wallRoot.gameObject);
                wallRoot = null;
            }

            if (cannonballs != null)
            {
                for (int index = 0; index < cannonballs.Length; index++)
                {
                    if (cannonballs[index] != null)
                    {
                        Destroy(cannonballs[index].gameObject);
                    }
                }
                cannonballs = null;
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                fireRequested |= keyboard.spaceKey.wasPressedThisFrame;
                resetRequested |= keyboard.rKey.wasPressedThisFrame;
            }

            if (capturing && Time.frameCount > impactFrame)
            {
                RecordFrame();
            }
        }

        private void FixedUpdate()
        {
            if (resetRequested)
            {
                ResetTrial();
            }
            else if (fireRequested && !shotFired)
            {
                Fire();
            }
            else if (shotFired && volleysFired < plannedVolleys && Time.fixedTimeAsDouble >= nextVolleyTime)
            {
                FireVolley();
            }

            if (wallHit && preventSleepingAfterImpact)
            {
                PreventAwakeBricksFromSleeping();
            }

            fireRequested = false;
            resetRequested = false;
        }

        private bool IsStructuralAnchor(int column, int row)
        {
            if (anchorBottomRow && row == 0)
            {
                return true;
            }

            if (buttressCount <= 0)
            {
                return false;
            }

            if (column == 0 || column == columns - 1)
            {
                return true;
            }

            for (int i = 1; i <= buttressCount; i++)
            {
                int dividerColumn = Mathf.RoundToInt(i * (columns - 1f) / (buttressCount + 1f));
                if (column == dividerColumn)
                {
                    return true;
                }
            }

            return false;
        }

        private void ConfigureBrickCollider(GameObject block)
        {
            var defaultCollider = block.GetComponent<BoxCollider>();
            if (brickColliderMode == BrickColliderMode.SingleBox)
            {
                defaultCollider.sharedMaterial = brickPhysicsMaterial;
                return;
            }

            Destroy(defaultCollider);
            float partWidth = 1f / compoundColliderParts;
            for (int part = 0; part < compoundColliderParts; part++)
            {
                var box = block.AddComponent<BoxCollider>();
                box.size = new Vector3(partWidth, 1f, 1f);
                box.center = new Vector3(-0.5f + (part + 0.5f) * partWidth, 0f, 0f);
                box.sharedMaterial = brickPhysicsMaterial;
            }
        }

        private void ConfigureProjectileCollider(GameObject ball)
        {
            if (projectileColliderMode == ProjectileColliderMode.Sphere)
            {
                return;
            }

            Destroy(ball.GetComponent<SphereCollider>());
            var meshCollider = ball.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = ball.GetComponent<MeshFilter>().sharedMesh;
            meshCollider.convex = true;
        }

        private void BuildWall()
        {
            float cellWidth = wallWidth / columns;
            float cellHeight = wallHeight / rows;
            float cellDepth = wallDepth / depthLayers;

            wallRoot = new GameObject("Wall Blocks").transform;
            wallRoot.SetParent(transform, false);
            blocks = new Rigidbody[columns * rows * depthLayers];
            initialPositions = new Vector3[blocks.Length];

            for (int index = 0; index < blocks.Length; index++)
            {
                int faceCell = index / depthLayers;
                int column = faceCell % columns;
                int row = faceCell / columns;
                int layer = index % depthLayers;
                // Offset the joints in alternating courses; keep both ends of the wall flush.
                float offset = staggerBrickRows && (row + layer) % 2 != 0 ? cellWidth * 0.45f : 0f;
                float left = column * cellWidth + (column == 0 ? 0f : offset);
                float right = (column + 1) * cellWidth + (column == columns - 1 ? 0f : offset);
                var center = new Vector3(
                    -wallWidth / 2f + (left + right) * 0.5f,
                    (row + 0.5f) * cellHeight,
                    -wallDepth / 2f + (layer + 0.5f) * cellDepth);

                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = $"Block {column}, {row}, {layer}";
                block.transform.SetParent(wallRoot, false);
                block.transform.localPosition = center;
                block.transform.localScale = new Vector3(right - left, cellHeight, cellDepth);
                ConfigureBrickCollider(block);
                if (wallMaterial != null)
                {
                    block.GetComponent<Renderer>().sharedMaterial = wallMaterial;
                }

                var body = block.AddComponent<Rigidbody>();
                body.mass = brickMass;
                body.interpolation = brickInterpolation;
                body.sleepThreshold = brickSleepThreshold;
                body.isKinematic = IsStructuralAnchor(column, row);
                if (!body.isKinematic)
                {
                    body.Sleep();
                }

                blocks[index] = body;
                initialPositions[index] = body.position;
            }

            int centerBlock = ((rows / 2) * columns + columns / 2) * depthLayers;
            launchPosition = initialPositions[centerBlock] - transform.forward * 10f;
        }

        private Vector3 ProjectileLaunchPosition(int index)
        {
            int indexWithinVolley = index % volleySize;
            float offset = (indexWithinVolley - (volleySize - 1) * 0.5f) * projectileSpacing;
            return launchPosition + transform.right * offset;
        }

        private void BuildCannonballs()
        {
            volleySize = Mathf.Clamp(projectilesPerVolley, 1, 21);
            plannedVolleys = Mathf.Clamp(volleyCount, 1, 5);
            scheduledVolleyInterval = Mathf.Max(0.02f, volleyInterval);
            cannonballs = new Rigidbody[volleySize * plannedVolleys];

            for (int index = 0; index < cannonballs.Length; index++)
            {
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = $"Cannonball {index + 1}";
                ball.transform.SetParent(transform, false);
                ball.transform.position = ProjectileLaunchPosition(index);
                ball.transform.localScale = Vector3.one * cannonballDiameter;
                ConfigureProjectileCollider(ball);

                var body = ball.AddComponent<Rigidbody>();
                body.mass = cannonballMass;
                body.collisionDetectionMode = projectileCollisionMode;
                cannonballs[index] = body;
                ball.AddComponent<SiegeProjectile>().Initialize(this, body);
                ball.SetActive(false);
            }
        }

        private void Fire()
        {
            shotFired = true;
            projectilesThatHitWall.Clear();
            FireVolley();
        }

        private void FireVolley()
        {
            using (FireMarker.Auto())
            {
                int start = volleysFired * volleySize;
                for (int index = start; index < start + volleySize; index++)
                {
                    var ball = cannonballs[index];
                    ball.transform.SetPositionAndRotation(ProjectileLaunchPosition(index), Quaternion.identity);
                    ball.gameObject.SetActive(true);
                    ball.useGravity = false;
                    ball.angularVelocity = Vector3.zero;
                    ball.linearVelocity = transform.forward * cannonballSpeed;
                }

                volleysFired++;
                nextVolleyTime = Time.fixedTimeAsDouble + scheduledVolleyInterval;
            }
        }

        internal void OnProjectileCollision(Collision collision, Rigidbody projectile)
        {
            var targetBody = collision.rigidbody;
            if (targetBody == null || targetBody.transform.parent != wallRoot)
            {
                return;
            }

            if (!projectilesThatHitWall.Add(projectile))
            {
                return;
            }

            projectile.useGravity = true;

            using (ImpactMarker.Auto())
            {
                if (!wallHit)
                {
                    wallHit = true;
                    impactFrame = Time.frameCount;
                    capturedSeconds = 0f;
                    frameTimesMs.Clear();
                    physicsTimesMs.Clear();
                    mainThreadMsSum = 0d;
                    gcBytesSum = 0d;
                    capturing = true;
                }
            }
        }

        private void PreventAwakeBricksFromSleeping()
        {
            for (int index = 0; index < blocks.Length; index++)
            {
                var body = blocks[index];
                if (!body.isKinematic && !body.IsSleeping() && body.sleepThreshold > 0f)
                {
                    body.sleepThreshold = 0f;
                }
            }
        }

        private void RecordFrame()
        {
            float seconds = Time.unscaledDeltaTime;
            frameTimesMs.Add(seconds * 1000f);
            if (physicsRecorder.Valid)
            {
                physicsTimesMs.Add(physicsRecorder.LastValue * 1e-6f);
            }
            if (mainThreadRecorder.Valid)
            {
                mainThreadMsSum += mainThreadRecorder.LastValue * 1e-6d;
            }
            if (gcRecorder.Valid)
            {
                gcBytesSum += gcRecorder.LastValue;
            }

            capturedSeconds += seconds;
            if (capturedSeconds < captureSeconds)
            {
                return;
            }

            capturing = false;
            using (SummaryMarker.Auto())
            {
                frameTimesMs.Sort();
                int sampleCount = frameTimesMs.Count;
                float averageMs = capturedSeconds * 1000f / sampleCount;
                int p95Index = Mathf.CeilToInt(sampleCount * 0.95f) - 1;

                float avgPhysicsMs = 0f;
                float p95PhysicsMs = 0f;
                if (physicsTimesMs.Count > 0)
                {
                    double physSum = 0d;
                    for (int i = 0; i < physicsTimesMs.Count; i++) physSum += physicsTimesMs[i];
                    avgPhysicsMs = (float)(physSum / physicsTimesMs.Count);
                    physicsTimesMs.Sort();
                    int physP95Index = Mathf.CeilToInt(physicsTimesMs.Count * 0.95f) - 1;
                    p95PhysicsMs = physicsTimesMs[physP95Index];
                }

                int sleeping = 0;
                int dynamicCount = 0;
                for (int index = 0; index < blocks.Length; index++)
                {
                    if (blocks[index].isKinematic) continue;
                    dynamicCount++;
                    if (blocks[index].IsSleeping()) sleeping++;
                }

                string brickColLabel = brickColliderMode == BrickColliderMode.CompoundBox
                    ? $"CompoundBox({compoundColliderParts})"
                    : "SingleBox";

                Debug.Log(
                    $"Siege benchmark | {blocks.Length} blocks | " +
                    $"{sampleCount} frames in {capturedSeconds:F2} s | " +
                    $"mean {averageMs:F2} ms | p95 {frameTimesMs[p95Index]:F2} ms | " +
                    $"mean FPS {1000f / averageMs:F1} | " +
                    $"physics avg {avgPhysicsMs:F2} ms (p95 {p95PhysicsMs:F2} ms) | " +
                    $"buttresses {buttressCount} (bottom anchored: {anchorBottomRow}) | " +
                    $"brickCol {brickColLabel} | ballCol {projectileColliderMode} | " +
                    $"interp {brickInterpolation} | sleepTh {brickSleepThreshold:F3} | " +
                    $"ball Ø{cannonballDiameter:F2} m, mass {cannonballMass:F1}, speed {cannonballSpeed:F1} | " +
                    $"brick mass {brickMass:F1}, friction {brickDynamicFriction:F2}/{brickStaticFriction:F2} | " +
                    $"collision {cannonballs[0].collisionDetectionMode} | " +
                    $"volley {volleySize} x {volleysFired}/{plannedVolleys} ({scheduledVolleyInterval:F2} s) | " +
                    $"wall hits {projectilesThatHitWall.Count}/{volleysFired * volleySize}", this);

                if (reportSleepingFragments)
                {
                    Debug.Log(
                        $"Siege sleeping | prevent after impact {preventSleepingAfterImpact} | " +
                        $"after {capturedSeconds:F2} s | sleeping {sleeping}/{dynamicCount} | " +
                        $"awake {dynamicCount - sleeping}/{dynamicCount}", this);
                }

                RunCompleted?.Invoke(new SiegeRunResult
                {
                    config = GetCurrentConfig(),
                    totalBlocks = blocks.Length,
                    sampleCount = sampleCount,
                    capturedSeconds = capturedSeconds,
                    meanFrameMs = averageMs,
                    p95FrameMs = frameTimesMs[p95Index],
                    meanFps = 1000f / averageMs,
                    avgPhysicsMs = avgPhysicsMs,
                    p95PhysicsMs = p95PhysicsMs,
                    avgMainThreadMs = mainThreadRecorder.Valid && sampleCount > 0 ? (float)(mainThreadMsSum / sampleCount) : 0f,
                    avgGcBytes = gcRecorder.Valid && sampleCount > 0 ? gcBytesSum / sampleCount : 0d,
                    fixedTimestep = Time.fixedDeltaTime,
                    solverIterations = Physics.defaultSolverIterations,
                    solverVelocityIterations = Physics.defaultSolverVelocityIterations,
                    wallHits = projectilesThatHitWall.Count,
                    totalShots = volleysFired * volleySize,
                    sleepingBricks = sleeping,
                    dynamicBricks = dynamicCount,
                    awakeBricks = dynamicCount - sleeping
                });
            }
        }

        private void ResetTrial()
        {
            using (ResetMarker.Auto())
            {
                foreach (var ball in cannonballs)
                {
                    ball.gameObject.SetActive(false);
                }

                projectilesThatHitWall.Clear();

                for (int index = 0; index < blocks.Length; index++)
                {
                    var body = blocks[index];
                    if (!body.isKinematic)
                    {
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                        body.sleepThreshold = brickSleepThreshold;
                    }
                    body.position = initialPositions[index];
                    body.rotation = wallRoot.rotation;
                    if (!body.isKinematic)
                    {
                        body.Sleep();
                    }
                }

                volleysFired = 0;
                shotFired = false;
                wallHit = false;
                capturing = false;
            }
        }
    }
}
