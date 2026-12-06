using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Swe585.Siege
{
    public sealed class SiegeBenchmark : MonoBehaviour
    {
        private static readonly ProfilerMarker FireMarker = new("Siege.Fire");
        private static readonly ProfilerMarker ImpactMarker = new("Siege.ActivateFragments");
        private static readonly ProfilerMarker ResetMarker = new("Siege.Reset");
        private static readonly ProfilerMarker SummaryMarker = new("Siege.CaptureSummary");

        [Header("Wall")]
        [SerializeField, Min(1)] private int columns = 24;
        [SerializeField, Min(1)] private int rows = 12;
        [SerializeField, Min(0)] private int fragmentsPerImpact = 24;
        [SerializeField, Min(0.1f)] private float wallWidth = 12f;
        [SerializeField, Min(0.1f)] private float wallHeight = 6f;
        [SerializeField, Min(0.1f)] private float wallDepth = 0.6f;
        [SerializeField, Min(1)] private int depthLayers = 1;
        [SerializeField] private bool staggerBrickRows;
        [SerializeField] private Vector3 fragmentLaunchVelocity = new(0f, 0f, 3f);
        [SerializeField] private Material wallMaterial = null;

        [Header("Projectile")]
        [SerializeField] private CollisionDetectionMode projectileCollisionMode = CollisionDetectionMode.ContinuousDynamic;
        [SerializeField, Range(1, 21)] private int projectilesPerVolley = 1;
        [SerializeField, Min(0.5f)] private float projectileSpacing = 0.8f;
        [SerializeField, Range(1, 5)] private int volleyCount = 1;
        [Tooltip("Time between automatic volleys, in game seconds.")]
        [SerializeField, Min(0.02f)] private float volleyInterval = 1f;

        [Header("Pilot capture")]
        [SerializeField, Min(0.1f)] private float captureSeconds = 3f;

        [Header("Sleeping experiment")]
        [Tooltip("Set activated fragments' sleep threshold to zero for a comparison run.")]
        [SerializeField] private bool preventFragmentSleeping;
        [Tooltip("Count sleeping fragments once, after the timed capture finishes.")]
        [SerializeField] private bool reportSleepingFragments;

        [Header("Debris collision experiment")]
        [Tooltip("Disable collisions between activated debris pieces. Debris still collides with the ground and intact wall.")]
        [SerializeField] private bool disableDebrisSelfCollision;

        private readonly List<float> frameTimesMs = new(4096);
        private readonly HashSet<Rigidbody> projectilesThatHitWall = new();
        private Rigidbody[] blocks;
        private Vector3[] initialPositions;
        private int[] activationOrder;
        private bool[] activeBlocks;
        private int[] faceOrder;
        private Vector2 impactPositionOnWall;
        private Transform wallRoot;
        private Rigidbody[] cannonballs;
        private Vector3 impactTarget;
        private Vector3 launchPosition;
        private int activatedCount;
        private bool fireRequested;
        private bool resetRequested;
        private bool shotFired;
        private bool wallHit;
        private bool capturing;
        private int impactFrame;
        private float capturedSeconds;
        private bool trialPreventsSleeping;
        private int volleySize;
        private int plannedVolleys;
        private int volleysFired;
        private float scheduledVolleyInterval;
        private double nextVolleyTime;
        private int debrisLayer = -1;
        private bool debrisFilteringActive;
        private bool previousDebrisLayerIgnore;

        private void Awake()
        {
            ConfigureDebrisCollision();
            BuildWall();
            BuildCannonballs();
        }

        private void ConfigureDebrisCollision()
        {
            if (!disableDebrisSelfCollision) return;

            debrisLayer = LayerMask.NameToLayer("SiegeDebris");
            if (debrisLayer < 0)
            {
                Debug.LogWarning("SiegeDebris layer is missing; debris collision filtering is disabled.", this);
                return;
            }

            previousDebrisLayerIgnore = Physics.GetIgnoreLayerCollision(debrisLayer, debrisLayer);
            Physics.IgnoreLayerCollision(debrisLayer, debrisLayer, true);
            debrisFilteringActive = true;
        }

        private void OnDestroy()
        {
            if (debrisFilteringActive)
                Physics.IgnoreLayerCollision(debrisLayer, debrisLayer, previousDebrisLayerIgnore);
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

            fireRequested = false;
            resetRequested = false;
        }

        private void BuildWall()
        {
            float cellWidth = wallWidth / columns;
            float cellHeight = wallHeight / rows;
            float cellDepth = wallDepth / depthLayers;
            float gap = Mathf.Min(0.025f, 0.1f * Mathf.Min(cellWidth, cellHeight));
            float brickDepth = depthLayers == 1 ? cellDepth : cellDepth - Mathf.Min(gap, cellDepth * 0.1f);

            wallRoot = new GameObject("Wall Blocks").transform;
            wallRoot.SetParent(transform, false);
            blocks = new Rigidbody[columns * rows * depthLayers];
            initialPositions = new Vector3[blocks.Length];
            activationOrder = new int[blocks.Length];
            activeBlocks = new bool[blocks.Length];
            faceOrder = new int[columns * rows];
            for (int cell = 0; cell < faceOrder.Length; cell++) faceOrder[cell] = cell;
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
                var center = new Vector3(-wallWidth / 2f + (left + right) * 0.5f,
                    (row + 0.5f) * cellHeight, -wallDepth / 2f + (layer + 0.5f) * cellDepth);
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = $"Block {column}, {row}, {layer}";
                block.transform.SetParent(wallRoot, false);
                block.transform.localPosition = center;
                block.transform.localScale = new Vector3(right - left - gap, cellHeight - gap, brickDepth);
                if (wallMaterial != null)
                {
                    block.GetComponent<Renderer>().sharedMaterial = wallMaterial;
                }

                var body = block.AddComponent<Rigidbody>();
                body.isKinematic = true;
                blocks[index] = body;
                initialPositions[index] = body.position;
            }

            int centerBlock = ((rows / 2) * columns + columns / 2) * depthLayers;
            impactTarget = initialPositions[centerBlock];
            launchPosition = impactTarget - transform.forward * 10f;
        }

        private int CompareDistanceToTarget(int first, int second)
        {
            float firstDistance = FaceDistance(first);
            float secondDistance = FaceDistance(second);
            int comparison = firstDistance.CompareTo(secondDistance);
            return comparison == 0 ? first.CompareTo(second) : comparison;
        }

        private float FaceDistance(int cell)
        {
            // Rank the entire depth of each section together so a hit can open a breach.
            float x = -wallWidth * 0.5f + (cell % columns + 0.5f) * (wallWidth / columns) - impactPositionOnWall.x;
            float y = (cell / columns + 0.5f) * (wallHeight / rows) - impactPositionOnWall.y;
            return x * x + y * y;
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
                ball.transform.localScale = Vector3.one * 0.4f;
                var body = ball.AddComponent<Rigidbody>();
                body.mass = 4f;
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
                    ball.linearVelocity = transform.forward * 20f;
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

            if (!projectilesThatHitWall.Add(projectile)) return;
            projectile.useGravity = true;

            using (ImpactMarker.Auto())
            {
                bool firstImpact = !wallHit;
                if (firstImpact)
                {
                    wallHit = true;
                    trialPreventsSleeping = preventFragmentSleeping;
                }

                Vector3 contact = transform.InverseTransformPoint(collision.GetContact(0).point);
                impactPositionOnWall = new Vector2(contact.x, contact.y);
                Array.Sort(faceOrder, CompareDistanceToTarget);
                int remaining = Mathf.Min(Mathf.Max(fragmentsPerImpact, 0), blocks.Length - activatedCount);
                for (int cellIndex = 0; cellIndex < faceOrder.Length && remaining > 0; cellIndex++)
                {
                    int firstBlock = faceOrder[cellIndex] * depthLayers;
                    for (int layer = 0; layer < depthLayers && remaining > 0; layer++)
                    {
                        int blockIndex = firstBlock + layer;
                        if (activeBlocks[blockIndex]) continue;
                        activeBlocks[blockIndex] = true;
                        activationOrder[activatedCount++] = blockIndex;
                        var body = blocks[blockIndex];
                        if (debrisFilteringActive) body.gameObject.layer = debrisLayer;
                        if (trialPreventsSleeping) body.sleepThreshold = 0f;
                        body.isKinematic = false;
                        body.linearVelocity = transform.TransformDirection(fragmentLaunchVelocity);
                        remaining--;
                    }
                }

                if (firstImpact)
                {
                    impactFrame = Time.frameCount;
                    capturedSeconds = 0f;
                    frameTimesMs.Clear();
                    capturing = true;
                }
            }
        }

        private void RecordFrame()
        {
            float seconds = Time.unscaledDeltaTime;
            frameTimesMs.Add(seconds * 1000f);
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
                Debug.Log($"Siege pilot | activated {activatedCount}/{blocks.Length} blocks | " +
                    $"{sampleCount} frames in {capturedSeconds:F2} s | " +
                    $"mean {averageMs:F2} ms | p95 {frameTimesMs[p95Index]:F2} ms | " +
                    $"mean FPS {1000f / averageMs:F1} | projectile collision {cannonballs[0].collisionDetectionMode} | " +
                    $"projectiles per volley {volleySize} | volleys fired {volleysFired}/{plannedVolleys} | " +
                    $"volley interval {scheduledVolleyInterval:F2} s (game time) | " +
                    $"debris self collision {(debrisFilteringActive ? "disabled" : "enabled")} | " +
                    $"wall hits {projectilesThatHitWall.Count}/{volleysFired * volleySize}", this);
                if (reportSleepingFragments)
                {
                    int sleeping = 0;
                    for (int index = 0; index < activatedCount; index++)
                    {
                        if (blocks[activationOrder[index]].IsSleeping()) sleeping++;
                    }
                    Debug.Log($"Siege sleeping | mode {(trialPreventsSleeping ? "threshold zero" : "default")} | " +
                        $"after {capturedSeconds:F2} s | sleeping {sleeping}/{activatedCount} | " +
                        $"awake {activatedCount - sleeping}/{activatedCount}", this);
                }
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
                for (int index = 0; index < activatedCount; index++)
                {
                    int blockIndex = activationOrder[index];
                    activeBlocks[blockIndex] = false;
                    var body = blocks[blockIndex];
                    if (debrisFilteringActive) body.gameObject.layer = 0;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                    if (trialPreventsSleeping)
                    {
                        body.sleepThreshold = Physics.sleepThreshold;
                    }
                    body.position = initialPositions[blockIndex];
                    body.rotation = wallRoot.rotation;
                }

                activatedCount = 0;
                volleysFired = 0;
                shotFired = false;
                wallHit = false;
                capturing = false;
            }
        }
    }
}
